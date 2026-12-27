import { test, scene, hold } from './demo-support'
import { expect, type Page } from '@playwright/test'
import { goModule } from '../e2e/fixtures/organizationFixture'
import { randomUUID } from 'node:crypto'
import { readFile } from 'node:fs/promises'
import { inflateRawSync } from 'node:zlib'

// Read the small workbook from a real download; the central directory supplies compressed lengths
// even when the streaming ZIP writer emits data descriptors.
function worksheet(zip: Buffer): string {
  const end = zip.lastIndexOf(Buffer.from([0x50, 0x4b, 0x05, 0x06]))
  expect(end).toBeGreaterThanOrEqual(0)
  let entry = zip.readUInt32LE(end + 16)
  const entries = zip.readUInt16LE(end + 10)
  for (let index = 0; index < entries; index++) {
    expect(zip.readUInt32LE(entry)).toBe(0x02014b50)
    const nameLength = zip.readUInt16LE(entry + 28)
    const name = zip.toString('utf8', entry + 46, entry + 46 + nameLength)
    if (name === 'xl/worksheets/sheet1.xml') {
      const offset = zip.readUInt32LE(entry + 42)
      const length = zip.readUInt32LE(entry + 20)
      const start = offset + 30 + zip.readUInt16LE(offset + 26) + zip.readUInt16LE(offset + 28)
      return (zip.readUInt16LE(entry + 10) === 0
        ? zip.subarray(start, start + length)
        : inflateRawSync(zip.subarray(start, start + length))).toString('utf8')
    }
    entry += 46 + nameLength + zip.readUInt16LE(entry + 30) + zip.readUInt16LE(entry + 32)
  }
  throw new Error('Workbook is missing the worksheet')
}

async function registerForExport(page: Page, token: string) {
  await page.goto('/login')
  await page.getByRole('button', { name: 'Registrarse' }).click()
  await page.getByLabel('Nombre').fill('Excel')
  await page.getByLabel('Apellidos').fill('Export Test')
  await page.getByLabel('Correo electrónico').fill(`xlsx-${token}@example.invalid`)
  await page.getByLabel('Contraseña').fill(`Test-${token}-A1!`)
  await page.getByRole('button', { name: 'Crear cuenta' }).click()
  await page.waitForURL('/', { timeout: 15000 })
  await goModule(page, '/laboratory/weather')
}

