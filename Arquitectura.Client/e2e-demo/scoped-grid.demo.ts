import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { goModule, fixtureEnabled, login, register, sql } from '../e2e/fixtures/organizationFixture'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('scoped request grid keeps exact BIGINT selection, columns, views and rows across companies', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires disposable Integration SQL service')
  test.setTimeout(900_000)
  const member = await register()
  const admin = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 4n).toString()
  const south = (BigInt(north) + 1n).toString()
  const first = (BigInt(north) + 2n).toString()
  const second = (BigInt(first) + 1n).toString()
  const ids = `${north},${south}`
  const a = `North selected ${tag}`
  const b = `North other ${tag}`
  const own = `South own ${tag}`
  const other = `South other ${tag}`
  try {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'North-${tag}',1),(${south},N'South-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES
      (${north},${member.id},1),(${south},${member.id},1),(${north},${admin.id},1),(${south},${admin.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Grid member'),(${south},N'Grid member'),(${north},N'Grid admin'),(${south},N'Grid admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT OrganizationId,RoleId,CASE WHEN OrganizationId=${north} THEN 'requests.read' ELSE 'requests.read.own' END FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids}) AND Name=N'Grid member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT OrganizationId,RoleId,'requests.notes.read' FROM dbo.OrganizationRoles WHERE OrganizationId=${north} AND Name=N'Grid member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('organizations.members.manage'),('organizations.roles.manage')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Grid admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId)
      SELECT OrganizationId,CASE WHEN Name=N'Grid admin' THEN ${admin.id} ELSE ${member.id} END,RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      SET IDENTITY_INSERT dbo.LabRequests ON;
      INSERT dbo.LabRequests(OrganizationId,RequestId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc) VALUES
      (${north},${first},N'${a}',N'North secret ${tag}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME()),
      (${north},${second},N'${b}',NULL,'draft',${admin.id},${admin.id},SYSUTCDATETIME(),SYSUTCDATETIME()),
      (${south},${first},N'${own}',N'South hidden ${tag}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME()),
      (${south},${second},N'${other}',NULL,'draft',${admin.id},${admin.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      SET IDENTITY_INSERT dbo.LabRequests OFF;
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text])
      SELECT OrganizationId,RequestId,1,N'Disposable detail line' FROM dbo.LabRequests WHERE OrganizationId IN (${ids});
      COMMIT TRANSACTION;`)
    await scene(page,"03 · Workspace: navegar por módulos y elegir empresa");
    await login(page, member)
    const select = page.getByRole('combobox', { name: 'Empresa', exact: true })
    const grid = page.getByRole('region', { name: 'Solicitudes de laboratorio', exact: true })
    await expect(select.locator(`option[value="${north}"]`)).toHaveCount(1)
    await select.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    await expect(grid.getByText(a, { exact: true })).toBeVisible()
    await expect(grid.getByText(b, { exact: true })).toBeVisible()
    await expect(grid.getByText(first, { exact: true })).toBeVisible()
    await expect(grid.getByText(second, { exact: true })).toBeVisible()
    await scene(page,"03 · Ctrl+K: búsqueda de solicitudes autorizadas");
    await page.keyboard.press('Control+k')
    const globalSearch = page.getByLabel('Búsqueda global de solicitudes')
    await expect(globalSearch).toBeFocused()
    await globalSearch.fill(a)
    await page.getByRole('button',{name:'Buscar solicitudes',exact:true}).click()
    const result = page.getByRole('list',{name:'Resultados de búsqueda'})
    await expect(result.getByRole('button',{name:`${a} · #${first}`})).toBeVisible()
    await expect(result.getByRole('button')).toHaveCount(1)
    await page.getByRole('button',{name:'Limpiar búsqueda'}).click()
    await scene(page,"03 · Favoritos y navegación del módulo");
    await page.getByRole('button',{name:'Marcar favorito: Solicitudes de laboratorio'}).click()
    await expect(page.getByRole('button',{name:'Marcar favorito: Solicitudes de laboratorio'})).toHaveAttribute('aria-pressed','true')
    await goModule(page, `/organizations/${north}/requests`)
    await expect(page.getByRole('navigation',{name:'Menú de módulos'}).locator(`a[href="/organizations/${north}/requests"]`).first()).toHaveAttribute('aria-current','page')

    const scopedMenu=page.getByRole('navigation',{name:'Menú de módulos'})
    await scene(page,"10 · Indicadores: contadores, estados y período");
    await goModule(page, `/organizations/${north}/dashboard`)
    await expect(scopedMenu.locator(`a[href="/organizations/${north}/dashboard"]`).first()).toHaveAttribute('aria-current','page')
    const dashboard=page.getByRole('region',{name:'Indicadores',exact:true})
    await dashboard.getByLabel('Fecha inicial (UTC)').fill('2000-01-01')
    await dashboard.getByLabel('Fecha final (UTC)').fill('2000-01-02')
    await dashboard.getByRole('button',{name:'Aplicar período'}).click()
    await expect(dashboard.getByText('Sin solicitudes',{exact:true})).toBeVisible()
    await dashboard.getByLabel('Fecha final (UTC)').fill('2099-12-31')
    await dashboard.getByRole('button',{name:'Aplicar período'}).click()
    await expect(dashboard.getByRole('button',{name:/Borrador.*2/})).toBeVisible()
    await scene(page,"10 · Desglose exacto del indicador a DataGrid y solicitud");
    await dashboard.getByRole('button',{name:/Borrador.*2/}).click()
    const detail=dashboard.getByRole('region',{name:'Ver registros'})
    await expect(detail.getByText(a,{exact:true})).toBeVisible()
    await expect(detail.getByText(b,{exact:true})).toBeVisible()
    await detail.getByRole('row').filter({hasText:a}).getByRole('button',{name:/Abrir solicitud /}).click()
    const original=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true})
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${north}/requests` && url.searchParams.get('requestId') === first)
    await expect(original.getByLabel('Asunto')).toHaveValue(a)
    await original.locator('form').getByRole('button',{name:'Cerrar',exact:true}).click()
    await expect(original).toHaveCount(0)
    await expect(scopedMenu.locator(`a[href="/organizations/${north}/requests"]`).first()).toHaveAttribute('aria-current','page')
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${north}/requests` && !url.search)
    await scene(page,"14 · DataGrid de empresa: ocultación de columnas según permiso");
    await grid.getByRole('button', { name: 'Columnas', exact: true }).click()
    await grid.getByLabel('Mostrar u ocultar Notas').check()
    await grid.getByRole('button', { name: 'Columnas', exact: true }).click()
    await expect(grid.getByText(`North secret ${tag}`, { exact: true })).toBeVisible()
    await scene(page,"14 · DataGrid de empresa: guardar vista privada");
    const view = `North view ${tag}`
    await grid.getByRole('button', { name: 'Vistas', exact: true }).click()
    await grid.getByLabel('Nombre de la nueva vista').fill(view)
    await grid.getByRole('button', { name: 'Guardar vista' }).click()
    await expect(grid.getByRole('button', { name: `Aplicar vista ${view}` })).toBeVisible()
    await grid.getByRole('button', { name: 'Vistas', exact: true }).click()
    await scene(page,"14 · DataGrid de empresa: selección y exportación exacta");
    await grid.getByLabel(`Seleccionar fila ${first}`, { exact: true }).check()
    await grid.getByRole('button', { name: 'Exportar', exact: true }).click()
    await grid.getByRole('menuitem', { name: 'Exportar filas seleccionadas (CSV)' }).click()
    const downloadButton = grid.getByRole('button', { name: 'Descargar CSV', exact: true })
    await expect(downloadButton).toBeVisible({ timeout: 45_000 })
    const downloaded = page.waitForEvent('download')
    await downloadButton.click()
    const download = await downloaded
    const file = await readFile(await download.path(), 'utf8')
    expect(file).toContain(first)
    expect(file).toContain(a)
    expect(file).not.toContain(second)
    expect(file).not.toContain(b)
    await scene(page,"02 · Cambiar a otra empresa y limpiar estado de navegación");
    await select.selectOption(south)
    await expect(grid.getByText(own, { exact: true })).toBeVisible()
    await goModule(page, `/organizations/${south}/dashboard`)
    await expect(dashboard.getByRole('button',{name:/Borrador.*1/})).toBeVisible()
    await dashboard.getByRole('button',{name:/Borrador.*1/}).click()
    await expect(detail.getByText(own,{exact:true})).toBeVisible()
    await expect(detail.getByText(other,{exact:true})).toHaveCount(0)
    await expect(detail.getByText(a,{exact:true})).toHaveCount(0)
    await dashboard.getByRole('button',{name:'Cerrar desglose'}).click()
    await goModule(page, `/organizations/${south}/requests`)

    await expect(grid.getByText(other, { exact: true })).toHaveCount(0)
    await expect(page.getByRole('button',{name:'Marcar favorito: Solicitudes de laboratorio'})).toHaveAttribute('aria-pressed','false')
    await scene(page,"03 · Búsqueda sin revelar registros de otro propietario");
    await globalSearch.fill(other)
    await page.getByRole('button',{name:'Buscar solicitudes',exact:true}).click()
    await expect(page.getByText('No hay coincidencias autorizadas.')).toBeVisible()
    await page.getByRole('button',{name:'Limpiar búsqueda'}).click()

    await expect(grid.getByText(a, { exact: true })).toHaveCount(0)
    await expect(grid.getByLabel(`Seleccionar fila ${first}`, { exact: true })).not.toBeChecked()
    await grid.getByRole('button', { name: 'Columnas', exact: true }).click()
    await expect(grid.getByLabel('Mostrar u ocultar Notas')).toHaveCount(0)
    await grid.getByRole('button', { name: 'Columnas', exact: true }).click()
    await grid.getByRole('button', { name: 'Vistas', exact: true }).click()
    await expect(grid.getByRole('button', { name: `Aplicar vista ${view}` })).toHaveCount(0)
    await expect(grid.getByLabel('Compartir vista', { exact: true })).toHaveCount(0)
    await grid.getByRole('button', { name: 'Vistas', exact: true }).click()
    await goModule(page, '/laboratory/weather')
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
    await expect(grid).toHaveCount(0)
    await expect(select).toHaveValue('')
    await select.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    await expect(grid.getByText(a, { exact: true })).toBeVisible()
    await grid.getByRole('button', { name: 'Vistas', exact: true }).click()
    await expect(grid.getByRole('button', { name: `Aplicar vista ${view}` })).toBeVisible()
  } finally {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.ExportRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTableViews WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferences WHERE OrganizationId IN (${ids});
      DECLARE @outboxCleanupLocks BIGINT;
      SELECT @outboxCleanupLocks=COUNT_BIG(*) FROM dbo.LabRequestOutbox o WITH(UPDLOCK,HOLDLOCK)
        JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotifications WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId IN (${ids});
      DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId IN (${ids});
      DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId IN (${ids});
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
