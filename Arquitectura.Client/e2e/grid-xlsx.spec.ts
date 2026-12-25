import { test, expect } from '@playwright/test'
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

test('exports filtered WeatherForecasts via the real Excel and CSV background jobs', async ({ page }) => {
  test.setTimeout(90_000)
  const token = randomUUID()
  await page.goto('/login')
  await page.getByRole('button', { name: 'Register' }).click()
  await page.getByLabel('First Name').fill('Excel')
  await page.getByLabel('Last Name').fill('Export Test')
  await page.getByLabel('Email').fill(`xlsx-${token}@example.com`)
  await page.getByLabel('Password').fill(`Test-${token}-A1!`)
  await page.getByRole('button', { name: 'Create Account' }).click()
  await page.waitForURL('/', { timeout: 15000 })

  const summary = `=42 XLSX ${token}`
  await page.getByRole('button', { name: 'Create', exact: true }).click()
  // A forecast must be today or later; tomorrow avoids a UTC midnight race in CI.
  const date = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString().slice(0, 10)
  await page.getByLabel('Date', { exact: true }).fill(date)
  await page.getByLabel('Temperature (°C)').fill('27')
  await page.getByLabel('Summary').fill(summary)
  const created = page.waitForResponse(response => response.request().method() === 'POST' && /\/api\/weatherforecast\/?$/.test(response.url()))
  await page.getByRole('button', { name: 'Create Forecast' }).click()
  expect((await created).ok()).toBe(true)
  await expect(page.getByText('Forecast created successfully').last()).toBeVisible({ timeout: 15000 })
  const filteredResponse = page.waitForResponse(response => {
    if (!/\/api\/datatable\/WeatherForecasts\/data$/.test(response.url()) || !response.ok()) return false
    return response.request().postDataJSON().search === summary
  })
  await page.getByLabel('Search', { exact: true }).fill(summary)
  await filteredResponse
  await expect(page.getByRole('row').filter({ hasText: summary })).toHaveCount(1)
  await expect(page.getByRole('row').filter({ hasText: summary })).toBeVisible()

  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await page.getByRole('menuitem', { name: 'Export all filtered (Excel)', exact: true }).click()
  const xlsxButton = page.getByRole('button', { name: 'Download Excel', exact: true })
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

  await page.getByRole('button', { name: 'Export', exact: true }).click()
  await page.getByRole('menuitem', { name: 'Export all filtered', exact: true }).click()
  const csvButton = page.getByRole('button', { name: 'Download CSV', exact: true })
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
})
