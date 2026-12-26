import { test, expect, type Page, type TestInfo } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { execFileSync } from 'node:child_process'
import type { Locator } from '@playwright/test'

// Recording-only fixture. The app, HTTP API, SQL procedures, Redis and Hangfire are real.
// The only injected UI is the Spanish caption and pointer indicator for the video.
test.describe.configure({ retries: 0 })
test.use({
  viewport: { width: 1440, height: 900 },
  colorScheme: 'light',
  video: { mode: 'on', size: { width: 1440, height: 900 } },
  launchOptions: { slowMo: 260 },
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
        font: '600 18px system-ui, sans-serif', boxShadow: '0 4px 16px #0f172a44',
        zIndex: '2147483647', pointerEvents: 'none', whiteSpace: 'nowrap',
      })
      document.body.appendChild(banner)
    }
    banner.textContent = text
  }, title)
  await page.waitForTimeout(1900) // editorial pause for the recording, not an assertion
}

const dateAt = (offset: number) => new Date(Date.now() + offset * 86400000).toISOString().slice(0, 10)

async function rows(page: Page, expected: number) {
  await expect(page.getByRole('navigation', { name: 'Pagination' })
    .getByText(`${expected} rows`, { exact: true })).toBeVisible({ timeout: 15000 })
}

async function pause(page: Page, milliseconds = 1600) {
  await page.waitForTimeout(milliseconds + 1400) // let the viewer see the verified state
}

async function typeText(locator: Locator, text: string) {
  await locator.fill('')
  await locator.pressSequentially(text, { delay: 48 })
}



