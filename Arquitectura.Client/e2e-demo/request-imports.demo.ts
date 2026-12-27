import { importWorkbook } from './import-workbook'
import { expect, type Locator, type Page } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled, login, register, sql } from '../e2e/fixtures/organizationFixture'

// Real import E2E uses only generated accounts/documents in the disposable Integration SQL service.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

// Only the preview table may scroll horizontally; both panel and document must fit.
async function reflow(page: Page, panel: Locator, previewRegion?: Locator) {
  const original = page.viewportSize()
  if (!original) throw new Error('Expected fixed browser viewport')
  try {
    for (const viewport of [{ width: 390, height: 844 }, { width: 768, height: 1024 }, { width: 1440, height: 900 }]) {
      await page.setViewportSize(viewport)
      await expect.poll(() => panel.evaluate(element => {
        const box = element.getBoundingClientRect()
        const doc = document.documentElement
        return box.left >= 0 && box.right <= doc.clientWidth + 1 && element.scrollWidth <= element.clientWidth + 1
          && doc.scrollWidth <= doc.clientWidth
      }), { message: `Panel and document fit viewport ${viewport.width}` }).toBe(true)
      if (viewport.width === 390 && previewRegion) {
        await expect.poll(() => previewRegion.evaluate(element => element.scrollWidth > element.clientWidth)).toBe(true)
        await previewRegion.focus()
        await expect(previewRegion).toBeFocused()
        await previewRegion.press('ArrowRight')
        await expect.poll(() => previewRegion.evaluate(element => element.scrollLeft)).toBeGreaterThan(0)
        await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
        await previewRegion.evaluate(element => { element.scrollLeft = 0 })
      }
    }
  } finally { await page.setViewportSize(original) }
}

// Exercise the real preview in both system themes. The diagnostic at narrow width
// temporarily restores the previous static containing block to establish causality,
// then restores the corrected positioning before any functional interaction.
async function previewReflow(page: Page, panel: Locator, state: 'invalid' | 'literal') {
  const preview = panel.getByRole('region', { name: 'Vista previa de importación', exact: true })
  const original = page.viewportSize()
  if (!original) throw new Error('Expected fixed browser viewport')
  const commit = panel.getByRole('button', { name: 'Confirmar importación', exact: true })
  try {
    for (const theme of ['light', 'dark'] as const) {
      await page.emulateMedia({ colorScheme: theme })
      await expect(page.locator('html')).toHaveCSS('color-scheme', theme)
      await page.setViewportSize({ width: 390, height: 844 })
      await scene(page, `Importación · vista previa móvil ${state === 'invalid' ? 'con errores' : 'válida'}, tema ${theme === 'dark' ? 'oscuro' : 'claro'}`)
      const geometry = await preview.evaluate(region => {
        const measure = () => ({
          width: document.documentElement.scrollWidth,
          client: document.documentElement.clientWidth,
          inner: region.scrollWidth,
          innerClient: region.clientWidth,
          issues: [...region.querySelectorAll<HTMLElement>('tbody .sr-only')].map(code => ({
            right: Math.round(code.getBoundingClientRect().right),
            anchored: code.offsetParent === region,
            offsetParent: code.offsetParent?.tagName,
          })),
        })
        const corrected = measure()
        const previous = region.style.position
        try {
          region.style.position = 'static'
          const baseline = measure()
          return { corrected, baseline }
        } finally { region.style.position = previous }
      })
      console.log(`Import preview geometry ${state}/${theme}: ${JSON.stringify(geometry)}`)
      expect(geometry.baseline.width).toBeGreaterThan(geometry.baseline.client)
      expect(geometry.baseline.issues.some(issue => !issue.anchored && issue.right > geometry.baseline.client)).toBe(true)
      expect(geometry.corrected.width).toBe(geometry.corrected.client)
      expect(geometry.corrected.issues.length).toBeGreaterThan(0)
      expect(geometry.corrected.issues.every(issue => issue.anchored)).toBe(true)
      expect(geometry.corrected.inner).toBeGreaterThan(geometry.corrected.innerClient)
      await reflow(page, panel, preview)
      await expect(commit).toBeVisible()
      if (state === 'invalid') await expect(commit).toBeDisabled()
      else await expect(commit).toBeEnabled()
    }
  } finally {
    await page.emulateMedia({ colorScheme: null })
    await page.setViewportSize(original)
  }
}

