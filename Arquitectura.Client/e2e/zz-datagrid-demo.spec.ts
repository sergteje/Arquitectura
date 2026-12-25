import { test, expect, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'

// Recording-only fixture. The app, HTTP API, SQL procedures, Redis and Hangfire are real.
// The only injected UI is the Spanish caption and pointer indicator for the video.
test.use({
  viewport: { width: 1440, height: 900 },
  colorScheme: 'light',
  video: { mode: 'on', size: { width: 1440, height: 900 } },
})

async function chapter(page: Page, title: string) {
  await page.evaluate((text) => {
    let banner = document.getElementById('datagrid-demo-caption')
    if (!banner) {
      banner = document.createElement('div')
      banner.id = 'datagrid-demo-caption'
      banner.setAttribute('aria-hidden', 'true')
      Object.assign(banner.style, {
        position: 'fixed', top: '9px', left: '50%', transform: 'translateX(-50%)',
        background: '#14283e', color: 'white', padding: '9px 18px',
        border: '1px solid #65d8c8', borderRadius: '9px',
        font: '600 16px system-ui, sans-serif', boxShadow: '0 4px 16px #0f172a44',
        zIndex: '2147483647', pointerEvents: 'none', whiteSpace: 'nowrap',
      })
      document.body.appendChild(banner)
    }
    banner.textContent = text
  }, title)
  await page.waitForTimeout(800) // editorial pause for the recording, not an assertion
}

const dateAt = (offset: number) => new Date(Date.now() + offset * 86400000).toISOString().slice(0, 10)

async function rows(page: Page, expected: number) {
  await expect(page.getByRole('navigation', { name: 'Pagination' })
    .getByText(`${expected} rows`, { exact: true })).toBeVisible({ timeout: 15000 })
}

async function pause(page: Page, milliseconds = 1600) {
  await page.waitForTimeout(milliseconds) // let the viewer see the verified state
}

test('DataGrid real demonstration', async ({ page, request }, info) => {
  test.setTimeout(240000)
  const api = process.env.VITE_API_URL ?? 'http://localhost:8080'
  const prefix = `Demo ${randomUUID().slice(0, 6)}`
  const email = `datagrid-demo-${randomUUID()}@example.invalid`
  const password = `Demo-${randomUUID()}!aA9`
  const viewName = 'Vista soleada'
  const sunny = `${prefix} Soleado`
  const rain = `${prefix} Lluvia`
  const cloudy = `${prefix} Nubes`

  await page.addInitScript(() => {
    document.addEventListener('pointermove', (event) => {
      if (!document.body) return
      let cursor = document.getElementById('datagrid-demo-pointer')
      if (!cursor) {
        cursor = document.createElement('div')
        cursor.id = 'datagrid-demo-pointer'
        cursor.setAttribute('aria-hidden', 'true')
        Object.assign(cursor.style, {
          position: 'fixed', width: '20px', height: '20px', borderRadius: '50%',
          border: '2px solid #18a79c', background: '#18a79c22',
          pointerEvents: 'none', zIndex: '2147483646', transform: 'translate(-50%, -50%)',
        })
        document.body.appendChild(cursor)
      }
      cursor.style.left = `${event.clientX}px`
      cursor.style.top = `${event.clientY}px`
    })
    document.addEventListener('pointerdown', () => {
      const cursor = document.getElementById('datagrid-demo-pointer')
      if (!cursor) return
      cursor.animate([{ scale: 1, background: '#18a79c88' }, { scale: 2, background: '#18a79c11' }], 350)
    })
  })

  // Register a disposable account using the real UI; then seed real forecast API records.
  await page.goto('/login')
  await page.getByRole('button', { name: 'Register' }).click()
  await page.getByLabel('First Name').fill('Demo')
  await page.getByLabel('Last Name').fill('DataGrid')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  const registered = page.waitForResponse(response => response.url().endsWith('/api/auth/register') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Create Account' }).click()
  const response = await registered
  expect(response.ok()).toBe(true)
  const { accessToken } = await response.json() as { accessToken: string }
  expect(accessToken).toBeTruthy()
  await page.waitForURL('/', { timeout: 15000 })
  await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
  await chapter(page, 'Preparación · entorno de integración real, datos ficticios')
  const samples = [
    { summary: sunny, temperatures: [24, 26, 28, 30, 32, 34, 36, 38] },
    { summary: rain, temperatures: [3, 5, 7, 9, 11, 13, 15, 17] },
    { summary: cloudy, temperatures: [-4, -2, 0, 2, 4, 6, 8, 10] },
  ]
  for (const sample of samples) {
    for (const [index, temperatureC] of sample.temperatures.entries()) {
      const seed = await request.post(`${api}/api/weatherforecast`, {
        headers: { Authorization: `Bearer ${accessToken}` },
        data: { date: dateAt(index % 4 + 1), temperatureC, summary: sample.summary },
      })
      expect(seed.ok()).toBe(true)
    }
  }

  await chapter(page, '01 · Búsqueda global y paginación en servidor')
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(prefix + ' ')
  await rows(page, 24)
  const pagination = page.getByRole('navigation', { name: 'Pagination' })
  await pagination.scrollIntoViewIfNeeded()
  await page.getByLabel('Rows per page').selectOption('10')
  await expect(pagination.getByText('Page 1 of 3')).toBeVisible()
  await pause(page)
  await pagination.getByRole('button', { name: 'Next page' }).click()
  await expect(pagination.getByText('Page 2 of 3')).toBeVisible()
  await pause(page)
  await pagination.getByRole('button', { name: 'Previous page' }).click()
  await expect(pagination.getByText('Page 1 of 3')).toBeVisible()
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(sunny)
  await rows(page, 8)
  await expect(page.getByText(sunny, { exact: true }).first()).toBeVisible()
  await pause(page)
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(prefix + ' ')
  await rows(page, 24)

  await chapter(page, '02 · Ordenación ascendente y descendente')
  const temperatureHeader = page.getByRole('columnheader', { name: 'Temperatura (°C)' })
  const temperatureCells = page.locator('tbody tr td[data-column-key="TemperatureC"]')
  await page.getByRole('button', { name: 'Sort by Temperatura (°C)' }).click()
  await expect(temperatureHeader).toHaveAttribute('aria-sort', 'ascending')
  await expect(temperatureCells.first()).toContainText('-4°C', { timeout: 15000 })
  await pause(page)
  await page.getByRole('button', { name: 'Sort by Temperatura (°C)' }).click()
  await expect(temperatureHeader).toHaveAttribute('aria-sort', 'descending')
  await expect(temperatureCells.first()).toContainText('38°C', { timeout: 15000 })
  await pause(page)

  await chapter(page, '03 · Selección de filas y selección de página')
  const rowCheckboxes = page.getByRole('checkbox', { name: /^Select row / })
  await rowCheckboxes.nth(0).check()
  await rowCheckboxes.nth(1).check()
  await expect(page.getByText('2 selected', { exact: true })).toBeVisible()
  await pause(page)
  await page.getByRole('button', { name: 'Clear selection' }).click()
  await page.getByRole('checkbox', { name: 'Select all rows on page' }).check()
  await expect(page.getByText('10 selected', { exact: true })).toBeVisible()
  await pause(page)
  await page.getByRole('button', { name: 'Clear selection' }).click()

  await chapter(page, '04 · Filtro simple: temperatura superior a 20 °C')
  await page.getByRole('button', { name: 'Add filter', exact: true }).click()
  await page.getByLabel('Filter column').selectOption('TemperatureC')
  await page.getByLabel('Filter operator').selectOption('greaterThan')
  await page.getByLabel('Filter value').fill('20')
  await pause(page)
  await page.getByRole('button', { name: 'Apply', exact: true }).click()
  await rows(page, 8)
  await pause(page)
  await page.getByRole('button', { name: 'Clear filters' }).click()
  await rows(page, 24)

  await chapter(page, '05 · Filtros anidados OR / AND')
  await page.getByRole('button', { name: 'Add filter group' }).click()
  const group = page.getByRole('group', { name: 'Filter group', exact: true })
  await group.getByLabel('Group operator').selectOption('or')
  await group.getByRole('button', { name: 'Add rule' }).click()
  await group.getByLabel('Filter column').selectOption('TemperatureC')
  await group.getByLabel('Filter operator').selectOption('greaterThan')
  await group.getByLabel('Filter value').fill('30')
  await group.getByRole('button', { name: 'Add subgroup' }).click()
  const subgroup = page.getByRole('group', { name: 'Subgroup 1', exact: true })
  await subgroup.getByRole('button', { name: 'Add rule' }).click()
  await subgroup.getByLabel('Filter column').selectOption('TemperatureC')
  await subgroup.getByLabel('Filter operator').selectOption('lessThan')
  await subgroup.getByLabel('Filter value').fill('0')
  await pause(page, 2200)
  await page.getByRole('button', { name: 'Apply filter group' }).click()
  await rows(page, 6)
  await pause(page)
  await page.getByRole('button', { name: 'Edit filter group' }).click()
  await page.getByLabel('Group operator').first().selectOption('and')
  await page.getByRole('button', { name: 'Apply filter group' }).click()
  await expect(page.getByText('No forecasts found')).toBeVisible({ timeout: 15000 })
  await rows(page, 0)
  await pause(page)
  await page.getByRole('button', { name: 'Clear filters' }).click()
  await rows(page, 24)

  await chapter(page, '06 · Agrupación, agregados y detalle bajo demanda')
  await page.getByLabel('Group by', { exact: true }).selectOption('Summary')
  const groupRows = page.locator('tr[data-group-row="true"]')
  const detailRows = page.locator('tr[data-detail-row="true"]')
  await expect(groupRows).toHaveCount(3, { timeout: 15000 })
  await expect(groupRows.filter({ hasText: sunny })).toContainText('(8)')
  await expect(groupRows.filter({ hasText: sunny })).toContainText('31°C')
  await pause(page, 2400)
  await page.getByRole('button', { name: `Expand group ${sunny}` }).click()
  await expect(detailRows).toHaveCount(8, { timeout: 15000 })
  await expect(detailRows.getByText('38°C', { exact: true })).toHaveCount(1)
  await pause(page, 2300)
  await page.getByRole('button', { name: `Collapse group ${sunny}` }).click()
  await expect(detailRows).toHaveCount(0)
  await page.getByRole('button', { name: 'Add grouping level' }).click()
  const dateGrouping = page.waitForResponse(response => {
    if (!response.url().endsWith('/api/datatable/WeatherForecasts/data') || response.request().method() !== 'POST' || !response.ok()) return false
    const query = response.request().postDataJSON()
    return JSON.stringify(query.groupBy) === JSON.stringify(['Summary', 'Date'])
  })
  await page.getByLabel('Group by level 2').selectOption('Date')
  const groupedData = await (await dateGrouping).json() as { items: unknown[] }
  expect(groupedData.items).toHaveLength(15)
  await expect(groupRows).toHaveCount(15, { timeout: 15000 })
  await pause(page, 2000)
  await page.getByRole('button', { name: `Collapse group ${sunny}` }).click()
  await expect(groupRows).toHaveCount(11)
  await pause(page)
  await page.getByRole('button', { name: `Expand group ${sunny}` }).click()
  await expect(groupRows).toHaveCount(15)
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await expect(page.getByRole('menuitem', { name: 'Export current page (ungroup first)' })).toBeDisabled()
  await expect(page.getByRole('menuitem', { name: 'Export all filtered rows (ungrouped)' })).toBeEnabled()
  await pause(page)
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await page.getByLabel('Group by', { exact: true }).selectOption('')
  await rows(page, 24)

  await chapter(page, '07 · Personalización: columnas, fijación, ancho y densidad')
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  await page.getByLabel('Toggle Resumen').uncheck()
  await expect(page.getByRole('columnheader', { name: 'Resumen' })).toHaveCount(0)
  await page.getByLabel('Toggle Creado', { exact: true }).check()
  await expect(page.getByRole('columnheader', { name: 'Creado', exact: true })).toBeVisible()
  await page.getByRole('button', { name: 'Move Fecha left' }).click()
  await page.getByLabel('Pin Fecha').selectOption('left')
  await pause(page, 2100)
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  const resize = page.getByRole('separator', { name: 'Resize Fecha' })
  const oldWidth = Number(await resize.getAttribute('aria-valuenow'))
  await resize.focus()
  await page.keyboard.press('ArrowRight')
  await expect(resize).toHaveAttribute('aria-valuenow', String(oldWidth + 10))
  await page.getByLabel('Density').selectOption('compact')
  await expect(page.locator('tbody tr[data-density="compact"]').first()).toBeVisible()
  await pause(page, 2300)
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  await page.getByLabel('Toggle Resumen').check()
  await page.getByLabel('Toggle Creado', { exact: true }).uncheck()
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  await expect(page.getByRole('columnheader', { name: 'Resumen' })).toBeVisible()

  await chapter(page, '08 · Guardar y recuperar una vista personalizada')
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(sunny)
  await rows(page, 8)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await page.getByLabel('New view name').fill(viewName)
  await page.getByRole('button', { name: 'Save view' }).click()
  await expect(page.getByRole('button', { name: `Apply view ${viewName}` })).toBeVisible({ timeout: 15000 })
  await page.getByRole('button', { name: `Set ${viewName} as default` }).click()
  await expect(page.getByRole('listitem').filter({ hasText: viewName }).getByText('Default', { exact: true })).toBeVisible({ timeout: 15000 })
  await pause(page, 2100)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await page.getByLabel('Density').selectOption('comfortable')
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(prefix + ' ')
  await rows(page, 24)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await page.getByRole('button', { name: `Apply view ${viewName}` }).click()
  await expect(page.getByLabel('Density')).toHaveValue('compact')
  await expect(page.getByRole('searchbox', { name: 'Search', exact: true })).toHaveValue(sunny)
  await rows(page, 8)
  await pause(page, 2000)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await pause(page, 1600)

  await chapter(page, '09 · Preferencias persistidas al volver a iniciar sesión')
  // Applying a view is a transient layout override, not a preference edit. Explicitly
  // edit the density and wait for the real server write before testing persistence.
  await page.getByLabel('Density').selectOption('spacious')
  const savedPreference = page.waitForResponse(response => {
    if (!response.url().endsWith('/api/datatable/WeatherForecasts/preferences') || response.request().method() !== 'PUT' || !response.ok()) return false
    return response.request().postDataJSON()?.preferences?.density === 'compact'
  }, { timeout: 15000 })
  await page.getByLabel('Density').selectOption('compact')
  expect((await savedPreference).ok()).toBe(true)
  await pause(page)
  // Credentials are memory-only; the test account and password are disposable.
  await page.reload()
  await expect(page).toHaveURL(/\/login$/)
  await chapter(page, '09 · Preferencias persistidas al volver a iniciar sesión')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  await page.locator('form').getByRole('button', { name: 'Sign In' }).click()
  await page.waitForURL('/', { timeout: 15000 })
  await expect(page.getByLabel('Density')).toHaveValue('compact', { timeout: 15000 })
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await expect(page.getByRole('button', { name: `Apply view ${viewName}` })).toBeVisible({ timeout: 15000 })
  await pause(page, 1800)
  await page.getByRole('button', { name: `Apply view ${viewName}` }).click()
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await rows(page, 8)
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(prefix + ' ')
  await rows(page, 24)

  await chapter(page, '10 · Exportación CSV real en segundo plano (Hangfire)')
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await pause(page)
  await page.getByRole('menuitem', { name: 'Export all filtered', exact: true }).click()
  await expect(page.getByText(/^Export ready/)).toBeVisible({ timeout: 90000 })
  await pause(page, 1800)
  const downloadPromise = page.waitForEvent('download')
  await page.getByRole('button', { name: 'Download CSV' }).click()
  const download = await downloadPromise
  const csvPath = info.outputPath('datagrid-demo.csv')
  await download.saveAs(csvPath)
  const csv = await readFile(csvPath, 'utf8')
  expect(csv).toContain(sunny)
  expect(csv).toContain(rain)
  expect(csv).toContain(cloudy)
  expect(csv.trim().split(/\r?\n/)).toHaveLength(25)
  await chapter(page, 'CSV descargado y comprobado · 24 filas de datos + cabecera')
  await pause(page, 2600)

  await chapter(page, '11 · Crear, editar y eliminar desde el DataGrid')
  const record = `${prefix} Registro de prueba`
  // A real UI create, edit and delete. The temporary row is removed afterwards.
  await page.getByRole('button', { name: 'Create', exact: true }).click()
  await page.getByLabel('Date', { exact: true }).fill(dateAt(1))
  await page.getByLabel('Temperature (°C)').fill('18')
  await page.getByLabel('Summary').fill(record)
  await pause(page)
  await page.getByRole('button', { name: 'Create Forecast' }).click()
  await expect(page.getByText('Forecast created successfully').last()).toBeVisible({ timeout: 15000 })
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(record)
  const row = page.getByRole('row').filter({ hasText: record })
  await expect(row).toHaveCount(1)
  await pause(page, 1400)
  await row.getByRole('button', { name: 'Edit', exact: true }).click()
  await page.getByLabel('Temperature (°C)').fill('22')
  await page.getByRole('button', { name: 'Update Forecast' }).click()
  await expect(page.getByText('Forecast updated successfully').last()).toBeVisible({ timeout: 15000 })
  await expect(row).toContainText('22°C')
  await pause(page, 1800)
  await row.getByRole('button', { name: 'Delete', exact: true }).click()
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete', exact: true }).click()
  await expect(page.getByText('Forecast deleted').last()).toBeVisible({ timeout: 15000 })
  await expect(row).toHaveCount(0, { timeout: 15000 })
  await page.getByRole('searchbox', { name: 'Search', exact: true }).fill(prefix + ' ')
  await rows(page, 24)
  await page.getByLabel('Rows per page').selectOption('20')
  await expect(pagination.getByText('Page 1 of 2')).toBeVisible()
  await page.getByRole('heading', { name: 'Weather Forecasts' }).scrollIntoViewIfNeeded()
  await chapter(page, 'FIN · 11 escenarios comprobados sobre API, SQL Server y Redis reales')
  await pause(page, 3500)
})