async function exportFile(page: Page, info: TestInfo, menuLabel: string, format: 'csv' | 'xlsx', output: string) {
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  const action = page.getByRole('menuitem', { name: menuLabel, exact: true })
  await expect(action).toBeEnabled()
  await pause(page, 1100)
  const submitted = page.waitForResponse(response => response.request().method() === 'POST'
    && response.url().endsWith('/api/datatable/WeatherForecasts/export') && response.ok())
  await action.click()
  const response = await submitted
  const body = await response.json() as { requestId: string }
  expect(body.requestId).toBeTruthy()
  const compactId = body.requestId.replaceAll('-', '')
  await expect(page.getByText(new RegExp(`^Export ready: .*${compactId}\\.${format}$`, 'i'))).toBeVisible({ timeout: 90000 })
  await pause(page, 1200)
  const [download, fileResponse] = await Promise.all([
    page.waitForEvent('download'),
    page.waitForResponse(res => /\/api\/datatable\/exports\/.*\/download$/.test(res.url())),
    page.getByRole('button', { name: format === 'csv' ? 'Download CSV' : 'Download Excel', exact: true }).click(),
  ])
  expect(fileResponse.ok()).toBe(true)
  expect(fileResponse.headers()['content-type']).toContain(
    format === 'csv' ? 'text/csv' : 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')
  expect(download.suggestedFilename()).toMatch(new RegExp(`\\.${format}$`, 'i'))
  const path = info.outputPath(output)
  await download.saveAs(path)
  return { path, payload: response.request().postDataJSON() }
}

function csvIds(csv: string) {
  // All demo sample summaries are fictitious and contain no comma/newline.
  const [header, ...rows] = csv.trim().split(/\r?\n/).map(line => line.split(','))
  const idIndex = header.findIndex(cell => cell.replace(/^\uFEFF/, '').replaceAll('"', '') === 'ID')
  expect(idIndex).toBeGreaterThanOrEqual(0)
  return rows.map(row => Number(row[idIndex].replaceAll('"', ''))).sort((a, b) => a - b)
}

async function selectedWorkbookIds(page: Page, path: string) {
  const xml = execFileSync('unzip', ['-p', path, 'xl/worksheets/sheet1.xml'], { encoding: 'utf8' })
  return page.evaluate(xml => {
    const sheet = new DOMParser().parseFromString(xml, 'application/xml')
    const rows = [...sheet.getElementsByTagNameNS('*', 'row')]
    const cells = (row: Element) => [...row.getElementsByTagNameNS('*', 'c')]
    const textOf = (cell: Element, name: string) => [...cell.getElementsByTagNameNS('*', name)].map(n => n.textContent ?? '').join('')
    const index = cells(rows[0]).findIndex(cell => textOf(cell, 't') === 'ID')
    if (index < 0) throw new Error('No ID header in workbook')
    return rows.slice(1).map(row => Number(textOf(cells(row)[index], 'v'))).sort((a, b) => a - b)
  }, xml)
}

// Preview the real downloaded OOXML workbook in a recording-only overlay.
// The app and export request are still real; no substituted table API.
async function previewWorkbook(
  page: Page,
  path: string,
  expected: { sunny: string; rain: string; cloudy: string },
) {
  const members = execFileSync('unzip', ['-Z1', path], { encoding: 'utf8' }).split(/\r?\n/)
  const extract = (name: string) => execFileSync('unzip', ['-p', path, name], { encoding: 'utf8' })
  const workbookXml = extract('xl/workbook.xml')
  const stylesXml = extract('xl/styles.xml')
  const worksheetXml = extract('xl/worksheets/sheet1.xml')
  const sharedStringsXml = members.includes('xl/sharedStrings.xml') ? extract('xl/sharedStrings.xml') : ''
  expect(stylesXml).toContain('yyyy-mm-dd')
  const workbook = await page.evaluate(({ workbookXml, worksheetXml, sharedStringsXml }) => {
    const parse = (xml: string) => new DOMParser().parseFromString(xml, 'application/xml')
    const worksheet = parse(worksheetXml)
    const sheetNames = [...parse(workbookXml).getElementsByTagNameNS('*', 'sheet')].map(sheet => sheet.getAttribute('name'))
    const textOf = (node: Element, name: string) => [...node.getElementsByTagNameNS('*', name)].map(n => n.textContent ?? '').join('')
    const shared = sharedStringsXml ? [...parse(sharedStringsXml).getElementsByTagNameNS('*', 'si')].map(si => textOf(si, 't')) : []
    const rows = [...worksheet.getElementsByTagNameNS('*', 'row')].map(row =>
      [...row.getElementsByTagNameNS('*', 'c')].map(cell => {
        const type = cell.getAttribute('t') ?? 'n'
        const raw = type === 'inlineStr' ? textOf(cell, 't') : textOf(cell, 'v')
        const value = type === 's' ? shared[Number(raw)] : raw
        return { value, type, style: cell.getAttribute('s') }
      }),
    )
    return { sheetNames, rows, formulas: worksheet.getElementsByTagNameNS('*', 'f').length }
  }, { workbookXml, worksheetXml, sharedStringsXml })
  expect(workbook.sheetNames).toEqual(['Data'])
  expect(workbook.formulas).toBe(0)
  expect(workbook.rows).toHaveLength(25)
  const [header, ...data] = workbook.rows
  const indices = {
    summary: header.findIndex(cell => cell.value === 'Resumen'),
    temp: header.findIndex(cell => cell.value.includes('Temperatura')),
    date: header.findIndex(cell => cell.value === 'Fecha'),
  }
  expect(Math.min(indices.summary, indices.temp, indices.date)).toBeGreaterThanOrEqual(0)
  for (const summary of Object.values(expected)) {
    expect(data.filter(row => row[indices.summary].value === summary)).toHaveLength(8)
  }
  expect(data.every(row => row[indices.temp].type === 'n' && Number.isFinite(Number(row[indices.temp].value)))).toBe(true)
  expect(data.every(row => row[indices.date].type === 'n' && !!row[indices.date].style)).toBe(true)
  const temperatures = data.map(row => Number(row[indices.temp].value))
  expect(Math.min(...temperatures)).toBe(-4)
  expect(Math.max(...temperatures)).toBe(38)

  await chapter(page, 'XLSX real descargado · 24 filas + cabecera · fechas y números nativos')
  await page.evaluate(({ rows, dateIndex }) => {
    const backdrop = document.createElement('div')
    backdrop.id = 'datagrid-demo-xlsx-preview'
    Object.assign(backdrop.style, {
      position: 'fixed', inset: '0', display: 'flex', alignItems: 'center', justifyContent: 'center',
      background: '#14283e9e', zIndex: '2147483645', font: '16px system-ui, sans-serif',
    })
    const panel = document.createElement('div')
    Object.assign(panel.style, {
      width: 'min(1120px, 94vw)', maxHeight: '85vh', overflow: 'auto', background: '#fff',
      color: '#15263a', padding: '25px', borderRadius: '12px', boxShadow: '0 12px 50px #0f172a88',
    })
    const title = document.createElement('h2')
    title.textContent = 'Vista previa del XLSX descargado · Hoja Data'
    Object.assign(title.style, { fontSize: '24px', fontWeight: '700', marginBottom: '8px', color: '#166534' })
    const subtitle = document.createElement('p')
    subtitle.textContent = 'Lectura del fichero real, sin modificarlo. 24 filas de datos · Fechas y números con tipos de Excel.'
    Object.assign(subtitle.style, { color: '#475569', marginBottom: '18px' })
    const table = document.createElement('table')
    Object.assign(table.style, { borderCollapse: 'collapse', width: '100%', fontSize: '18px' })
    rows.slice(0, 13).forEach((row, rowIndex) => {
      const tr = document.createElement('tr')
      row.forEach((cell, cellIndex) => {
        const td = document.createElement(rowIndex === 0 ? 'th' : 'td')
        const date = rowIndex > 0 && cellIndex === dateIndex && cell.type === 'n'
          ? new Date(Math.round((Number(cell.value) - 25569) * 86400000)).toISOString().slice(0, 10)
          : null
        td.textContent = date ?? cell.value
        Object.assign(td.style, {
          border: '1px solid #bdcfc4', padding: '8px 12px',
          textAlign: rowIndex > 0 && cell.type === 'n' && date === null ? 'right' : 'left',
          background: rowIndex === 0 ? '#166534' : rowIndex % 2 ? '#f0fdf4' : '#fff',
          color: rowIndex === 0 ? '#fff' : '#15263a',
          fontWeight: rowIndex === 0 ? '700' : '400',
        })
        tr.appendChild(td)
      })
      table.appendChild(tr)
    })
    const note = document.createElement('p')
    note.textContent = 'Se muestran las primeras 12 filas del archivo. Todas las 24 filas se han comprobado.'
    Object.assign(note.style, { marginTop: '14px', color: '#475569' })
    const close = document.createElement('button')
    close.type = 'button'
    close.textContent = 'Cerrar vista previa XLSX'
    Object.assign(close.style, {
      background: '#166534', color: '#fff', padding: '10px 16px', marginTop: '14px',
      borderRadius: '7px', cursor: 'pointer', fontWeight: '600',
    })
    close.addEventListener('click', () => backdrop.remove(), { once: true })
    panel.append(title, subtitle, table, note, close)
    backdrop.appendChild(panel)
    document.body.appendChild(backdrop)
  }, { rows: workbook.rows, dateIndex: indices.date })
  await expect(page.getByRole('heading', { name: 'Vista previa del XLSX descargado · Hoja Data' })).toBeVisible()
}

test('DataGrid real demonstration, paced', async ({ page, request }, info) => {
  test.setTimeout(540000)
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
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), prefix + ' ')
  await rows(page, 24)
  const pagination = page.getByRole('navigation', { name: 'Pagination' })
  await pagination.scrollIntoViewIfNeeded()
  await pause(page, 800)
  await page.getByLabel('Rows per page').selectOption('10')
  await expect(pagination.getByText('Page 1 of 3')).toBeVisible()
  await pause(page)
  await pagination.getByRole('button', { name: 'Next page' }).click()
  await expect(pagination.getByText('Page 2 of 3')).toBeVisible()
  await pause(page)
  await pagination.getByRole('button', { name: 'Previous page' }).click()
  await expect(pagination.getByText('Page 1 of 3')).toBeVisible()
  await pause(page)
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), sunny)
  await rows(page, 8)
  await expect(page.getByText(sunny, { exact: true }).first()).toBeVisible()
  await pause(page)
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), prefix + ' ')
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

  await chapter(page, '03 · Selección, acciones contextuales y todas las coincidencias')
  const rowCheckboxes = page.getByRole('checkbox', { name: /^Select row / })
  await rowCheckboxes.nth(0).check()
  await rowCheckboxes.nth(1).check()
  await expect(page.getByText('2 selected', { exact: true })).toBeVisible()
  await pause(page)
  await page.getByRole('button', { name: 'Clear selection' }).click()
  await page.getByRole('checkbox', { name: 'Select all rows on page' }).check()
  await expect(page.getByText('10 selected', { exact: true })).toBeVisible()
  await pause(page)
  await page.getByRole('button', { name: 'Select all 24 matching' }).click()
  await expect(page.getByText('All matching rows (live filter)')).toBeVisible()
  await pause(page, 2600)
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await expect(page.getByRole('menuitem', { name: 'Export selected matches (CSV)', exact: true })).toBeEnabled()
  await expect(page.getByRole('menuitem', { name: 'Export selected matches (Excel)', exact: true })).toBeEnabled()
  await pause(page, 2000)
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await page.getByRole('button', { name: 'Clear selection' }).click()
  await rowCheckboxes.nth(0).check()
  const contextualOpen = page.getByRole('button', { name: 'Open selected forecast' })
  await expect(contextualOpen).toBeVisible()
  await pause(page, 2000)
  await contextualOpen.click()
  await expect(page.getByRole('heading', { name: 'Edit Forecast' })).toBeVisible()
  await pause(page, 2300)
  await page.getByRole('button', { name: 'Cancel', exact: true }).click()
  if (await page.getByRole('button', { name: 'Clear selection' }).isVisible()) {
    await page.getByRole('button', { name: 'Clear selection' }).click()
  }

  await chapter(page, '04 · Teclado: flechas para navegar y espacio para seleccionar')
  const firstTemp = temperatureCells.nth(0)
  const secondTemp = temperatureCells.nth(1)
  await firstTemp.click()
  await expect(firstTemp).toBeFocused()
  await pause(page, 1000)
  await page.keyboard.press('ArrowDown')
  await expect(secondTemp).toBeFocused()
  await pause(page, 2000)
  await page.keyboard.press('Space')
  await expect(rowCheckboxes.nth(1)).toBeChecked()
  await pause(page, 1800)
  await chapter(page, '04 · Mayús + ↓ amplía el rango')
  await page.keyboard.press('Shift+ArrowDown')
  await expect(rowCheckboxes.nth(2)).toBeChecked()
  await pause(page, 1800)
  await chapter(page, '04 · Ctrl + espacio añade; Escape limpia la selección')
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Control+Space')
  await expect(rowCheckboxes.nth(3)).toBeChecked()
  await pause(page)
  await page.keyboard.press('Escape')
  await expect(page.getByRole('button', { name: 'Clear selection' })).toHaveCount(0)
  await pause(page)
  await chapter(page, '04 · Flecha abajo al final mueve el foco a la página siguiente')
  await temperatureCells.last().click()
  await page.keyboard.press('ArrowDown')
  await expect(pagination.getByText('Page 2 of 3')).toBeVisible()
  await expect(temperatureCells.first()).toBeFocused({ timeout: 15000 })
  await pause(page, 2200)
  await page.keyboard.press('ArrowUp')
  await expect(pagination.getByText('Page 1 of 3')).toBeVisible()
  await expect(temperatureCells.last()).toBeFocused({ timeout: 15000 })
  await pause(page, 800)
  await chapter(page, '04 · Intro abre la ficha del registro enfocado')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('heading', { name: 'Edit Forecast' })).toBeVisible()
  await pause(page, 1900)
  await page.getByRole('button', { name: 'Cancel', exact: true }).click()
  await pause(page, 800)

  await chapter(page, '05 · Filtro simple: temperatura superior a 20 °C')
  await page.getByRole('button', { name: 'Add filter', exact: true }).click()
  await page.getByLabel('Filter column').selectOption('TemperatureC')
  await page.getByLabel('Filter operator').selectOption('greaterThan')
  await page.getByLabel('Filter value').fill('20')
  await pause(page)
  await page.getByRole('button', { name: 'Apply', exact: true }).click()
  await rows(page, 8)
  await pause(page)
  await chapter(page, '05 · Etiqueta activa: editar el valor y quitar el filtro')
  await page.getByRole('button', { name: 'Edit filter Temperatura (°C)' }).click()
  await expect(page.getByLabel('Filter value')).toHaveValue('20')
  await page.getByLabel('Filter value').fill('30')
  await pause(page)
  await page.getByRole('button', { name: 'Apply', exact: true }).click()
  await rows(page, 4)
  await pause(page, 2100)
  await page.getByRole('button', { name: 'Remove filter Temperatura (°C)' }).click()
  await rows(page, 24)
  await pause(page)

  await chapter(page, '06 · Filtros anidados OR / AND')
  await page.getByRole('button', { name: 'Add filter group' }).click()
  await pause(page, 800)
  const group = page.getByRole('group', { name: 'Filter group', exact: true })
  await group.getByLabel('Group operator').selectOption('or')
  await group.getByRole('button', { name: 'Add rule' }).click()
  await group.getByLabel('Filter column').selectOption('TemperatureC')
  await group.getByLabel('Filter operator').selectOption('greaterThan')
  await group.getByLabel('Filter value').fill('30')
  await pause(page)
  await group.getByRole('button', { name: 'Add subgroup' }).click()
  const subgroup = page.getByRole('group', { name: 'Subgroup 1', exact: true })
  await subgroup.getByRole('button', { name: 'Add rule' }).click()
  await subgroup.getByLabel('Filter column').selectOption('TemperatureC')
  await subgroup.getByLabel('Filter operator').selectOption('lessThan')
  await subgroup.getByLabel('Filter value').fill('0')
  await pause(page, 2200)
  await page.getByRole('button', { name: 'Apply filter group' }).click()
  await rows(page, 6)
  await pause(page, 2000)
  await chapter(page, '06 · Editar una regla anidada sin rehacer el grupo')
  await page.getByRole('button', { name: /^Edit group rule 1\.1:/ }).click()
  await pause(page, 1200)
  await page.getByLabel('Filter value').fill('4')
  await pause(page)
  await page.getByRole('button', { name: 'Apply rule', exact: true }).click()
  // 4 warm samples >30, 4 cool samples <4, and the 3°C rainy sample.
  await rows(page, 9)
  await pause(page, 2000)
  await page.getByRole('button', { name: 'Edit filter group' }).click()
  await pause(page, 800)
  await page.getByLabel('Group operator').first().selectOption('and')
  await page.getByRole('button', { name: 'Apply filter group' }).click()
  await expect(page.getByText('No forecasts found')).toBeVisible({ timeout: 15000 })
  await rows(page, 0)
  await pause(page)
  await page.getByRole('button', { name: 'Clear filters' }).click()
  await rows(page, 24)

  await chapter(page, '07 · Agrupación, agregados y detalle bajo demanda')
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
  await pause(page)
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
  expect(new Set(await groupRows.evaluateAll(rows => rows.map(row => row.getAttribute('data-grid-row-id')))).size).toBe(15)
  await pause(page, 2000)
  await page.getByRole('button', { name: `Collapse group ${sunny}` }).click()
  await expect(groupRows).toHaveCount(11)
  await pause(page)
  await page.getByRole('button', { name: `Expand group ${sunny}` }).click()
  await expect(groupRows).toHaveCount(15)
  await pause(page)
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await expect(page.getByRole('menuitem', { name: 'Export current page (ungroup first)', exact: true })).toBeDisabled()
  await expect(page.getByRole('menuitem', { name: 'Export all filtered rows (ungrouped)', exact: true })).toBeEnabled()
  await expect(page.getByRole('menuitem', { name: 'Export current page (Excel, ungroup first)' })).toBeDisabled()
  await expect(page.getByRole('menuitem', { name: 'Export all filtered rows (Excel, ungrouped)' })).toBeEnabled()
  await pause(page, 2600)
  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await page.getByLabel('Group by', { exact: true }).selectOption('')
  await rows(page, 24)

  await chapter(page, '08 · Personalización: columnas, fijación, ancho y densidad')
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  await page.getByLabel('Toggle Resumen').uncheck()
  await expect(page.getByRole('columnheader', { name: 'Resumen' })).toHaveCount(0)
  await pause(page)
  await page.getByLabel('Toggle Creado', { exact: true }).check()
  await expect(page.getByRole('columnheader', { name: 'Creado', exact: true })).toBeVisible()
  await pause(page)
  await page.getByRole('button', { name: 'Move Fecha left' }).click()
  await pause(page)
  await page.getByLabel('Pin Fecha').selectOption('left')
  await pause(page, 2100)
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  const resize = page.getByRole('separator', { name: 'Resize Fecha' })
  const oldWidth = Number(await resize.getAttribute('aria-valuenow'))
  await resize.focus()
  await page.keyboard.press('ArrowRight')
  await expect(resize).toHaveAttribute('aria-valuenow', String(oldWidth + 10))
  await pause(page)
  await page.getByLabel('Density').selectOption('compact')
  await expect(page.locator('tbody tr[data-density="compact"]').first()).toBeVisible()
  await pause(page, 2300)
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  await page.getByLabel('Toggle Resumen').check()
  await page.getByLabel('Toggle Creado', { exact: true }).uncheck()
  await page.getByRole('button', { name: 'Columns', exact: true }).click()
  await expect(page.getByRole('columnheader', { name: 'Resumen' })).toBeVisible()

  await chapter(page, '09 · Guardar y recuperar una vista personalizada')
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), sunny)
  await rows(page, 8)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await typeText(page.getByLabel('New view name'), viewName)
  await pause(page)
  await page.getByRole('button', { name: 'Save view' }).click()
  await expect(page.getByRole('button', { name: `Apply view ${viewName}` })).toBeVisible({ timeout: 15000 })
  await pause(page)
  await page.getByRole('button', { name: `Set ${viewName} as default` }).click()
  await expect(page.getByRole('listitem').filter({ hasText: viewName }).getByText('Default', { exact: true })).toBeVisible({ timeout: 15000 })
  await pause(page, 2100)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await page.getByLabel('Density').selectOption('comfortable')
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), prefix + ' ')
  await rows(page, 24)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await page.getByRole('button', { name: `Apply view ${viewName}` }).click()
  await expect(page.getByLabel('Density')).toHaveValue('compact')
  await expect(page.getByRole('searchbox', { name: 'Search', exact: true })).toHaveValue(sunny)
  await rows(page, 8)
  await pause(page, 2000)
  await page.getByRole('button', { name: 'Views', exact: true }).click()
  await pause(page, 1600)

  await chapter(page, '10 · Preferencias persistidas al volver a iniciar sesión')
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
  await chapter(page, '10 · Preferencias persistidas al volver a iniciar sesión')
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
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), prefix + ' ')
  await rows(page, 24)

  await chapter(page, '11 · Selección explícita de dos registros en páginas diferentes')
  // Only the two chosen identities should be present in both formats.
  const firstSelection = rowCheckboxes.first()
  await expect(firstSelection).toBeEnabled()
  const firstId = Number((await firstSelection.getAttribute('aria-label'))?.replace('Select row ', ''))
  expect(Number.isSafeInteger(firstId)).toBe(true)
  await firstSelection.check()
  await expect(page.getByText('1 selected', { exact: true })).toBeVisible()
  await pause(page)
  await pagination.getByRole('button', { name: 'Next page' }).click()
  await expect(pagination.getByText('Page 2 of 3')).toBeVisible()
  const secondSelection = rowCheckboxes.first()
  await expect(secondSelection).toBeEnabled()
  const secondId = Number((await secondSelection.getAttribute('aria-label'))?.replace('Select row ', ''))
  expect(Number.isSafeInteger(secondId)).toBe(true)
  expect(secondId).not.toBe(firstId)
  await secondSelection.check()
  await expect(page.getByText('2 selected', { exact: true })).toBeVisible()
  const selectedIds = [firstId, secondId].sort((a, b) => a - b)
  await pause(page, 1800)
  await chapter(page, '11 · Exportar solo las dos filas seleccionadas: CSV y Excel')
  const selectedCsv = await exportFile(page, info, 'Export selected rows (CSV)', 'csv', 'datagrid-selected.csv')
  expect(selectedCsv.payload.filters.find((filter: { id: string }) => filter.id === 'Id')?.value.sort((a: number, b: number) => a - b)).toEqual(selectedIds)
  expect(csvIds(await readFile(selectedCsv.path, 'utf8'))).toEqual(selectedIds)
  const selectedExcel = await exportFile(page, info, 'Export selected rows (Excel)', 'xlsx', 'datagrid-selected.xlsx')
  expect(selectedExcel.payload.filters.find((filter: { id: string }) => filter.id === 'Id')?.value.sort((a: number, b: number) => a - b)).toEqual(selectedIds)
  expect(await selectedWorkbookIds(page, selectedExcel.path)).toEqual(selectedIds)
  await chapter(page, 'CSV y XLSX comprobados: los dos IDs, ninguna otra fila')
  await pause(page, 2600)
  await page.getByRole('button', { name: 'Clear selection' }).click()
  await pagination.getByRole('button', { name: 'Previous page' }).click()
  await expect(pagination.getByText('Page 1 of 3')).toBeVisible()

  await chapter(page, '12 · Exportación de las 24 coincidencias en CSV (Hangfire)')
  const csvExport = await exportFile(page, info, 'Export all filtered', 'csv', 'datagrid-demo.csv')
  const csv = await readFile(csvExport.path, 'utf8')
  expect(csv).toContain(sunny)
  expect(csv).toContain(rain)
  expect(csv).toContain(cloudy)
  expect(csv.trim().split(/\r?\n/)).toHaveLength(25)
  await chapter(page, 'CSV descargado y comprobado · 24 filas de datos + cabecera')
  await pause(page, 2600)

  await chapter(page, '12 · Exportación Excel (.xlsx) con SpreadCheetah')
  const excelExport = await exportFile(page, info, 'Export all filtered (Excel)', 'xlsx', 'datagrid-demo.xlsx')
  await previewWorkbook(page, excelExport.path, { sunny, rain, cloudy })
  await pause(page, 5500)
  await page.getByRole('button', { name: 'Cerrar vista previa XLSX' }).click()

  await chapter(page, '13 · Crear, editar y eliminar desde el DataGrid')
  const record = `${prefix} Registro de prueba`
  // A real UI create, edit and delete. The temporary row is removed afterwards.
  await page.getByRole('button', { name: 'Create', exact: true }).click()
  await page.getByLabel('Date', { exact: true }).fill(dateAt(1))
  await page.getByLabel('Temperature (°C)').fill('18')
  await page.getByLabel('Summary').fill(record)
  await pause(page)
  await page.getByRole('button', { name: 'Create Forecast' }).click()
  await expect(page.getByText('Forecast created successfully').last()).toBeVisible({ timeout: 15000 })
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), record)
  const row = page.getByRole('row').filter({ hasText: record })
  await expect(row).toHaveCount(1)
  await pause(page, 1400)
  await row.getByRole('button', { name: 'Edit', exact: true }).click()
  await page.getByLabel('Temperature (°C)').fill('22')
  await pause(page)
  await page.getByRole('button', { name: 'Update Forecast' }).click()
  await expect(page.getByText('Forecast updated successfully').last()).toBeVisible({ timeout: 15000 })
  await expect(row).toContainText('22°C')
  await pause(page, 1800)
  await row.getByRole('button', { name: 'Delete', exact: true }).click()
  await pause(page)
  await page.getByRole('alertdialog').getByRole('button', { name: 'Delete', exact: true }).click()
  await expect(page.getByText('Forecast deleted').last()).toBeVisible({ timeout: 15000 })
  await expect(row).toHaveCount(0, { timeout: 15000 })
  await typeText(page.getByRole('searchbox', { name: 'Search', exact: true }), prefix + ' ')
  await rows(page, 24)
  await page.getByLabel('Rows per page').selectOption('20')
  await expect(pagination.getByText('Page 1 of 2')).toBeVisible()
  await page.getByRole('heading', { name: 'Weather Forecasts' }).scrollIntoViewIfNeeded()
  await chapter(page, 'FIN · 13 escenarios comprobados sobre API, SQL Server y Redis reales')
  await pause(page, 3500)
})