test('exports filtered WeatherForecasts via the real Excel and CSV background jobs', async ({ page }) => {
  test.setTimeout(300_000)
  const token = randomUUID()
  await registerForExport(page, token)

  const summary = `=42 XLSX ${token}`
  await scene(page, "Exportación · registro con texto parecido a fórmula, tratado literalmente")
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  // A forecast must be today or later; tomorrow avoids a UTC midnight race in CI.
  const date = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString().slice(0, 10)
  await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).fill(date)
  await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('27')
  await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill(summary)
  const created = page.waitForResponse(response => response.request().method() === 'POST' && /\/api\/weatherforecast\/?$/.test(response.url()))
  await page.getByRole('button', { name: 'Crear pronóstico' }).click()
  expect((await created).ok()).toBe(true)
  await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({ timeout: 15000 })
  const filteredResponse = page.waitForResponse(response => {
    if (!/\/api\/datatable\/WeatherForecasts\/data$/.test(response.url()) || !response.ok()) return false
    return response.request().postDataJSON().search === summary
  })
  await page.getByLabel('Buscar', { exact: true }).fill(summary)
  await filteredResponse
  await expect(page.getByRole('row').filter({ hasText: summary })).toHaveCount(1)
  await expect(page.getByRole('row').filter({ hasText: summary })).toBeVisible()

  await scene(page, "Exportación · Excel filtrado generado en segundo plano")
  await page.getByRole('button', { name: 'Exportar', exact: true }).click()
  await page.getByRole('menuitem', { name: 'Exportar todo lo filtrado (Excel)', exact: true }).click()
  const xlsxButton = page.getByRole('button', { name: 'Descargar Excel', exact: true })
  await expect(xlsxButton).toBeVisible({ timeout: 30000 })
  const [xlsxDownload, xlsxResponse] = await Promise.all([
    page.waitForEvent('download'),
    page.waitForResponse(response => /\/api\/datatable\/exports\/.*\/download$/.test(response.url())),
    xlsxButton.click(),
  ])
  expect(xlsxResponse.ok()).toBe(true)
  expect(xlsxResponse.headers()['content-type']).toContain('application/vnd.openxmlformats-officedocument.spreadsheetml.sheet')
  expect(xlsxDownload.suggestedFilename()).toMatch(/\.xlsx$/)
  const sheet = worksheet(await readFile(await xlsxDownload.path()))
  expect(sheet.match(/<row(?:\s|>)/g)).toHaveLength(2)
  expect(sheet).toContain(summary)
  expect(sheet).not.toMatch(/<f(?:\s|>)/)
  expect(sheet).toContain('<v>27</v>')
  await xlsxDownload.saveAs(test.info().outputPath('weather-filtrado.xlsx'))
  await hold(page)

  await scene(page, "Exportación · CSV filtrado y texto seguro")
  await page.getByRole('button', { name: 'Exportar', exact: true }).click()
  await page.getByRole('menuitem', { name: 'Exportar todo lo filtrado', exact: true }).click()
  const csvButton = page.getByRole('button', { name: 'Descargar CSV', exact: true })
  await expect(csvButton).toBeVisible({ timeout: 30000 })
  const [csvDownload, csvResponse] = await Promise.all([
    page.waitForEvent('download'),
    page.waitForResponse(response => /\/api\/datatable\/exports\/.*\/download$/.test(response.url())),
    csvButton.click(),
  ])
  expect(csvResponse.ok()).toBe(true)
  expect(csvResponse.headers()['content-type']).toContain('text/csv')
  expect(csvDownload.suggestedFilename()).toMatch(/\.csv$/)
  const csv = await readFile(await csvDownload.path(), 'utf8')
  expect(csv.trimEnd().split(/\r?\n/)).toHaveLength(2)
  expect(csv).toContain(`'${summary}`)
  await csvDownload.saveAs(test.info().outputPath('weather-filtrado.csv'))
  await hold(page)
})

