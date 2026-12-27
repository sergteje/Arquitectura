import { test, expect, type Locator, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { fixtureEnabled, register, login, sql, goModule } from './fixtures/organizationFixture'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })
test.skip(!fixtureEnabled, 'Requires disposable SQL and browser Integration')

async function assertPopup(page: Page, trigger: Locator, panel: Locator) {
  await trigger.focus()
  await trigger.press('Enter')
  await expect(trigger).toHaveAttribute('aria-expanded', 'true')
  await expect(panel).toBeVisible()
  await expect.poll(() => panel.evaluate(element => {
    const rect = element.getBoundingClientRect()
    return {
      inViewport: rect.left >= 0 && rect.top >= 0
        && rect.right <= window.innerWidth + 1 && rect.bottom <= window.innerHeight + 1,
      ownsFocus: element.contains(document.activeElement),
    }
  })).toEqual({ inViewport: true, ownsFocus: true })
  await page.keyboard.press('Escape')
  await expect(panel).toHaveCount(0)
  await expect(trigger).toBeFocused()
  if (page.viewportSize()?.width === 390) {
    await trigger.press('Enter')
    await expect(panel).toBeVisible()
    await panel.locator('button:not(:disabled), input:not(:disabled), select:not(:disabled)').last().focus()
    await page.keyboard.press('Tab')
    await expect(panel).toHaveCount(0)
    await expect(trigger).not.toBeFocused()
  }
}

test('real grid menus fit desktop/tablet/mobile, retain names and restore focus; page metrics are scoped', async ({ page }) => {
  test.setTimeout(60_000)
  const account = await register()
  const prefix = 'ResponsiveGrid ' + randomUUID()
  const values = Array.from({ length: 24 }, (_, i) =>
    "('2027-01-15'," + (i + 1) + ",N'" + prefix + ' ' + (i + 1) + "')")
  sql('INSERT dbo.WeatherForecasts([Date],TemperatureC,Summary) VALUES ' + values.join(','))
  try {
    await login(page, account)
    await goModule(page, '/laboratory/weather')
    const grid = page.locator('[data-data-grid="WeatherForecasts"]')
    await grid.getByLabel('Buscar', { exact: true }).fill(prefix)
    await expect(grid.getByText('24 filas', { exact: true })).toBeVisible()
    await expect(page.getByText('Media (página)', { exact: true })).toBeVisible()
    for (const viewport of [{ width: 1440, height: 900 }, { width: 768, height: 1024 }, { width: 390, height: 844 }]) {
      await page.setViewportSize(viewport)
      await assertPopup(page, grid.getByRole('button', { name: 'Columnas', exact: true }), grid.getByRole('menu', { name: 'Columnas' }))
      await assertPopup(page, grid.getByRole('button', { name: 'Vistas', exact: true }), grid.getByRole('dialog', { name: 'Vistas' }))
      await assertPopup(page, grid.getByRole('button', { name: 'Exportar', exact: true }), grid.getByRole('menu', { name: 'Opciones de exportación' }))
    }

    // BEFORE measured the open columns menu outside both axes after
    // responsive reflow. Preserve its open state and clamp it to the viewport.
    await page.setViewportSize({ width: 1440, height: 900 })
    const columns = grid.getByRole('button', { name: 'Columnas', exact: true })
    await columns.focus()
    await columns.press('Enter')
    const openMenu = grid.getByRole('menu', { name: 'Columnas' })
    await expect(openMenu).toBeVisible()
    await page.setViewportSize({ width: 390, height: 844 })
    await expect.poll(() => openMenu.evaluate(element => {
      const rect = element.getBoundingClientRect()
      return rect.left >= 0 && rect.top >= 0 && rect.right <= innerWidth + 1 && rect.bottom <= innerHeight + 1
    })).toBe(true)
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(1)
    await page.keyboard.press('Escape')
    await expect(openMenu).toHaveCount(0)

    // At 390 px, filter chips stay editable with an unambiguous target.
    const filters = grid.getByRole('region', { name: 'Filtros' })
    await filters.getByRole('button', { name: 'Añadir filtro' }).click()
    await filters.getByLabel('Columna del filtro').selectOption('TemperatureC')
    await filters.getByLabel('Operador del filtro').selectOption('equals')
    await filters.getByLabel('Valor del filtro').fill('10')
    await filters.getByRole('button', { name: 'Aplicar', exact: true }).click()
    const edit = filters.getByRole('button', { name: 'Editar filtro Temperatura (°C)' })
    const remove = filters.getByRole('button', { name: 'Quitar filtro Temperatura (°C)' })
    for (const target of [edit, remove]) {
      const rect = await target.boundingBox()
      expect(rect?.height).toBeGreaterThanOrEqual(24)
      expect(rect?.width).toBeGreaterThanOrEqual(24)
    }
    await edit.click()
    await expect(filters.getByLabel('Valor del filtro')).toHaveValue('10')
    await filters.getByRole('button', { name: 'Cancelar', exact: true }).click()
    await remove.click()
    await expect(remove).toHaveCount(0)

    await page.emulateMedia({ colorScheme: 'dark' })
    // Explicit theme choice may differ from OS; assert actual semantic colors in
    // the UI00 theme regression, not arbitrary utility class names.
    await page.getByRole('combobox', { name: 'Idioma' }).selectOption('en-US')
    await expect(page.getByText('Average (page)', { exact: true })).toBeVisible()
    await assertPopup(page, grid.getByRole('button', { name: 'Columns', exact: true }), grid.getByRole('menu', { name: 'Columns' }))
    await assertPopup(page, grid.getByRole('button', { name: 'Views', exact: true }), grid.getByRole('dialog', { name: 'Views' }))
    await assertPopup(page, grid.getByRole('button', { name: 'Export', exact: true }), grid.getByRole('menu', { name: 'Export options' }))
    await expect(grid.getByLabel('Search', { exact: true })).toHaveValue(prefix)
  } finally {
    sql("DELETE dbo.WeatherForecasts WHERE Summary LIKE N'" + prefix + " %'")
  }
})

