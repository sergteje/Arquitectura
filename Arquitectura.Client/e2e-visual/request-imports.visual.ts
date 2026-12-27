import { importWorkbook } from './import-workbook'
// Recording-only fixture copy from e2e/request-imports.spec.ts at 7d2c44aab793509cc3ecfc33e787dfb4ef3028f5; assertions unchanged.
import { capture, captureResponsive } from './visual-support'
import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled, login, register, sql } from '../e2e/fixtures/organizationFixture'

// Real import E2E uses only generated accounts/documents in the disposable Integration SQL service.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('organization import previews invalid/literal rows, discards old scope and commits only reviewed source', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable SQL service configured by Integration CI')
  test.setTimeout(120_000)
  const member = await register()
  const admin = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 2n).toString()
  const south = (BigInt(north) + 1n).toString()
  const ids = `${north},${south}`
  const northName = 'Import-enabled-' + tag
  const southName = 'Import-disabled-' + tag
  const subject = 'Import-' + tag
  let seeded = false
  try {
    // When LAB-07 is integrated, add requests.notes.read to the import role
    // to match the server's new orthogonal Notes permission.
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'${northName}',1),(${south},N'${southName}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES
        (${north},${member.id},1),(${south},${member.id},1),(${north},${admin.id},1),(${south},${admin.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES
        (${north},N'Import fixture'),(${south},N'Read fixture'),
        (${north},N'Fixture admin'),(${south},N'Fixture admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES ('documents.read'),('documents.write'),('requests.read'),('requests.write'),('requests.notes.read')) c(Code)
        WHERE r.OrganizationId=${north} AND r.Name=N'Import fixture';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT OrganizationId,RoleId,'requests.read' FROM dbo.OrganizationRoles
        WHERE OrganizationId=${south} AND Name=N'Read fixture';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES ('organizations.members.manage'),('organizations.roles.manage')) c(Code)
        WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Fixture admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId)
        SELECT OrganizationId,CASE WHEN Name=N'Fixture admin' THEN ${admin.id} ELSE ${member.id} END,RoleId
        FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      IF dbo.fn_OrganizationHasAdministrator(${north})=0 OR dbo.fn_OrganizationHasAdministrator(${south})=0
        THROW 51000, 'Fixture lacks active administrator', 1;
      COMMIT TRANSACTION;`)
    seeded = true

    await login(page, member)
    const organization = page.getByRole('combobox', { name: 'Empresa', exact: true })
    await expect(organization.locator('option', { hasText: northName })).toHaveCount(1)
    await organization.selectOption(north)
    await goModule(page, `/organizations/${north}/imports`)
    const panel = page.getByRole('region', { name: 'Importar solicitudes de prueba', exact: true })
    await expect(panel).toBeVisible()
    const steps = panel.getByRole('list', { name: 'Etapas de importación' })
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Archivo/)
    const file = panel.locator('input[type=file]')
    await file.setInputFiles({ name: 'invalid.csv', mimeType: 'text/csv', buffer: Buffer.from('Subject,Notes,Line\r\n,Missing subject,Line\r\n') })
    await panel.getByRole('button', { name: 'Cargar y obtener vista previa' }).click()
    await expect(panel.getByText('El texto es obligatorio.')).toBeVisible(); await expect(steps.locator('[aria-current=step]')).toHaveText(/Revisión/); await captureResponsive(page, "import-invalid-preview")
    await expect(panel.getByRole('button', { name: 'Confirmar importación', exact: true })).toBeDisabled()
    sql(`IF EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId IN (${ids})) THROW 51000, 'Preview wrote a request',1;`)

    // The old preview cannot cross organizations, and the second membership cannot import.
    await organization.selectOption(south)
    await expect(page.getByText('Identificador: ' + south)).toBeVisible()
    await expect(panel).toHaveCount(0)
    await organization.selectOption(north)
    await goModule(page, `/organizations/${north}/imports`)
    await expect(panel).toBeVisible()
    await expect(panel.getByText('Vista previa de importación')).toHaveCount(0)
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Archivo/)

    await file.setInputFiles({
      name: 'valid.csv', mimeType: 'text/csv',
      buffer: Buffer.from(`Subject,Notes,Line\r\n${subject},=literal,First line fixture\r\n`),
    })
    await panel.getByRole('button', { name: 'Cargar y obtener vista previa' }).click()
    await expect(panel.getByText(subject, { exact: true })).toBeVisible()
    await expect(panel.getByText('=literal', { exact: true })).toBeVisible()
    await expect(panel.getByText('Texto con aspecto de fórmula; se conserva como texto literal.')).toBeVisible(); await expect(steps.locator('[aria-current=step]')).toHaveText(/Revisión/); await captureResponsive(page, "import-valid-preview")
    sql(`IF EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId IN (${ids})) THROW 51000, 'Valid preview wrote before confirmation',1;`)

    await panel.getByRole('button', { name: 'Confirmar importación', exact: true }).click()
    const confirmation = page.getByRole('alertdialog')
    await expect(confirmation).toBeVisible(); await capture(page, "import-confirmation")
    // Opening the confirmation is still read-only.
    sql(`IF EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId IN (${ids})) THROW 51000, 'Opening confirmation wrote a request',1;`)
    await confirmation.getByRole('button', { name: 'Confirmar importación' }).click()
    await expect(panel.getByText('Solicitudes creadas: 1')).toBeVisible(); await expect(steps.locator('[aria-current=step]')).toHaveText(/Recibo/); await capture(page, "import-receipt")
    sql(`IF (SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=${north} AND Subject=N'${subject}' AND Notes=N'=literal')<>1
        THROW 51000, 'Commit did not create exactly one original request',1;
      IF (SELECT COUNT(*) FROM dbo.LabRequestLines l JOIN dbo.LabRequests r ON r.OrganizationId=l.OrganizationId AND r.RequestId=l.RequestId
        WHERE r.OrganizationId=${north} AND r.Subject=N'${subject}' AND l.[Text]=N'First line fixture')<>1
        THROW 51000, 'Commit lines missing',1;
      IF EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=${south}) THROW 51000, 'Cross-organization import',1;`)
    // Real XLSX exercise from the earlier validated demonstration, using the same real import API.
    await panel.getByRole('button',{name:'Seleccionar otro archivo'}).click()
    const excelSubject='Solicitud Excel '+tag
    await file.setInputFiles({name:'solicitudes.xlsx',mimeType:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',buffer:importWorkbook(test.info().outputPath('xlsx-source'),excelSubject)})
    await panel.getByRole('button',{name:'Cargar y obtener vista previa'}).click()
    await expect(panel.getByText(excelSubject,{exact:true})).toBeVisible()
    await expect(panel.getByText('Nota desde Excel',{exact:true})).toBeVisible()
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Revisión/)
    await captureResponsive(page, 'import-xlsx-preview')
    await panel.getByRole('button',{name:'Confirmar importación',exact:true}).click()
    await page.getByRole('alertdialog').getByRole('button',{name:'Confirmar importación'}).click()
    await expect(panel.getByText('Solicitudes creadas: 1')).toBeVisible()
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Recibo/)
    await capture(page, 'import-xlsx-receipt')
    sql(`IF NOT EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=${north} AND Subject=N'${excelSubject}' AND Notes=N'Nota desde Excel') THROW 51000,'Excel import missing',1;`)
  } finally {
    if (seeded) {
      // Only generated fixture rows in the disposable SQL database. The private document
      // source files live in the disposable job storage; preview rows cascade with source.
      sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
        -- Match the consumer's first lock so no receipt can be inserted during fixture cleanup.
        DECLARE @fixtureOrganization BIGINT;
        SELECT @fixtureOrganization=Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id IN (${ids}) ORDER BY Id;
        IF OBJECT_ID(N'dbo.OrganizationNotifications',N'U') IS NOT NULL DELETE dbo.OrganizationNotifications WHERE OrganizationId IN (${ids});
        IF OBJECT_ID(N'dbo.OrganizationNotificationReceipts',N'U') IS NOT NULL DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId IN (${ids});
        IF OBJECT_ID(N'dbo.LabRequestOutboxReceipts',N'U') IS NOT NULL DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId IN (${ids});
        IF OBJECT_ID(N'dbo.LabRequestOutbox',N'U') IS NOT NULL DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
        IF OBJECT_ID(N'dbo.LabRequestAudit',N'U') IS NOT NULL DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
        IF OBJECT_ID(N'dbo.LabRequestCommandReceipts',N'U') IS NOT NULL DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId IN (${ids});
        DELETE dbo.LabRequestLines WHERE OrganizationId IN (${ids});
        DELETE dbo.LabRequests WHERE OrganizationId IN (${ids});
        DELETE dbo.PrivateDocuments WHERE OrganizationId IN (${ids});
        DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
        DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
        DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
        DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
        DELETE dbo.Organizations WHERE Id IN (${ids});
        COMMIT TRANSACTION;`)
    }
  }
})