test('organization import previews invalid/literal rows, discards old scope and commits only reviewed source', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable SQL service configured by Integration CI')
  test.setTimeout(900_000)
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

    await scene(page,'Importación · seleccionar empresa habilitada');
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
    await scene(page,'Importación CSV · error de validación sin escribir en base de datos');
    await file.setInputFiles({ name: 'invalid.csv', mimeType: 'text/csv', buffer: Buffer.from('Subject,Notes,Line\r\n,Missing subject,Line\r\n') })
    await panel.getByRole('button', { name: 'Cargar y obtener vista previa' }).click()
    await expect(panel.getByText('El texto es obligatorio.')).toBeVisible()
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Revisión/)
    await expect(panel.getByRole('button', { name: 'Confirmar importación', exact: true })).toBeDisabled()
    await previewReflow(page, panel, 'invalid')
    sql(`IF EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId IN (${ids})) THROW 51000, 'Preview wrote a request',1;`)

    // The old preview cannot cross organizations, and the second membership cannot import.
    await scene(page,'Importación · aislar vista previa al cambiar empresa');
    await organization.selectOption(south)
    await expect(page.getByText('Identificador: ' + south)).toBeVisible()
    await expect(panel).toHaveCount(0)
    await organization.selectOption(north)
    await goModule(page, `/organizations/${north}/imports`)
    await expect(panel).toBeVisible()
    await expect(panel.getByText('Vista previa de importación')).toHaveCount(0)
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Archivo/)

    await scene(page,'Importación CSV · vista previa válida, texto literal sin fórmulas');
    await file.setInputFiles({
      name: `valid-${tag.repeat(3)}.csv`, mimeType: 'text/csv',
      buffer: Buffer.from(`Subject,Notes,Line\r\n${subject},=literal,First line fixture\r\n`),
    })
    await panel.getByRole('button', { name: 'Cargar y obtener vista previa' }).click()
    await expect(panel.getByText(subject, { exact: true })).toBeVisible()
    await expect(panel.getByText('=literal', { exact: true })).toBeVisible()
    await expect(panel.getByText('Texto con aspecto de fórmula; se conserva como texto literal.')).toBeVisible()
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Revisión/)
    await previewReflow(page, panel, 'literal')
    sql(`IF EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId IN (${ids})) THROW 51000, 'Valid preview wrote before confirmation',1;`)

    await scene(page,'Importación · confirmar de forma explícita y crear solicitud');
    await panel.getByRole('button', { name: 'Confirmar importación', exact: true }).click()
    const confirmation = page.getByRole('alertdialog')
    await expect(confirmation).toBeVisible()
    // Opening the confirmation is still read-only.
    sql(`IF EXISTS (SELECT 1 FROM dbo.LabRequests WHERE OrganizationId IN (${ids})) THROW 51000, 'Opening confirmation wrote a request',1;`)
    await confirmation.getByRole('button', { name: 'Confirmar importación' }).click()
    await expect(panel.getByText('Solicitudes creadas: 1')).toBeVisible()
    await expect(steps.locator('[aria-current=step]')).toHaveText(/Recibo/)
    await scene(page, "Importación · recibo y resultado confirmado")
    sql(`IF (SELECT COUNT(*) FROM dbo.LabRequests WHERE OrganizationId=${north} AND Subject=N'${subject}' AND Notes=N'=literal')<>1
        THROW 51000, 'Commit did not create exactly one original request',1;
      IF (SELECT COUNT(*) FROM dbo.LabRequestLines l JOIN dbo.LabRequests r ON r.OrganizationId=l.OrganizationId AND r.RequestId=l.RequestId
        WHERE r.OrganizationId=${north} AND r.Subject=N'${subject}' AND l.[Text]=N'First line fixture')<>1
        THROW 51000, 'Commit lines missing',1;
      IF EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=${south}) THROW 51000, 'Cross-organization import',1;`)

    await scene(page, "Indicadores · validar intervalo y navegar al documento real")
    // Reuse the same committed real row for dashboard and request workspace.
    await goModule(page, `/organizations/${north}/dashboard`)
    const dashboard = page.getByRole('region', { name: 'Indicadores', exact: true })
    const start = dashboard.getByLabel('Fecha inicial (UTC)')
    const end = dashboard.getByLabel('Fecha final (UTC)')
    await start.fill('2099-12-31')
    await end.fill('2000-01-01')
    await dashboard.getByRole('button', { name: 'Aplicar período' }).click()
    await expect(dashboard.getByText('Fechas no válidas', { exact: true })).toBeVisible()
    await expect(start).toHaveAttribute('aria-invalid', 'true')
    await expect(end).toHaveAttribute('aria-invalid', 'true')
    await start.fill('2000-01-01')
    await end.fill('2099-12-31')
    await dashboard.getByRole('button', { name: 'Aplicar período' }).click()
    await expect(start).toHaveAttribute('aria-invalid', 'false')
    await expect(dashboard.getByRole('button', { name: /Borrador.*1/ })).toBeVisible()
    await reflow(page, dashboard)
    await scene(page, "Indicadores · desglose y editor")
    await dashboard.getByRole('button', { name: /Borrador.*1/ }).click()
    const detail = dashboard.getByRole('region', { name: 'Ver registros', exact: true })
    await detail.getByRole('row').filter({ hasText: subject }).getByRole('button', { name: /Abrir solicitud / }).click()
    const editor = page.getByRole('dialog', { name: 'Detalle de solicitud', exact: true })
    await expect(editor.getByLabel('Asunto')).toHaveValue(subject)
    const requestId = new URL(page.url()).searchParams.get('requestId')
    expect(requestId).toMatch(/^[1-9]\d{0,18}$/)
    const editorTabs = editor.getByRole('navigation', { name: 'Documentos abiertos' })
    await expect(editorTabs.getByRole('button', { name: `Solicitud #${requestId}`, exact: true })).toHaveAttribute('aria-current', 'page')
    await editor.locator('form').getByRole('button', { name: /^(Cancelar|Cerrar)$/ }).click()
    await expect(editor).toHaveCount(0)
    const tabs = page.getByRole('navigation', { name: 'Documentos abiertos' })
    await reflow(page, tabs)
    await tabs.getByRole('button', { name: `Cerrar documento #${requestId}`, exact: true }).click()
    await expect(tabs).toHaveCount(0)

    await goModule(page, `/organizations/${north}/imports`)
    await scene(page,'Importación XLSX · vista previa y confirmación de un archivo Excel real')
    const excelSubject='Solicitud Excel '+tag
    await file.setInputFiles({name:'solicitudes.xlsx',mimeType:'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet',buffer:importWorkbook(test.info().outputPath('xlsx-source'),excelSubject)})
    await panel.getByRole('button',{name:'Cargar y obtener vista previa'}).click()
    await expect(panel.getByText(excelSubject,{exact:true})).toBeVisible()
    await expect(panel.getByText('Nota desde Excel',{exact:true})).toBeVisible()
    await panel.getByRole('button',{name:'Confirmar importación',exact:true}).click()
    await page.getByRole('alertdialog').getByRole('button',{name:'Confirmar importación'}).click()
    await expect(panel.getByText('Solicitudes creadas: 1')).toBeVisible()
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