/** Geometry in actual browser pixels, not requested sizes or static CSS class checks.
 * Start past the selection column so a constrained mobile viewport may keep
 * selection/actions scrollable while the two user-pinned regions stay fixed.
 */
async function assertPinGeometry(table: Locator, start: string[], end: string[]) {
  const measured = await table.evaluate(async (element, names) => {
    const scroll = element.parentElement!
    const max = scroll.scrollWidth - scroll.clientWidth
    const capture = () => {
      const row = element.querySelector('tbody tr[data-grid-row-id]')!
      const headers = Array.from(element.querySelectorAll('thead th'))
      const get = (name: string) => {
        const labels: Record<string, string> = { Date: 'Fecha', CreatedAt: 'Creado', TemperatureC: 'Temperatura (°C)', UpdatedAt: 'Actualizado', Summary: 'Resumen' }
        const header = headers.find(item => item.getAttribute('aria-label') === labels[name])!
        const cell = row.querySelector('td[data-column-key="' + name + '"]')!
        const coords = (node: Element) => {
          const rect = node.getBoundingClientRect()
          const ctx = document.createElement('canvas').getContext('2d')!
          const style = getComputedStyle(node)
          ctx.fillStyle = style.backgroundColor
          ctx.fillRect(0, 0, 1, 1)
          return { left: rect.left, right: rect.right, width: rect.width, position: style.position,
            opaque: ctx.getImageData(0, 0, 1, 1).data[3] === 255 }
        }
        return { name, header: coords(header), cell: coords(cell) }
      }
      return { x: scroll.scrollLeft, start: names.start.map(get), end: names.end.map(get), centre: get('Summary') }
    }
    const settle = () => new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve())))
    scroll.scrollLeft = Math.min(90, max / 3)
    await settle()
    const before = capture()
    scroll.scrollLeft = Math.min(240, max * 2 / 3)
    await settle()
    const after = capture()
    return { before, after, max }
  }, { start, end })
  const delta = measured.after.x - measured.before.x
  expect(delta).toBeGreaterThan(20)
  for (const side of ['start', 'end'] as const) {
    for (let i = 0; i < measured.before[side].length; i++) {
      const first = measured.before[side][i]
      const last = measured.after[side][i]
      for (const part of ['header', 'cell'] as const) {
        expect(first[part].position).toBe('sticky')
        expect(last[part].position).toBe('sticky')
        expect(last[part].opaque).toBe(true)
        expect(Math.abs(last[part].left - first[part].left)).toBeLessThanOrEqual(2)
        expect(Math.abs(last.header.left - last.cell.left)).toBeLessThanOrEqual(2)
        if (i > 0) expect(Math.abs(last[part].left - measured.after[side][i - 1][part].right)).toBeLessThanOrEqual(2)
      }
    }
  }
  expect(Math.abs(measured.after.centre.cell.left - measured.before.centre.cell.left + delta)).toBeLessThanOrEqual(2)
}