test('exports only explicitly selected identities across two real server pages in both formats', async ({ page }) => {
  test.setTimeout(300_000)
  const token = randomUUID()
  await registerForExport(page, token)
  const firstRequest = page.waitForRequest(request => request.method() === 'POST' && request.url().endsWith('/api/weatherforecast'))
  const firstResponse = page.waitForResponse(response => response.request().method() === 'POST' && response.url().endsWith('/api/weatherforecast'))
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  const date = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString().slice(0, 10)
  await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).fill(date)
  await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('10')
  await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill(`Selection ${token} 0`)
  await page.getByRole('button', { name: 'Crear pronóstico' }).click()
  await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({ timeout: 15000 })
  const originalRequest = await firstRequest
  const headers = { authorization: (await originalRequest.allHeaders()).authorization }
  expect(headers.authorization).toBeTruthy()
  const originalResponse = await firstResponse
  expect(originalResponse.ok()).toBe(true)
  const created: { id: number; temperatureC: number; summary: string }[] = [await originalResponse.json()]
  for (let index = 1; index < 11; index++) {
    const response = await page.request.post(originalRequest.url(), {
      headers,
      data: { date, temperatureC: 10 + index, summary: `Selection ${token} ${index}` },
    })
    expect(response.ok()).toBe(true)
    created.push(await response.json())
  }

  await scene(page, "Exportación · once registros, filtro de ID y selección entre páginas")
  await page.getByLabel('Filas por página').selectOption('10')
  await page.getByLabel('Buscar', { exact: true }).fill(token)
  await expect(page.getByText('11 filas', { exact: true })).toBeVisible()
  // Keep the user's existing ID filter, which intersects the additional selected-ID filter.
  await page.getByRole('button', { name: 'Añadir filtro', exact: true }).click()
  await page.getByLabel('Columna del filtro').selectOption('Id')
  await page.getByLabel('Operador del filtro').selectOption('in')
  await page.getByLabel('Valor del filtro').fill(created.map(row => row.id).join(','))
  const filterApplied = page.waitForResponse(response => {
    if (!/\/api\/datatable\/WeatherForecasts\/data$/.test(response.url()) || !response.ok()) return false
    return response.request().postDataJSON().filters.some((filter: { id: string }) => filter.id === 'Id')
  })
  await page.getByRole('button', { name: 'Aplicar', exact: true }).click()
  await filterApplied

  const first = created[0]
  const last = created[10]
  const firstSelector = page.getByLabel(`Seleccionar fila ${first.id}`, { exact: true })
  await expect(firstSelector).toBeEnabled()
  await firstSelector.check()
  await page.getByRole('button', { name: 'Página siguiente', exact: true }).click()
  await expect(page.getByText('Página 2 de 2', { exact: true })).toBeVisible()
  const lastSelector = page.getByLabel(`Seleccionar fila ${last.id}`, { exact: true })
  await expect(lastSelector).toBeEnabled()
  await lastSelector.check()
  await expect(page.getByText('2 seleccionadas', { exact: true })).toBeVisible()

  await scene(page, "Exportación · solo dos identidades seleccionadas en CSV y Excel")
  for (const [format, label] of [['csv', 'CSV'], ['xlsx', 'Excel']] as const) {
    await page.getByRole('button', { name: 'Exportar', exact: true }).click()
    const submitted = page.waitForRequest(request => request.method() === 'POST' && request.url().endsWith('/api/datatable/WeatherForecasts/export'))
    await page.getByRole('menuitem', { name: `Exportar filas seleccionadas (${label})`, exact: true }).click()
    const payload = (await submitted).postDataJSON()
    expect(payload).toMatchObject({ format, allFiltered: true, page: 1, search: token })
    expect(payload.filters).toEqual([
      { id: 'Id', operator: 'in', value: created.map(row => row.id) },
      { id: 'Id', operator: 'in', value: [first.id, last.id] },
    ])
    const downloadButton = page.getByRole('button', { name: `Descargar ${label}`, exact: true })
    await expect(downloadButton).toBeVisible({ timeout: 30000 })
    const [download] = await Promise.all([page.waitForEvent('download'), downloadButton.click()])
    expect(download.suggestedFilename()).toMatch(new RegExp(`\\.${format}$`))
    const contents = await readFile(await download.path())
    if (format === 'csv') {
      const rows = contents.toString('utf8').trimEnd().split(/\r?\n/).slice(1).map(row => row.split(','))
      expect(rows.map(row => [Number(row[0]), Number(row[2]), row[3]])).toEqual(
        [first, last].map(row => [row.id, row.temperatureC, row.summary]),
      )
    } else {
      const rows = [...worksheet(contents).matchAll(/<row(?:\s[^>]*)?>(.*?)<\/row>/gs)].slice(1).map(row => row[1])
      expect(rows).toHaveLength(2)
      for (const [index, forecast] of [first, last].entries()) {
        const cell = (column: string) => rows[index].match(new RegExp(
          `<c\\b[^>]*\\br="${column}${index + 2}"[^>]*>[\\s\\S]*?<\\/c>`,
        ))?.[0]
        const excelDate = (Date.parse(`${date}T00:00:00Z`) - Date.UTC(1899, 11, 30)) / 86_400_000
        expect(cell('A')).toContain(`<v>${forecast.id}</v>`)
        expect(cell('B')).toContain(`<v>${excelDate}</v>`)
        expect(cell('B')).toMatch(/\bs="\d+"/)
        expect(cell('C')).toContain(`<v>${forecast.temperatureC}</v>`)
        expect(cell('D')).toContain('t="inlineStr"')
        expect(cell('D')).toContain(forecast.summary)
      }
    }
    await download.saveAs(test.info().outputPath(`seleccion-real.${format}`))
    await hold(page)
  }

  await scene(page, "Exportación · cambio de criterio invalida la selección")
  await page.getByLabel('Buscar', { exact: true }).fill('criteria changed')
  await expect(page.getByText('2 seleccionadas', { exact: true })).toHaveCount(0)
  await page.getByRole('button', { name: 'Exportar', exact: true }).click()
  await expect(page.getByRole('menuitem', { name: 'Exportar filas seleccionadas (CSV)' })).toHaveCount(0)
  await hold(page)
})
