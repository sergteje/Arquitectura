import { test, expect, type Page, type Locator } from '@playwright/test'
import { fixtureEnabled, goModule, login, register, sql } from '../e2e/fixtures/organizationFixture'
import { capture, captureResponsive, recordMetric } from './visual-support'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

const prefix = 'UI Baseline 267'
const dataRoute = '**/api/datatable/WeatherForecasts/data'

async function columns(page: Page) {
  const grid = page.locator('[data-data-grid="WeatherForecasts"]')
  await grid.getByRole('button', { name: 'Columnas', exact: true }).click()
  // Real controls and real persisted preference state, no CSS or DOM fixture overrides.
  for (const title of ['Creado', 'Actualizado']) {
    const checkbox = grid.getByLabel('Mostrar u ocultar ' + title, { exact: true })
    await expect(checkbox).toBeVisible()
    await checkbox.check()
  }
  await grid.getByLabel('Fijar Fecha', { exact: true }).selectOption('left')
  await grid.getByLabel('Fijar Temperatura (°C)', { exact: true }).selectOption('right')
  await captureResponsive(page, 'visual-grid-column-popover')
  await grid.getByRole('button', { name: 'Columnas', exact: true }).click()
}

async function observePin(table: Locator, scroll: 'start' | 'middle' | 'later') {
  return table.evaluate(async (el, step) => {
    const root = document.documentElement
    let container = el.parentElement
    while (container && container !== document.body && !['auto', 'scroll'].includes(getComputedStyle(container).overflowX)) {
      container = container.parentElement
    }
    const gridContainer = container && container !== document.body ? container : null
    const gridMax = gridContainer ? gridContainer.scrollWidth - gridContainer.clientWidth : 0
    const documentMax = root.scrollWidth - root.clientWidth
    const kind = gridMax > 10 ? 'grid' : documentMax > 10 ? 'document' : 'none'
    const max = kind === 'grid' ? gridMax : kind === 'document' ? documentMax : 0
    const target = step === 'start' ? 0 : Math.min(step === 'middle' ? 140 : 240, max)
    if (gridContainer) gridContainer.scrollLeft = kind === 'grid' ? target : 0
    window.scrollTo(kind === 'document' ? target : 0, window.scrollY)
    await new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve())))
    const frame = gridContainer && kind === 'grid' ? gridContainer.getBoundingClientRect() : { left: 0, right: root.clientWidth }
    const coords = (node: Element | undefined | null) => {
      if (!node) return null
      const r = node.getBoundingClientRect()
      return { x: Math.round(r.x * 100) / 100, left: Math.round((r.left - frame.left) * 100) / 100,
        right: Math.round((frame.right - r.right) * 100) / 100, width: Math.round(r.width * 100) / 100,
        position: getComputedStyle(node).position }
    }
    const header = (name: string) => Array.from(el.querySelectorAll('th')).find(x => x.getAttribute('aria-label') === name)
    const cell = (key: string) => el.querySelector('tbody td[data-column-key="' + key + '"]')
    return {
      step, kind, gridMax, documentMax,
      scrollLeft: kind === 'grid' ? gridContainer?.scrollLeft ?? 0 : window.scrollX,
      left: { header: coords(header('Fecha')), cell: coords(cell('Date')) },
      centre: { header: coords(header('Resumen')), cell: coords(cell('Summary')) },
      right: { header: coords(header('Temperatura (°C)')), cell: coords(cell('TemperatureC')) },
    }
  }, scroll)
}