async function assertCentreFocus(cell: Locator) {
  await expect(cell).toBeFocused()
  await expect.poll(() => cell.evaluate(element => {
    const scroll = element.closest('table')!.parentElement!
    const start = Number.parseFloat(scroll.style.scrollPaddingInlineStart) || 0
    const end = Number.parseFloat(scroll.style.scrollPaddingInlineEnd) || 0
    const left = scroll.getBoundingClientRect().left + scroll.clientLeft + start
    const right = left + scroll.clientWidth - start - end
    const rect = element.getBoundingClientRect()
    const visibleLeft = Math.max(left, rect.left)
    const visibleRight = Math.min(right, rect.right)
    const hit = document.elementFromPoint((visibleLeft + visibleRight) / 2, (rect.top + rect.bottom) / 2)
    const outline = getComputedStyle(element)
    return {
      visible: visibleRight - visibleLeft >= Math.min(rect.width, right - left, 24) - 1,
      notOccluded: Boolean(hit && element.contains(hit)),
      focusRing: outline.outlineStyle !== 'none' && Number.parseFloat(outline.outlineWidth) >= 2,
    }
  })).toEqual({ visible: true, notOccluded: true, focusRing: true })
}

test('real pinned columns stay put at both edges through scroll, resize, hide and keyboard selection', async ({ page }) => {
  test.setTimeout(60_000)
  const account = await register()
  const prefix = 'PinGrid ' + randomUUID()
  const values = Array.from({ length: 24 }, (_, i) =>
    "('2027-01-15'," + (i + 1) + ",N'" + prefix + ' ' + (i + 1) + (i === 0 ? ' ' + 'Observacion'.repeat(10) : '') + "')")
  sql('INSERT dbo.WeatherForecasts([Date],TemperatureC,Summary) VALUES ' + values.join(','))
  try {
    await page.setViewportSize({ width: 1440, height: 900 })
    await login(page, account)
    await goModule(page, '/laboratory/weather')
    const grid = page.locator('[data-data-grid="WeatherForecasts"]')
    await grid.getByLabel('Buscar', { exact: true }).fill(prefix)
    await expect(grid.getByText('24 filas', { exact: true })).toBeVisible()
    await grid.getByRole('button', { name: 'Ordenar por Temperatura (°C)', exact: true }).click()
    await expect(grid.locator('tbody tr[data-grid-row-id]').first().locator('td[data-column-key="TemperatureC"]')).toHaveText(/(?:^|[^0-9])1°C\//)
    const columns = grid.getByRole('button', { name: 'Columnas', exact: true })
    await columns.click()
    for (const title of ['Creado', 'Actualizado']) await grid.getByLabel('Mostrar u ocultar ' + title, { exact: true }).check()
    await grid.getByLabel('Fijar Fecha', { exact: true }).selectOption('left')
    await grid.getByLabel('Fijar Temperatura (°C)', { exact: true }).selectOption('right')
    await page.keyboard.press('Escape')
    const table = grid.locator('table').first()
    await expect(table).toBeVisible()
    for (const viewport of [{ width: 768, height: 1024 }, { width: 390, height: 844 }]) {
      await page.setViewportSize(viewport)
      await assertPinGeometry(table, ['Date'], ['TemperatureC'])
      const row = table.locator('tbody tr[data-grid-row-id]').first()
      const left = row.locator('td[data-column-key="Date"]')
      const centre = row.locator('td[data-column-key="Id"]')
      await left.focus()
      await page.keyboard.press('ArrowRight')
      await assertCentreFocus(centre)
      const horizontal = await table.evaluate(element => element.parentElement!.scrollLeft)
      await page.keyboard.press('ArrowLeft')
      await expect(left).toBeFocused()
      expect(Math.abs(await table.evaluate(element => element.parentElement!.scrollLeft) - horizontal)).toBeLessThanOrEqual(2)
    }

    // Wider viewport accommodates two pins on each side and real resize/hide.
    await page.setViewportSize({ width: 1440, height: 900 })
    await columns.click()
    await grid.getByLabel('Fijar Creado', { exact: true }).selectOption('left')
    await grid.getByLabel('Fijar Actualizado', { exact: true }).selectOption('right')
    await page.keyboard.press('Escape')
    await assertPinGeometry(table, ['Date', 'CreatedAt'], ['TemperatureC', 'UpdatedAt'])
    const resizer = grid.getByRole('separator', { name: 'Redimensionar Fecha', exact: true })
    const size = Number(await resizer.getAttribute('aria-valuenow'))
    await resizer.focus()
    await resizer.press('ArrowRight')
    await expect(resizer).toHaveAttribute('aria-valuenow', String(size + 10))

    // Native pointer capture follows the drag outside the separator; cancelling
    // the same pointer must stop the resize even before the mouse is released.
    await resizer.evaluate(node => node.addEventListener('pointerdown', event => {
      node.setAttribute('data-proof-pointer', String((event as PointerEvent).pointerId))
    }, { once: true }))
    const box = await resizer.boundingBox()
    expect(box).not.toBeNull()
    const x = box!.x + box!.width / 2
    const y = box!.y + box!.height / 2
    await page.mouse.move(x, y)
    await page.mouse.down()
    try {
      await page.mouse.move(x + 10, y)
      await expect(resizer).toHaveAttribute('aria-valuenow', String(size + 20))
      const pointerId = Number(await resizer.getAttribute('data-proof-pointer'))
      expect(pointerId).toBeGreaterThan(0)
      await resizer.dispatchEvent('pointercancel', { pointerId })
      await page.mouse.move(x + 20, y)
      await expect(resizer).toHaveAttribute('aria-valuenow', String(size + 20))
    } finally {
      await page.mouse.up()
    }
    await assertPinGeometry(table, ['Date', 'CreatedAt'], ['TemperatureC', 'UpdatedAt'])

    const row = grid.locator('tbody tr[data-grid-row-id]').first()
    await row.locator('td[data-column-key="Date"]').focus()
    const horizontal = await table.evaluate(element => element.parentElement!.scrollLeft)
    await page.keyboard.press('ArrowRight')
    await expect(row.locator('td[data-column-key="CreatedAt"]')).toBeFocused()
    expect(Math.abs(await table.evaluate(element => element.parentElement!.scrollLeft) - horizontal)).toBeLessThanOrEqual(2)
    await page.keyboard.press('ArrowRight')
    await assertCentreFocus(row.locator('td[data-column-key="Id"]'))
    await page.keyboard.press('ArrowLeft')
    await expect(row.locator('td[data-column-key="CreatedAt"]')).toBeFocused()
    await page.keyboard.press('Space')
    await expect(row.getByRole('checkbox')).toBeChecked()
    await expect(grid.getByText('1 seleccionada', { exact: true })).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(row.getByRole('checkbox')).not.toBeChecked()

    await columns.click()
    await grid.getByLabel('Mostrar u ocultar Fecha', { exact: true }).uncheck()
    await grid.getByLabel('Mostrar u ocultar Actualizado', { exact: true }).uncheck()
    await page.keyboard.press('Escape')
    await expect(grid.getByRole('columnheader', { name: 'Fecha', exact: true })).toHaveCount(0)
    await expect(grid.getByRole('columnheader', { name: 'Actualizado', exact: true })).toHaveCount(0)
    await page.setViewportSize({ width: 768, height: 1024 })
    await assertPinGeometry(table, ['CreatedAt'], ['TemperatureC'])

    // If even the requested pins cannot fit at 390 px, keep the ordered
    // columns accessible by horizontal scroll rather than covering the grid.
    await page.setViewportSize({ width: 390, height: 844 })
    await columns.click()
    await grid.getByLabel('Fijar Resumen', { exact: true }).selectOption('left')
    await page.keyboard.press('Escape')
    const summary = table.getByRole('columnheader', { name: 'Resumen', exact: true })
    await expect(summary).toHaveAttribute('data-grid-pin-side', 'start')
    await expect.poll(() => summary.evaluate(node => getComputedStyle(node).position)).toBe('relative')
    expect(await table.evaluate(element => {
      const scroll = element.parentElement!
      scroll.scrollLeft = scroll.scrollWidth - scroll.clientWidth
      return scroll.scrollLeft
    })).toBeGreaterThan(20)
  } finally {
    sql("DELETE dbo.WeatherForecasts WHERE Summary LIKE N'" + prefix + " %'")
  }
})

test.describe('selection hit area on touch', () => {
  test.use({ hasTouch: true, viewport: { width: 390, height: 844 } })

  test('real grid selection remains usable from the label edge on mobile', async ({ page }) => {
    const account = await register()
    const prefix = 'TouchGrid ' + randomUUID()
    const values = Array.from({ length: 24 }, (_, i) =>
      "('2027-01-15'," + (i + 1) + ",N'" + prefix + ' ' + (i + 1) + "')")
    sql('INSERT dbo.WeatherForecasts([Date],TemperatureC,Summary) VALUES ' + values.join(','))
    try {
      await login(page, account)
      const toggle = page.getByRole('button', { name: 'Módulos', exact: true })
      await toggle.tap()
      await expect(toggle).toHaveAttribute('aria-expanded', 'true')
      const weatherLink = page.getByRole('navigation', { name: 'Menú de módulos' })
        .locator('a[href="/laboratory/weather"]').first()
      await expect(weatherLink).toBeVisible()
      await weatherLink.tap()
      await expect(page).toHaveURL(url => url.pathname === '/laboratory/weather' && !url.search)
      await expect(toggle).toHaveAttribute('aria-expanded', 'false')
      const grid = page.locator('[data-data-grid="WeatherForecasts"]')
      const searched = page.waitForResponse(response => response.request().method() === 'POST'
        && new URL(response.url()).pathname === '/api/datatable/WeatherForecasts/data'
        && response.request().postDataJSON().search === prefix)
      await grid.getByLabel('Buscar', { exact: true }).fill(prefix)
      const response = await searched
      expect(response.ok()).toBe(true)
      await response.finished()
      await expect(grid.getByText('24 filas', { exact: true })).toBeVisible()
      const row = grid.getByLabel(/^Seleccionar fila /).first()
      const label = row.locator('..')
      const pageCheckbox = grid.getByLabel('Seleccionar todas las filas de la página', { exact: true })
      await expect(row).toBeEnabled()
      await expect(pageCheckbox).toBeEnabled()
      const mobile = await label.boundingBox()
      expect(mobile?.width).toBeGreaterThanOrEqual(40)
      expect(mobile?.height).toBeGreaterThanOrEqual(40)
      await label.tap({ position: { x: 2, y: 2 } })
      await expect(row).toBeChecked()
      await expect(pageCheckbox).toHaveAttribute('aria-checked', 'mixed')
      await grid.getByRole('button', { name: 'Seleccionar todas las 24 filas coincidentes' }).click()
      await expect(row).toBeDisabled()
      // A disabled label cannot pass locator.tap actionability. Send actual
      // touchscreen input at its visible edge to prove it cannot toggle.
      await label.scrollIntoViewIfNeeded()
      const disabledEdge = await label.evaluate(element => {
        const box = element.getBoundingClientRect()
        const x = box.left + 2, y = box.top + 2
        return { x, y, hitsLabel: element.contains(document.elementFromPoint(x, y)) }
      })
      expect(disabledEdge.hitsLabel).toBe(true)
      await page.touchscreen.tap(disabledEdge.x, disabledEdge.y)
      await expect(row).toBeDisabled()
      await expect(row).toBeChecked()
      await expect(grid.getByText('24 seleccionadas', { exact: true })).toBeVisible()
      await grid.getByRole('button', { name: 'Borrar selección' }).click()
      await expect(row).not.toBeChecked()
      await page.setViewportSize({ width: 1440, height: 900 })
      const desktop = await label.boundingBox()
      expect(desktop?.width).toBeGreaterThanOrEqual(32)
      expect(desktop?.height).toBeGreaterThanOrEqual(32)
    } finally {
      sql("DELETE dbo.WeatherForecasts WHERE Summary LIKE N'" + prefix + " %'")
    }
  })
})
