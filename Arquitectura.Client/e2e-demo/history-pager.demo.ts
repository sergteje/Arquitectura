import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { fixtureEnabled, goModule, login, register, sql } from '../e2e/fixtures/organizationFixture'
import { assertMonitoringReflow } from '../e2e/fixtures/monitoringLayout'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('real history and audit pagination keeps exact scope, boundaries and filters', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires disposable Integration SQL service')
  test.setTimeout(900_000)
  const member = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 3n).toString()
  const south = (BigInt(north) + 1n).toString()
  const ids = `${north},${south}`
  const subject = `Pager North ${tag}`
  const other = `Pager South ${tag}`
  try {
    // Fixture-only audit projection: one creation followed by twenty updates, no outbox.
    // The browser exercises the real authorization, SQL pagination and HTTP contracts.
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'Pager-North-${tag}',1),(${south},N'Pager-South-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES (${north},${member.id},1),(${south},${member.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Pager member'),(${south},N'Pager member');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT OrganizationId,RoleId,'requests.read.own' FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT OrganizationId,RoleId,'requests.audit.read' FROM dbo.OrganizationRoles WHERE OrganizationId=${north};
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId)
        SELECT OrganizationId,${member.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
        VALUES (${north},N'${subject}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME()),
               (${south},N'${other}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,Text)
        SELECT OrganizationId,RequestId,1,N'Disposable pager line' FROM dbo.LabRequests WHERE OrganizationId IN (${ids});
      DECLARE @request BIGINT=(SELECT RequestId FROM dbo.LabRequests WHERE OrganizationId=${north} AND Subject=N'${subject}');
      INSERT dbo.LabRequestAudit(EventId,OrganizationId,RequestId,ActorUserId,EntityType,ChangeType,PreviousState,CurrentState,
        PreviousVersion,CurrentVersion,PreviousLineCount,CurrentLineCount,CorrelationId,OccurredAtUtc)
        VALUES (NEWID(),${north},@request,${member.id},'lab-request','created',NULL,'draft',NULL,0x0000000000000001,0,1,
          REPLACE(CONVERT(CHAR(36),NEWID()),'-',''),'2026-01-01T00:00:00');
      INSERT dbo.LabRequestAudit(EventId,OrganizationId,RequestId,ActorUserId,EntityType,ChangeType,PreviousState,CurrentState,
        PreviousVersion,CurrentVersion,PreviousLineCount,CurrentLineCount,CorrelationId,OccurredAtUtc)
        SELECT NEWID(),${north},@request,${member.id},'lab-request','updated','draft','draft',
          CONVERT(BINARY(8),n),CONVERT(BINARY(8),n+1),1,1,REPLACE(CONVERT(CHAR(36),NEWID()),'-',''),
          DATEADD(second,n,CONVERT(DATETIME2,'2026-01-01T00:00:00'))
        FROM (VALUES (1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12),(13),(14),(15),(16),(17),(18),(19),(20)) numbers(n);
      COMMIT TRANSACTION;`)
    await login(page, member)
    const selector = page.getByRole('combobox', { name: 'Empresa', exact: true })
    await expect(selector.locator(`option[value="${north}"]`)).toHaveCount(1)
    await selector.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    const grid = page.getByRole('region', { name: 'Solicitudes de laboratorio', exact: true })
    const row = grid.getByRole('row').filter({ hasText: subject })
    await expect(row).toHaveCount(1)
    await row.getByRole('button', { name: /Abrir solicitud / }).click()
    const dialog = page.getByRole('dialog', { name: 'Detalle de solicitud', exact: true })
    await expect(dialog.getByLabel('Asunto')).toHaveValue(subject)
    const history = dialog.getByRole('region', { name: 'Historial de la solicitud', exact: true })
    const historyPager = history.getByRole('navigation', { name: 'Historial de la solicitud', exact: true })
    await expect(historyPager.getByRole('status')).toHaveText('Página 1 · 21 eventos')
    await expect(history.getByRole('listitem')).toHaveCount(20)
    await expect(historyPager.getByRole('button', { name: 'Anterior' })).toBeDisabled()
    await assertMonitoringReflow(page, history)
    await scene(page, "Historial · navegar entre páginas de eventos reales")
    await historyPager.getByRole('button', { name: 'Siguiente' }).click()
    await expect(historyPager.getByRole('status')).toHaveText('Página 2 · 21 eventos')
    await expect(history.getByRole('listitem')).toHaveCount(1)
    await expect(history.getByText('Creación', { exact: true })).toBeVisible()
    await expect(historyPager.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    await historyPager.getByRole('button', { name: 'Anterior' }).click()
    await expect(history.getByRole('listitem')).toHaveCount(20)
    await page.keyboard.press('Escape')
    await expect(dialog).toHaveCount(0)

    await scene(page, "Auditoría · paginación y filtros por acción")
    await goModule(page, `/organizations/${north}/audit`)
    const audit = page.getByRole('region', { name: 'Centro de auditoría', exact: true })
    const auditPager = audit.getByRole('navigation', { name: 'Centro de auditoría', exact: true })
    await expect(auditPager.getByRole('status')).toHaveText('Página 1 · 21 eventos')
    await expect(audit.getByRole('row').filter({ hasText: 'Actualización' })).toHaveCount(20)
    await assertMonitoringReflow(page, audit, audit.getByRole('group',{name:'Centro de auditoría',exact:true}))
    await auditPager.getByRole('button', { name: 'Siguiente' }).click()
    await expect(auditPager.getByRole('status')).toHaveText('Página 2 · 21 eventos')
    await expect(audit.getByRole('row').filter({ hasText: 'Creación' })).toHaveCount(1)
    await expect(auditPager.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    await scene(page, "Auditoría · aplicar filtro conservando alcance")
    await audit.getByRole('combobox', { name: 'Acción', exact: true }).selectOption('updated')
    await audit.getByRole('button', { name: 'Aplicar filtros' }).click()
    await expect(auditPager.getByRole('status')).toHaveText('Página 1 · 20 eventos')
    await expect(audit.getByRole('row').filter({ hasText: 'Actualización' })).toHaveCount(20)
    await expect(auditPager.getByRole('button', { name: 'Siguiente' })).toBeDisabled()
    await expect(auditPager.getByRole('button', { name: 'Anterior' })).toBeDisabled()

    await scene(page, "Historial · aislamiento entre compañías")
    await selector.selectOption(south)
    await goModule(page, `/organizations/${south}/requests`)
    await expect(grid.getByText(other, { exact: true })).toBeVisible()
    await expect(grid.getByText(subject, { exact: true })).toHaveCount(0)
    await expect(audit).toHaveCount(0)
    await expect(page.locator(`a[href="/organizations/${south}/audit"]`)).toHaveCount(0)
  } finally {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.UserTableViews WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferences WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestLines WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT TRANSACTION;`)
  }
})