test('visual baseline of login, shell, Weather, explicit themes, resize, pin geometry and controlled network failure', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable SQL service configured by Integration CI')
  test.setTimeout(240_000)
  const actor = await register()
  // Same visible fixture names, dates, values and shape on every before/after run.
  // Never run outside the disposable fixture, and remove only our labelled rows.
  const values = Array.from({ length: 24 }, (_, i) => {
    const n = i + 1
    const summary = prefix + ' ' + String(n).padStart(2, '0') + (n === 1 ? ' ' + 'Observacion'.repeat(10) : ' Viento y temperatura')
    return "('2027-01-15'," + n + ",N'" + summary + "')"
  })
  sql("DELETE dbo.WeatherForecasts WHERE Summary LIKE N'" + prefix + " %'; INSERT dbo.WeatherForecasts([Date],TemperatureC,Summary) VALUES " + values.join(','))
  try {
    await page.goto('/login')
    await expect(page.getByLabel('Correo electrónico')).toBeVisible()
    await captureResponsive(page, 'visual-login')
    await page.getByRole('button', { name: 'Registrarse', exact: true }).click()
    await expect(page.getByLabel('Nombre', { exact: true })).toBeVisible()
    await captureResponsive(page, 'visual-registration')
    await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click()
    await page.getByRole('button', { name: '¿Has olvidado tu contraseña?' }).click()
    await expect(page.getByRole('button', { name: 'Solicitar enlace', exact: true })).toBeVisible()
    await captureResponsive(page, 'visual-recovery')
    await page.getByRole('button', { name: 'Volver al inicio de sesión' }).click()
    await login(page, actor)
    await captureResponsive(page, 'visual-shell-home')
    await page.setViewportSize({ width: 390, height: 844 })
    const mobile = page.getByRole('button', { name: 'Módulos', exact: true })
    await expect(mobile).toBeVisible()
    await mobile.focus()
    await mobile.press('Enter')
    await expect(mobile).toHaveAttribute('aria-expanded', 'true')
    await expect(page.getByRole('navigation', { name: 'Menú de módulos' })).toBeVisible()
    await capture(page, 'visual-mobile-menu-open')
    await page.keyboard.press('Escape')
    await expect(mobile).toHaveAttribute('aria-expanded', 'false')
    await expect(mobile).toBeFocused()
    await capture(page, 'visual-mobile-menu-focus')
    await page.setViewportSize({ width: 1440, height: 900 })
    await goModule(page, '/laboratory/weather')
    const grid = page.locator('[data-data-grid="WeatherForecasts"]')
    const search = grid.getByLabel('Buscar', { exact: true })
    await search.fill(prefix)
    await expect(grid.getByText('24 filas', { exact: true })).toBeVisible()
    await captureResponsive(page, 'visual-weather-normal')

    // Repeatable interaction wall-clock baseline only. Includes real UI and HTTP/cache;
    // not a CPU/profile or a comparison with the pre-FE05 engine.
    const tempHead = grid.getByRole('columnheader', { name: 'Temperatura (°C)' })
    const sort = tempHead.getByRole('button')
    const firstTemp = grid.locator('tbody tr[data-grid-row-id]').first().locator('td[data-column-key="TemperatureC"]')
    const samples: { direction: string; elapsedMs: number }[] = []
    for (let i = 0; i < 3; i++) {
      for (const [direction, expected] of [['ascending', '1°C'], ['descending', '24°C']] as const) {
        const start = performance.now()
        await sort.click()
        await expect(tempHead).toHaveAttribute('aria-sort', direction)
        await expect(firstTemp).toHaveText(new RegExp(`(?:^|[^0-9])${expected}/`))
        samples.push({ direction, elapsedMs: Math.round((performance.now() - start) * 100) / 100 })
      }
      await sort.click()
      await expect(tempHead).toHaveAttribute('aria-sort', 'none')
    }
    recordMetric('weather-sort-samples', { fixture: '24 labelled rows; 1440x900; 3 asc and 3 desc real interactions', samples })
    await sort.click()
    await expect(tempHead).toHaveAttribute('aria-sort', 'ascending')
    await expect(firstTemp).toHaveText(/(?:^|[^0-9])1°C\//)
    await columns(page)
    await page.setViewportSize({ width: 390, height: 844 })
    const table = grid.locator('table').first()
    await expect(table).toBeVisible()
    const before = await observePin(table, 'start')
    await capture(page, 'visual-pin-before-scroll')
    const after = await observePin(table, 'middle')
    await capture(page, 'visual-pin-after-scroll')
    const moved = after.scrollLeft - before.scrollLeft
    const deltas = {
      leftHeader: before.left.header && after.left.header ? after.left.header.left - before.left.header.left : null,
      leftCell: before.left.cell && after.left.cell ? after.left.cell.left - before.left.cell.left : null,
      centreHeader: before.centre.header && after.centre.header ? after.centre.header.left - before.centre.header.left : null,
      centreCell: before.centre.cell && after.centre.cell ? after.centre.cell.left - before.centre.cell.left : null,
      rightHeader: before.right.header && after.right.header ? after.right.header.right - before.right.header.right : null,
      rightCell: before.right.cell && after.right.cell ? after.right.cell.right - before.right.cell.right : null,
    }
    const exercised = moved > 10 && before.kind === after.kind && deltas.centreCell !== null && Math.abs(deltas.centreCell) > 10
    const stayed = (delta: number | null) => exercised && delta !== null ? Math.abs(delta) <= 2 : null
    recordMetric('pin-geometry', { before, after, actualScrollDelta: moved, deltas, exercised,
      leftHeaderStayed: stayed(deltas.leftHeader), leftCellStayed: stayed(deltas.leftCell),
      rightHeaderStayed: stayed(deltas.rightHeader), rightCellStayed: stayed(deltas.rightCell),
      note: 'Baseline observations only. No expected pinned verdict or injected CSS.' })
    // Supplemental AFTER evidence: the paired original mobile PNG can be
    // above the grid fold. Scroll the actual table frame into view and record
    // a second horizontal movement once sticky columns have reached their rails.
    const originalVertical = await page.evaluate(() => window.scrollY)
    await table.locator('xpath=..').scrollIntoViewIfNeeded()
    const settledBefore = await observePin(table, 'middle')
    await capture(page, 'visual-pin-detail-before-scroll')
    const settledAfter = await observePin(table, 'later')
    await capture(page, 'visual-pin-detail-after-scroll')
    const settledDelta = settledAfter.scrollLeft - settledBefore.scrollLeft
    const settledDeltas = {
      leftHeader: settledBefore.left.header && settledAfter.left.header ? settledAfter.left.header.left - settledBefore.left.header.left : null,
      leftCell: settledBefore.left.cell && settledAfter.left.cell ? settledAfter.left.cell.left - settledBefore.left.cell.left : null,
      centreHeader: settledBefore.centre.header && settledAfter.centre.header ? settledAfter.centre.header.left - settledBefore.centre.header.left : null,
      centreCell: settledBefore.centre.cell && settledAfter.centre.cell ? settledAfter.centre.cell.left - settledBefore.centre.cell.left : null,
      rightHeader: settledBefore.right.header && settledAfter.right.header ? settledAfter.right.header.right - settledBefore.right.header.right : null,
      rightCell: settledBefore.right.cell && settledAfter.right.cell ? settledAfter.right.cell.right - settledBefore.right.cell.right : null,
    }
    const settledExercised = settledDelta > 10 && settledBefore.kind === settledAfter.kind
      && settledDeltas.centreCell !== null && Math.abs(settledDeltas.centreCell) > 10
    const settledStayed = (delta: number | null) => settledExercised && delta !== null ? Math.abs(delta) <= 2 : null
    recordMetric('pin-geometry-settled', {
      before: settledBefore, after: settledAfter, actualScrollDelta: settledDelta, deltas: settledDeltas, exercised: settledExercised,
      leftHeaderStayed: settledStayed(settledDeltas.leftHeader), leftCellStayed: settledStayed(settledDeltas.leftCell),
      rightHeaderStayed: settledStayed(settledDeltas.rightHeader), rightCellStayed: settledStayed(settledDeltas.rightCell),
      note: 'Supplemental AFTER-only after table entered viewport; primary start-to-middle geometry remains comparable to BEFORE.',
    })
    await observePin(table, 'start')
    await page.evaluate(y => window.scrollTo(0, y), originalVertical)
    await page.setViewportSize({ width: 1440, height: 900 })

    // Exercise explicit app theme opposite the OS; measure current computed values,
    // never infer that dark: classes follow the explicit app setting.
    await page.emulateMedia({ colorScheme: 'light' })
    await page.getByRole('button', { name: 'Cambiar tema', exact: true }).click()
    await expect(page.locator('html')).toHaveClass(/(?:^|\s)dark(?:\s|$)/)
    await captureResponsive(page, 'visual-weather-dark-os-light')
    await page.emulateMedia({ colorScheme: 'dark' })
    await page.getByRole('button', { name: 'Cambiar tema', exact: true }).click()
    await expect(page.locator('html')).not.toHaveClass(/(?:^|\s)dark(?:\s|$)/)
    await captureResponsive(page, 'visual-weather-light-os-dark')
    await page.getByRole('combobox', { name: 'Idioma' }).selectOption('en-US')
    await expect(page.locator('html')).toHaveAttribute('lang', 'en-US')
    await expect(page.getByRole('heading', { name: 'Weather forecasts' })).toBeVisible()
    await captureResponsive(page, 'visual-weather-english')
    await page.getByRole('combobox', { name: 'Language' }).selectOption('es-ES')
    await expect(page.locator('html')).toHaveAttribute('lang', 'es-ES')
    await page.emulateMedia({ colorScheme: 'light' })

    await page.getByRole('button', { name: 'Crear', exact: true }).click()
    const editor = page.getByRole('dialog')
    await expect(editor).toBeVisible()
    await editor.getByLabel('Resumen', { exact: true }).fill('Borrador visual sin guardar')
    await captureResponsive(page, 'visual-weather-editor')
    await page.keyboard.press('Escape')
    const confirmation = page.getByRole('alertdialog')
    await expect(confirmation).toBeVisible()
    await captureResponsive(page, 'visual-weather-dirty-confirm')
    await confirmation.getByRole('button', { name: 'Descartar cambios' }).click()
    await expect(editor).toHaveCount(0)

    // Deliberately fail the real request at the transport, with no fabricated
    // response body; capture the app's actual error UI and recover.
    await page.route(dataRoute, route => route.abort('failed'))
    try {
      await search.fill(prefix + ' controlled-network-error')
      await expect(grid.getByText('No se pudo cargar la tabla', { exact: true })).toBeVisible({ timeout: 20_000 })
      await captureResponsive(page, 'visual-weather-network-error')
    } finally { await page.unroute(dataRoute) }
    await search.fill(prefix)
    await expect(grid.getByText('24 filas', { exact: true })).toBeVisible()
    await capture(page, 'visual-weather-recovered')
  } finally {
    sql("DELETE dbo.WeatherForecasts WHERE Summary LIKE N'" + prefix + " %'")
  }
})
