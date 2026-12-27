import { expectResponsiveRegion } from '../e2e/fixtures/layoutAssertions'
import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled, login, register, sql } from '../e2e/fixtures/organizationFixture'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('configure fiscal series and issue actual request number on submission', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable Integration SQL service')
  test.setTimeout(900_000)
  const admin = await register()
  const tag = randomUUID().replaceAll('-', '')
  const org = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 4n).toString()
  const subject = 'Series-' + tag
  try {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${org},N'Series-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships VALUES(${org},${admin.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(${org},N'Series admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES ('organizations.roles.manage'),('requests.read'),('requests.write'),('requests.notes.read')) c(Code)
        WHERE r.OrganizationId=${org};
      INSERT dbo.OrganizationMembershipRoles SELECT OrganizationId,${admin.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=${org};
      INSERT dbo.OrganizationBranches(OrganizationId,Name) VALUES(${org},'Branch');
      DECLARE @branch BIGINT=SCOPE_IDENTITY();
      INSERT dbo.OrganizationBranchMembers VALUES(${org},@branch,${admin.id});
      INSERT dbo.OrganizationWorkCenters(OrganizationId,BranchId,Name) VALUES(${org},@branch,'Center');
      DECLARE @center BIGINT=SCOPE_IDENTITY();
      INSERT dbo.OrganizationFiscalYears(OrganizationId,Name,StartsOn,EndsOn) VALUES(${org},'FY 2027','20270101','20271231');
      DECLARE @year BIGINT=SCOPE_IDENTITY();
      INSERT dbo.OrganizationFiscalPeriods(OrganizationId,FiscalYearId,Name,StartsOn,EndsOn,IsClosed) VALUES(${org},@year,'Jan','20270101','20270131',0);
      DECLARE @period BIGINT=SCOPE_IDENTITY();
      INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
      VALUES(${org},N'${subject}','draft',${admin.id},${admin.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      DECLARE @request BIGINT=SCOPE_IDENTITY();
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(${org},@request,1,'Line');
      INSERT dbo.LabRequestWorkContexts VALUES(${org},@request,@branch,@center,@year,@period,'20270103');
      COMMIT TRANSACTION;`)
    await login(page, admin)
    await page.getByRole('combobox', { name: 'Empresa', exact: true }).selectOption(org)
    await goModule(page, `/organizations/${org}/document-series`)
    const panel = page.getByRole('region', { name: 'Series de documentos', exact: true })
    await expect(panel).toBeVisible()
    await scene(page,"06 · Configurar serie documental por ejercicio");
    await panel.getByLabel('Ejercicio de la serie').selectOption({ label: 'FY 2027' })
    await panel.getByLabel('Prefijo (1–12 letras mayúsculas, dígitos o guiones)').fill('LAB')
    const saved = page.waitForResponse(response => response.request().method() === 'PUT' && response.url().includes('/document-series/'))
    await panel.getByRole('button', { name: 'Guardar serie' }).click()
    expect((await saved).status()).toBe(200)
    await expect(panel.getByLabel('Prefijo (1–12 letras mayúsculas, dígitos o guiones)')).toHaveValue('LAB')
    await goModule(page, `/organizations/${org}/requests`)
    const grid = page.getByRole('region',{name:'Solicitudes de laboratorio',exact:true})
    await scene(page,"06 · Abrir solicitud con contexto fiscal asignado");
    await grid.getByRole('row').filter({ hasText: subject }).getByRole('button', { name: /Abrir solicitud / }).click()
    const detail = page.getByRole('dialog',{name:'Detalle de solicitud',exact:true})
    await expect(detail.getByText('Número de documento')).toHaveCount(0)
    await scene(page,"06 · Emitir número real al enviar solicitud");
    await detail.getByRole('button',{name:'Enviar solicitud',exact:true}).click()
    await page.getByRole('alertdialog').getByRole('button',{name:'Confirmar acción',exact:true}).click()
    await expect(detail.getByText('LAB-000001',{exact:true})).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(detail).toHaveCount(0)
    await goModule(page, `/organizations/${org}/document-series`)
    await panel.getByLabel('Ejercicio de la serie').selectOption({ label: 'FY 2027' })
    await scene(page,"06 · Consultar contador tras emisión");
    await panel.getByRole('button',{name:'Actualizar serie',exact:true}).click()
    await expect(panel.getByText('Último número emitido: 1')).toBeVisible()
    await expect(panel.getByRole('button',{name:'Guardar serie'})).toBeDisabled()
    await expectResponsiveRegion(page, panel)
    await expect(panel.getByLabel('Prefijo (1–12 letras mayúsculas, dígitos o guiones)')).toHaveValue('LAB')
    await expect(panel.getByLabel('Prefijo (1–12 letras mayúsculas, dígitos o guiones)')).toBeDisabled()
    sql(`IF NOT EXISTS(SELECT 1 FROM dbo.LabRequestNumbers WHERE OrganizationId=${org} AND DocumentNumber='LAB-000001') THROW 51000,'number not committed',1;`)
  } finally {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DECLARE @cleanupOrgLocks BIGINT,@cleanupOutboxLocks BIGINT;
      SELECT @cleanupOrgLocks=COUNT_BIG(*) FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id=${org};
      SELECT @cleanupOutboxLocks=COUNT_BIG(*) FROM dbo.LabRequestOutbox o WITH(UPDLOCK,HOLDLOCK)
        JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=${org};
      DELETE dbo.OrganizationNotifications WHERE OrganizationId=${org};
      DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId=${org};
      DELETE dbo.UserTableViews WHERE OrganizationId=${org};
      DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId=${org};
      DELETE dbo.UserTablePreferences WHERE OrganizationId=${org};
      DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId=${org};
      DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId=${org};
      DELETE dbo.LabRequestAudit WHERE OrganizationId=${org};
      DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId=${org};
      DELETE dbo.LabRequestNumbers WHERE OrganizationId=${org};
      DELETE dbo.OrganizationDocumentSeries WHERE OrganizationId=${org};
      DELETE dbo.LabRequestWorkContexts WHERE OrganizationId=${org};
      DELETE dbo.LabRequestLines WHERE OrganizationId=${org};
      DELETE dbo.LabRequests WHERE OrganizationId=${org};
      DELETE dbo.OrganizationFiscalPeriods WHERE OrganizationId=${org};
      DELETE dbo.OrganizationFiscalYears WHERE OrganizationId=${org};
      DELETE dbo.OrganizationWorkCenters WHERE OrganizationId=${org};
      DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=${org};
      DELETE dbo.OrganizationBranches WHERE OrganizationId=${org};
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=${org};
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=${org};
      DELETE dbo.OrganizationRoles WHERE OrganizationId=${org};
      DELETE dbo.OrganizationMemberships WHERE OrganizationId=${org};
      DELETE dbo.Organizations WHERE Id=${org};
      COMMIT TRANSACTION;`)
  }
})
