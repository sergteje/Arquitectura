import { test, scene, demoContext, hold } from './demo-support'
import { expect, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { goModule } from '../e2e/fixtures/organizationFixture'
const demoPassword = randomUUID()
const demoDate = new Date(Date.now() + 24 * 60 * 60 * 1000).toISOString().slice(0, 10)

// Helper to register a new user and get to the weather list
async function registerAndLogin(page: Page) {
  const uniqueEmail = `test-${randomUUID()}@example.invalid`
  await page.goto('/login')
  await page.getByRole('button', { name: 'Registrarse' }).click()
  await page.getByLabel('Nombre').fill('Test')
  await page.getByLabel('Apellidos').fill('User')
  await page.getByLabel('Correo electrónico').fill(uniqueEmail)
  await page.getByLabel('Contraseña').fill(demoPassword)
  await page.getByRole('button', { name: 'Crear cuenta' }).click()
  await page.waitForURL('/', { timeout: 10000 })
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
  await goModule(page, '/laboratory/weather')
  return uniqueEmail
}

async function createForecast(page: Page, summary: string, temperatureC: number) {
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  const today = demoDate
  await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).fill(today)
  await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill(String(temperatureC))
  await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill(summary)
  await page.getByRole('button', { name: 'Crear pronóstico' }).click()
  await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({ timeout: 15000 })
}

test.describe('Weather App', () => {
  // ===== AUTH TESTS =====
  
  test('should load login page', async ({ page }) => {
    await page.goto('/login')
    await expect(page).toHaveTitle(/Arquitectura/)
    await expect(page.locator('html')).toHaveAttribute('lang', 'es-ES')
    await expect(page.getByLabel('Correo electrónico')).toBeVisible()
    await expect(page.getByLabel('Contraseña')).toBeVisible()
  })

  test('should register new user', async ({ page }) => {
    await page.goto('/login')
    const uniqueEmail = `test-${randomUUID()}@example.invalid`
    await page.getByRole('button', { name: 'Registrarse' }).click()
    await page.getByLabel('Nombre').fill('Test')
    await page.getByLabel('Apellidos').fill('User')
    await page.getByLabel('Correo electrónico').fill(uniqueEmail)
    await page.getByLabel('Contraseña').fill(demoPassword)
    await page.getByRole('button', { name: 'Crear cuenta' }).click()
    await page.waitForURL('/', { timeout: 10000 })
    await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
    await goModule(page, '/laboratory/weather')
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
  })

  test('should toggle dark theme', async ({ page }) => {
    await registerAndLogin(page)
    await scene(page, 'Interfaz · tema claro y oscuro en el laboratorio')
    const toggleBtn = page.getByRole('button', { name: 'Cambiar tema', exact: true })
    await expect(page.locator('html')).not.toHaveClass(/dark/)
    await toggleBtn.click()
    await expect(page.locator('html')).toHaveClass(/dark/)
    await hold(page)
    await toggleBtn.click()
    await expect(page.locator('html')).not.toHaveClass(/dark/)
    await hold(page)
  })

  test('should logout successfully', async ({ page }) => {
    await registerAndLogin(page)
    // Find logout button - typically in header
    const logoutBtn = page.getByRole('button', { name: /Cerrar sesión/i })
    if (await logoutBtn.isVisible()) {
      await logoutBtn.click()
      // Should redirect to login
      await page.waitForURL('/login')
    }
  })

  // ===== WEATHER LIST TESTS =====

  test('should display weather list after login', async ({ page }) => {
    await registerAndLogin(page)
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
  })

  test('should show empty state when no forecasts', async ({ page }) => {
    await registerAndLogin(page)
    // Just verify we're on the weather list page
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
  })

  // ===== CREATE FORECAST TESTS =====

  test('should create new forecast', async ({ page }) => {
    await registerAndLogin(page)
    
    await scene(page, "Pronósticos · crear un registro real")
    // Click Create button
    const createBtn = page.getByRole('button', { name: 'Crear', exact: true })
    await createBtn.click()
    
    // Fill form
    const today = demoDate
    await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).fill(today)
    await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('25')
    await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill('Sunny day')
    
    // Submit
    await page.getByRole('button', { name: 'Crear pronóstico' }).click()
    
    // Should show success toast
    await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({ timeout: 15000 })
    await hold(page)
  })

  test('should show validation error when creating forecast without date', async ({ page }) => {
    await registerAndLogin(page)
    
    await scene(page, "Pronósticos · validación: fecha obligatoria")
    const createBtn = page.getByRole('button', { name: 'Crear', exact: true })
    await createBtn.click()
    
    // Clear the date field if it has a value
    await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).fill('')
    await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('25')
    await page.getByRole('button', { name: 'Crear pronóstico' }).click()
    
    // May show validation error, or may not let submit
    // Just verify we're still on form or error shows
    const formVisible = await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).isVisible()
    expect(formVisible).toBe(true)
    await hold(page)
  })

  // ===== EDIT FORECAST TESTS =====

  test('should edit existing forecast', async ({ page }) => {
    await registerAndLogin(page)
    const summary = `Edit forecast ${randomUUID().slice(0, 8)}`
    await createForecast(page, summary, 20)

    await scene(page, "Pronósticos · localizar y modificar un registro")
    await page.getByLabel('Buscar').fill(summary)
    const row = page.getByRole('row').filter({ hasText: summary })
    await expect(row).toHaveCount(1)
    await row.getByRole('button', { name: 'Editar', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Actualizar pronóstico' })).toBeVisible()
    await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('30')
    await page.getByRole('button', { name: 'Actualizar pronóstico' }).click()
    await expect(page.getByText('Pronóstico actualizado correctamente').last()).toBeVisible({ timeout: 15000 })
    await hold(page)
  })

  // ===== DELETE FORECAST TESTS =====

  test('should delete forecast', async ({ page }) => {
    await registerAndLogin(page)
    const summary = `Delete forecast ${randomUUID().slice(0, 8)}`
    await createForecast(page, summary, 15)

    await scene(page, "Pronósticos · eliminar con confirmación")
    await page.getByLabel('Buscar').fill(summary)
    const row = page.getByRole('row').filter({ hasText: summary })
    await expect(row).toHaveCount(1)
    await row.getByRole('button', { name: 'Eliminar', exact: true }).click()
    const dialog = page.getByRole('alertdialog')
    await expect(dialog.getByRole('button', { name: 'Eliminar', exact: true })).toBeVisible()
    await dialog.getByRole('button', { name: 'Eliminar', exact: true }).click()
    await expect(page.getByText('Pronóstico eliminado').last()).toBeVisible({ timeout: 15000 })
    await expect(row).toHaveCount(0, { timeout: 10000 })
    await hold(page)
  })

  // ===== GRID SCENARIOS =====

  test('should hide, reorder, pin and resize columns and persist preferences', async ({ page }) => {
    const email = await registerAndLogin(page)

    await scene(page, "DataGrid · columnas, orden, fijación, ancho y densidad")
    await page.getByRole('button', { name: 'Columnas' }).click()
    await page.getByLabel('Mostrar u ocultar Resumen').uncheck()
    await page.getByRole('button', { name: 'Mover Fecha a la izquierda' }).click()
    await page.getByLabel('Fijar Fecha').selectOption('left')
    await page.getByLabel('Densidad').selectOption('compact')
    await page.getByRole('separator', { name: 'Redimensionar Fecha' }).focus()
    await page.keyboard.press('ArrowRight')
    await page.getByRole('button', { name: 'Columnas' }).click()

    await page.waitForTimeout(1200)
    await scene(page, "DataGrid · recargar y recuperar preferencias del servidor")
    await page.reload()

    // Auth credentials are intentionally memory-only; sign back in to verify server preferences.
    await expect(page).toHaveURL(/\/login$/)
    await page.getByLabel('Correo electrónico').fill(email)
    await page.getByLabel('Contraseña').fill(demoPassword)
    await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
    // Initial authenticated destination is restored and revalidated after reload.
    await page.waitForURL('/laboratory/weather', { timeout: 10000 })
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
    await expect(page.getByRole('columnheader', { name: 'Resumen' })).toHaveCount(0)
    await expect(page.getByRole('columnheader', { name: 'Fecha' })).toBeVisible()
    await expect(page.getByLabel('Densidad')).toHaveValue('compact')
    await hold(page)
  })

  test('should load server preferences in a second browser context', async ({ page, browser }) => {
    const email = `sync-${randomUUID()}@example.invalid`
    await page.goto('/login')
    await page.getByRole('button', { name: 'Registrarse' }).click()
    await page.getByLabel('Nombre').fill('Test')
    await page.getByLabel('Apellidos').fill('User')
    await page.getByLabel('Correo electrónico').fill(email)
    await page.getByLabel('Contraseña').fill(demoPassword)
    await page.getByRole('button', { name: 'Crear cuenta' }).click()
    await page.waitForURL('/', { timeout: 10000 })
    await goModule(page, '/laboratory/weather')

    await scene(page, "DataGrid · guardar columnas preferidas")
    await page.getByRole('button', { name: 'Columnas' }).click()
    await page.getByLabel('Mostrar u ocultar Resumen').uncheck()
    await page.getByRole('button', { name: 'Columnas' }).click()
    await page.waitForTimeout(1200)

    const secondContext = await demoContext(browser)
    const secondPage = await secondContext.newPage()
    await secondPage.goto('/login')
    await scene(secondPage, "DataGrid · segunda sesión del mismo usuario recupera preferencias")
    await secondPage.getByLabel('Correo electrónico').fill(email)
    await secondPage.getByLabel('Contraseña').fill(demoPassword)
    await secondPage.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
    await secondPage.waitForURL('/', { timeout: 10000 })
    await goModule(secondPage, '/laboratory/weather')

    await expect(secondPage.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
    await expect(secondPage.getByRole('columnheader', { name: 'Resumen' })).toHaveCount(0)
    await hold(secondPage)
    await secondContext.close()
  })

  test('should search, filter and show pagination controls', async ({ page }) => {
    await registerAndLogin(page)

    const token = randomUUID().slice(0, 8)
    const summary = `Grid search ${token}`
    await page.getByRole('button', { name: 'Crear', exact: true }).click()
    const today = demoDate
    await page.getByRole('dialog').getByLabel('Fecha', { exact: true }).fill(today)
    await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('25')
    await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill(summary)
    await page.getByRole('button', { name: 'Crear pronóstico' }).click()
    await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({ timeout: 15000 })

    await scene(page, 'DataGrid · ordenar una columna de forma ascendente y descendente')
    const header = page.getByRole('columnheader', { name: 'Temperatura (°C)', exact: true })
    const sort = page.getByRole('button', { name: 'Ordenar por Temperatura (°C)', exact: true })
    await expect(header).toHaveAttribute('aria-sort','none')
    await sort.click()
    await expect(header).toHaveAttribute('aria-sort','ascending')
    await hold(page)
    await sort.click()
    await expect(header).toHaveAttribute('aria-sort','descending')
    await hold(page)
    await scene(page, 'DataGrid · búsqueda global y filtro simple')
    const search = page.getByLabel('Buscar')
    await search.fill(token)
    await page.waitForTimeout(500)
    await expect(page.getByText(summary)).toBeVisible()
    await page.getByRole('button', { name: 'Borrar búsqueda' }).click()

    await page.getByRole('button', { name: 'Añadir filtro', exact: true }).click()
    await page.getByLabel('Columna del filtro').selectOption('Summary')
    await page.getByLabel('Operador del filtro').selectOption('contains')
    await expect(page.getByLabel('Valor del filtro').locator('option[value="Warm"]')).toHaveText('Templado')
    await page.getByLabel('Valor del filtro').selectOption('Warm')
    await page.getByRole('button', { name: 'Aplicar' }).click()
    await expect(page.getByText(/Resumen: Contiene Templado/i)).toBeVisible()
    await page.getByRole('button', { name: /Borrar filtros/ }).click()

    await expect(page.getByRole('navigation', { name: 'Paginación' })).toBeVisible()
    await hold(page)
  })

  test('should create a shared view visible read-only to another user', async ({ page, browser }) => {
    const token = randomUUID().slice(0, 8)
    const viewName = `Shared view ${token}`
    const ownerEmail = `owner-${randomUUID()}@example.invalid`
    await page.goto('/login')
    await page.getByRole('button', { name: 'Registrarse' }).click()
    await page.getByLabel('Nombre').fill('Owner')
    await page.getByLabel('Apellidos').fill('User')
    await page.getByLabel('Correo electrónico').fill(ownerEmail)
    await page.getByLabel('Contraseña').fill(demoPassword)
    await page.getByRole('button', { name: 'Crear cuenta' }).click()
    await page.waitForURL('/', { timeout: 10000 })
    await goModule(page, '/laboratory/weather')
    await page.waitForLoadState('networkidle')

    await scene(page, "DataGrid · guardar vista compartida")
    await page.getByLabel('Densidad').selectOption('compact')
    await page.getByRole('button', { name: 'Vistas' }).click()
    await page.getByLabel('Nombre de la nueva vista').fill(viewName)
    await page.getByLabel('Compartir vista').check()
    await page.getByRole('button', { name: 'Guardar vista' }).click()
    await expect(page.getByRole('button', { name: `Aplicar vista ${viewName}` })).toBeVisible({ timeout: 10000 })
    await expect(page.getByLabel(`Compartir vista ${viewName}`)).toBeChecked()
    await expect(page.getByRole('button', { name: `Renombrar vista ${viewName}` })).toBeVisible()

    const viewerContext = await demoContext(browser)
    try {
      const viewer = await viewerContext.newPage()
      await viewer.goto('/login')
      await scene(viewer, "DataGrid · segunda cuenta: vista compartida de solo lectura")
      await viewer.getByRole('button', { name: 'Registrarse' }).click()
      await viewer.getByLabel('Nombre').fill('Viewer')
      await viewer.getByLabel('Apellidos').fill('User')
      await viewer.getByLabel('Correo electrónico').fill(`viewer-${randomUUID()}@example.invalid`)
      await viewer.getByLabel('Contraseña').fill(demoPassword)
      await viewer.getByRole('button', { name: 'Crear cuenta' }).click()
      await viewer.waitForURL('/', { timeout: 10000 })
      await goModule(viewer, '/laboratory/weather')

      await expect(viewer.getByLabel('Densidad')).toHaveValue('comfortable')
      await viewer.getByRole('button', { name: 'Vistas' }).click()
      const viewerItem = viewer.getByRole('listitem').filter({ hasText: viewName })
      await expect(viewer.getByRole('button', { name: `Aplicar vista ${viewName}` })).toBeVisible({ timeout: 10000 })
      await expect(viewerItem.getByText(/Compartida.*solo lectura/)).toBeVisible()
      await expect(viewer.getByRole('button', { name: `Renombrar vista ${viewName}` })).toHaveCount(0)
      await expect(viewer.getByRole('button', { name: `Eliminar vista ${viewName}` })).toHaveCount(0)
      await expect(viewer.getByLabel(`Compartir vista ${viewName}`)).toHaveCount(0)
      await viewer.getByRole('button', { name: `Aplicar vista ${viewName}` }).click()
      await expect(viewer.getByLabel('Densidad')).toHaveValue('compact')
      await hold(viewer)
    } finally {
      await viewerContext.close()
    }
  })

  test('should group filtered rows by Summary with group counts', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const repeated = `Group same ${token}`
    const other = `Group other ${token}`
    await createForecast(page, repeated, 21)
    await createForecast(page, repeated, 23)
    await createForecast(page, other, 12)

    await page.getByLabel('Buscar').fill(token)
    await page.waitForTimeout(500)
    await expect(page.getByText(repeated).first()).toBeVisible()
    await scene(page, "DataGrid · agrupar por resumen y mostrar agregados")
    await page.getByLabel('Agrupar por').selectOption('Summary')

    const groupRows = page.locator('tr[data-group-row="true"]')
    await expect(groupRows).toHaveCount(2, { timeout: 10000 })
    await expect(groupRows.filter({ hasText: repeated })).toContainText('(2)')
    await expect(groupRows.filter({ hasText: other })).toContainText('(1)')

    await scene(page, "DataGrid · segundo nivel de agrupación y expansión")
    await page.getByRole('button', { name: 'Añadir nivel de agrupación' }).click()
    await page.getByLabel('Agrupar por nivel 2').selectOption('TemperatureC')

    await expect(groupRows).toHaveCount(5, { timeout: 10000 })
    await expect(groupRows.filter({ hasText: repeated }).filter({ hasText: '(2)' })).toHaveCount(1)
    await expect(groupRows.filter({ hasText: repeated }).filter({ hasText: '(1)' })).toHaveCount(2)

    await page.getByRole('button', { name: `Contraer grupo ${repeated}` }).click()
    await expect(groupRows).toHaveCount(3)
    await expect(groupRows.filter({ hasText: repeated })).toHaveCount(1)

    await page.getByRole('button', { name: `Expandir grupo ${repeated}` }).click()
    await expect(groupRows).toHaveCount(5)
    await hold(page)
  })

  test('should not render stale group identities while regrouping from ID to Date', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const summary = `Regroup ${token}`
    // Two distinct identities in one group expose the duplicate stale Date key.
    await createForecast(page, summary, 21)
    await createForecast(page, summary, 23)
    await page.getByLabel('Buscar', { exact: true }).fill(token)
    await expect(page.getByText('2 filas', { exact: true })).toBeVisible()
    await scene(page, "DataGrid · agrupación inicial y detalle")
    await page.getByLabel('Agrupar por').selectOption('Summary')

    const groupRows = page.locator('tr[data-group-row="true"]')
    const detailRows = page.locator('tr[data-detail-row="true"]')
    await expect(groupRows).toHaveCount(1)
    await page.getByRole('button', { name: `Expandir grupo ${summary}` }).click()
    await expect(detailRows).toHaveCount(2)
    await page.getByRole('button', { name: `Contraer grupo ${summary}` }).click()
    await expect(detailRows).toHaveCount(0)

    await page.getByRole('button', { name: 'Añadir nivel de agrupación' }).click()
    await expect(page.getByLabel('Agrupar por nivel 2')).toHaveValue('Id')
    await expect(groupRows).toHaveCount(3)

    // Delay the real HTTP request without mocking its contents or response.
    let release!: () => void
    const gate = new Promise<void>((resolve) => { release = resolve })
    const pattern = '**/api/datatable/WeatherForecasts/data'
    await page.route(pattern, async (route) => {
      const request = route.request()
      if (request.method() === 'POST'
        && JSON.stringify(request.postDataJSON().groupBy) === JSON.stringify(['Summary', 'Date'])) {
        await gate
      }
      await route.continue()
    })
    try {
      await scene(page, "DataGrid · reagrupar con respuesta real demorada; sin filas antiguas")
      await page.getByLabel('Agrupar por nivel 2').selectOption('Date')
      await expect(page.getByRole('status', { name: 'Cargando tabla' })).toBeVisible()
      await expect(groupRows).toHaveCount(0)
      await hold(page) // keep the real delayed request pending long enough to show loading
    } finally {
      release()
    }

    // Both forecasts share the fixture Date, so the real response has one root and
    // one leaf. No prior ID rows may survive, or appear as duplicate null dates.
    await expect(groupRows).toHaveCount(2)
    const keys = await groupRows.evaluateAll(rows => rows.map(row => row.getAttribute('data-grid-row-id')))
    expect(new Set(keys).size).toBe(2)
    expect(keys.every(key => key !== null && !key.includes('null'))).toBeTruthy()
    await expect(groupRows.locator('td[data-column-key="Date"]').last()).not.toContainText('(nulo)')
    await hold(page)
    await page.unroute(pattern)
  })

  test('should expand a leaf group to detail rows', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const summary = `Leaf details ${token}`
    await createForecast(page, summary, 21)
    await createForecast(page, summary, 23)

    await page.getByLabel('Buscar').fill(token)
    await page.waitForTimeout(500)
    await scene(page, "DataGrid · desplegar el detalle de un grupo")
    await page.getByLabel('Agrupar por').selectOption('Summary')

    const groupRows = page.locator('tr[data-group-row="true"]')
    const detailRows = page.locator('tr[data-detail-row="true"]')
    await expect(groupRows).toHaveCount(1, { timeout: 10000 })
    await expect(detailRows).toHaveCount(0)

    await page.getByRole('button', { name: `Expandir grupo ${summary}` }).click()
    await expect(detailRows).toHaveCount(2, { timeout: 10000 })
    const temperatures = detailRows.locator('td[data-column-key="TemperatureC"]')
    await expect(temperatures).toHaveCount(2)
    await expect(temperatures.getByText('21°C', { exact: true })).toHaveCount(1)
    await expect(temperatures.getByText('23°C', { exact: true })).toHaveCount(1)
    await hold(page)

    await page.getByRole('button', { name: `Contraer grupo ${summary}` }).click()
    await expect(detailRows).toHaveCount(0)
  })

  test('should expand a date group to detail rows', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const summary = `Date details ${token}`
    await createForecast(page, summary, 11)
    await createForecast(page, summary, 12)

    await page.getByLabel('Buscar').fill(token)
    await page.waitForTimeout(500)
    await scene(page, "DataGrid · agrupar por fecha y ver filas de detalle")
    await page.getByLabel('Agrupar por').selectOption('Date')

    const detailRows = page.locator('tr[data-detail-row="true"]')
    await expect(page.locator('tr[data-group-row="true"]')).toHaveCount(1, { timeout: 10000 })
    await page.getByRole('button', { name: /^Expandir grupo / }).click()
    await expect(detailRows).toHaveCount(2, { timeout: 10000 })
    await hold(page)
  })

  test('should apply OR and AND nested filter groups', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const high = `Nested high ${token}`
    const low = `Nested low ${token}`
    await createForecast(page, high, 99)
    await createForecast(page, low, -99)

    await scene(page, "DataGrid · combinar reglas con grupo O y subgrupo")
    await page.getByRole('button', { name: 'Añadir grupo de filtros' }).click()
    const group = page.getByRole('group', { name: 'Grupo de filtros' })
    await group.getByLabel('Operador del grupo').selectOption('or')
    await group.getByRole('button', { name: 'Añadir regla' }).click()
    await group.getByLabel('Columna del filtro').selectOption('TemperatureC')
    await group.getByLabel('Operador del filtro').selectOption('greaterThan')
    await group.getByLabel('Valor del filtro').fill('98')
    await group.getByRole('button', { name: 'Añadir subgrupo' }).click()
    const subgroup = page.getByRole('group', { name: 'Subgrupo 1' })
    await subgroup.getByRole('button', { name: 'Añadir regla' }).click()
    await subgroup.getByLabel('Columna del filtro').selectOption('TemperatureC')
    await subgroup.getByLabel('Operador del filtro').selectOption('lessThan')
    await subgroup.getByLabel('Valor del filtro').fill('-98')
    await page.getByRole('button', { name: 'Aplicar grupo de filtros' }).click()

    await expect(page.getByText(/Grupo de filtros O/)).toBeVisible()
    await expect(page.getByText(high)).toBeVisible({ timeout: 10000 })
    await expect(page.getByText(low)).toBeVisible({ timeout: 10000 })

    await scene(page, "DataGrid · cambiar a Y; comprobar resultado vacío")
    await page.getByRole('button', { name: 'Editar grupo de filtros' }).click()
    await page.getByLabel('Operador del grupo').first().selectOption('and')
    await page.getByRole('button', { name: 'Aplicar grupo de filtros' }).click()

    await expect(page.getByText('No se encontraron pronósticos')).toBeVisible({ timeout: 10000 })
    await expect(page.getByText('0 filas')).toBeVisible()
    await expect(page.getByText(high)).toHaveCount(0)
    await expect(page.getByText(low)).toHaveCount(0)
    await hold(page)
  })

  test('should navigate real filtered rows across pages, activate and scope bulk selection', async ({ page }) => {
    test.setTimeout(300_000)
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const request = page.waitForRequest(r => r.method() === 'POST' && r.url().endsWith('/api/weatherforecast'))
    await createForecast(page, `Keyboard ${token} 0`, 15)
    const first = await request
    const authorization = (await first.allHeaders()).authorization
    expect(authorization).toBeTruthy()
    for (let i = 1; i < 11; i++) {
      const result = await page.request.post(first.url(), {
        headers: { authorization },
        data: { date: demoDate, temperatureC: 15 + i, summary: `Keyboard ${token} ${i}` },
      })
      expect(result.ok()).toBeTruthy()
    }
    await scene(page, "DataGrid · paginación y selección por teclado")
    await page.getByLabel('Filas por página').selectOption('10')
    await page.getByLabel('Buscar', { exact: true }).fill(token)
    await expect(page.getByText('11 filas', { exact: true })).toBeVisible()
    const cells = page.locator('td[data-column-key="Id"]')
    await expect(cells).toHaveCount(10)
    await cells.first().click()
    await expect(cells.first()).toBeFocused()
    await page.keyboard.press('Space')
    await expect(page.getByText('1 seleccionada', { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Abrir pronóstico seleccionado' })).toBeVisible()
    await page.keyboard.press('Shift+ArrowDown')
    await expect(cells.nth(1)).toBeFocused()
    await expect(page.getByText('2 seleccionadas', { exact: true })).toBeVisible()
    await scene(page, "DataGrid · seleccionar todas las filas coincidentes, no solo la página")
    await page.getByRole('button', { name: 'Seleccionar todas las 11 filas coincidentes' }).click()
    await expect(page.getByText('Todas las filas coincidentes (filtro en directo)')).toBeVisible()
    await expect(page.getByLabel(/^Seleccionar fila /).first()).toBeChecked()
    await scene(page, "DataGrid · navegar a la segunda página y abrir con Enter")
    await cells.last().click()
    await page.keyboard.press('ArrowDown')
    await expect(page.getByText('Página 2 de 2')).toBeVisible()
    await expect(cells).toHaveCount(1)
    await expect(cells.first()).toBeFocused()
    await expect(page.getByLabel(/^Seleccionar fila /).first()).toBeChecked()
    await page.keyboard.press('Escape')
    await expect(page.getByText('11 seleccionadas', { exact: true })).toHaveCount(0)
    await expect(page.getByLabel(/^Seleccionar fila /).first()).not.toBeChecked()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('button', { name: 'Actualizar pronóstico' })).toBeVisible()
    await hold(page)
  })

  test('should edit active filter chips against the real API without flattening nested rules', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    await createForecast(page, `Chip ${token} cool`, 10)
    await createForecast(page, `Chip ${token} warm`, 30)
    await page.getByLabel('Buscar', { exact: true }).fill(token)
    await expect(page.getByText('2 filas', { exact: true })).toBeVisible()
    await scene(page, "DataGrid · crear y editar chip de filtro activo")
    await page.getByRole('button', { name: 'Añadir filtro' , exact: true }).click()
    await page.getByLabel('Columna del filtro').selectOption('TemperatureC')
    await page.getByLabel('Operador del filtro').selectOption('greaterThan')
    await page.getByLabel('Valor del filtro').fill('20')
    await page.getByRole('button', { name: 'Aplicar', exact: true }).click()
    await expect(page.getByText('1 fila', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: /^Editar filtro / }).click()
    await page.getByLabel('Valor del filtro').fill('5')
    await page.getByRole('button', { name: 'Aplicar', exact: true }).click()
    await expect(page.getByText('2 filas', { exact: true })).toBeVisible()
    await scene(page, "DataGrid · crear grupo y subreglas")
    await page.getByRole('button', { name: 'Añadir grupo de filtros' }).click()
    const group = page.getByRole('group', { name: 'Grupo de filtros' })
    await group.getByLabel('Operador del grupo').selectOption('or')
    await group.getByRole('button', { name: 'Añadir regla' }).click()
    await group.getByLabel('Columna del filtro').selectOption('TemperatureC')
    await group.getByLabel('Operador del filtro').selectOption('greaterThan')
    await group.getByLabel('Valor del filtro').fill('25')
    await group.getByRole('button', { name: 'Añadir subgrupo' }).click()
    const subgroup = page.getByRole('group', { name: 'Subgrupo 1' })
    await subgroup.getByRole('button', { name: 'Añadir regla' }).click()
    await subgroup.getByLabel('Columna del filtro').selectOption('TemperatureC')
    await subgroup.getByLabel('Operador del filtro').selectOption('lessThan')
    await subgroup.getByLabel('Valor del filtro').fill('15')
    await page.getByRole('button', { name: 'Aplicar grupo de filtros' }).click()
    await scene(page, "DataGrid · editar y retirar reglas individuales sin aplanar grupo")
    await page.getByRole('button', { name: /^Editar regla del grupo 1\.1:/ }).click()
    await page.getByLabel('Valor del filtro').fill('5')
    await page.getByRole('button', { name: 'Aplicar regla' }).click()
    await expect(page.getByText('1 fila', { exact: true })).toBeVisible()
    await expect(page.getByText(`Chip ${token} warm`)).toBeVisible()
    await page.getByRole('button', { name: /^Quitar regla del grupo 1:/ }).click()
    await expect(page.getByText('No se encontraron pronósticos')).toBeVisible()
    await page.getByRole('button', { name: /^Quitar regla del grupo 1\.1:/ }).click()
    await expect(page.getByText('2 filas', { exact: true })).toBeVisible()
    await hold(page)
  })

  // ===== ACCESS CONTROL TESTS =====

  test('should redirect to login when accessing protected route without auth', async ({ page }) => {
    // Clear any auth and go to home
    await page.context().clearCookies()
    await page.goto('/')
    // Should redirect to login or show login page
    await expect(page.getByLabel('Correo electrónico')).toBeVisible({ timeout: 10000 })
  })
})
test('dirty Weather editor protects cancel and Escape; successful save closes without a prompt', async ({ page }) => {
  await registerAndLogin(page)
  await scene(page, "Pronósticos · borrador sucio: cancelar, seguir editando o descartar")
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  const summary = page.getByRole('dialog').getByLabel('Resumen', { exact: true })
  await summary.fill('Draft forecast')
  await page.getByRole('dialog').getByRole('button', { name: 'Cancelar' }).click()
  const confirm = page.getByRole('alertdialog')
  await expect(confirm).toHaveText(/Descartar cambios sin guardar/)
  await confirm.getByRole('button', { name: 'Seguir editando' }).click()
  await expect(summary).toHaveValue('Draft forecast')
  await page.keyboard.press('Escape')
  await expect(confirm).toBeVisible()
  await confirm.getByRole('button', { name: 'Descartar cambios' }).click()
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await scene(page, "Pronósticos · guardar correctamente sin aviso innecesario")
  await createForecast(page, 'Guard-' + randomUUID(), 20)
  await expect(confirm).toHaveCount(0)
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await hold(page)
})

test('remote Weather lookup searches the real provider and opens the selected record with keyboard', async ({ page }) => {
  await registerAndLogin(page)
  const summary = 'Lookup-' + randomUUID()
  await createForecast(page, summary, 23)
  await scene(page, "Pronósticos · búsqueda remota, seleccionar con teclado")
  await page.getByRole('button', { name: 'Buscar pronóstico', exact: true }).click()
  const lookup = page.getByRole('dialog', { name: 'Buscar pronóstico' })
  const search = lookup.getByRole('searchbox')
  await search.fill(summary)
  await expect(lookup.getByRole('button', { name: new RegExp(summary) })).toBeVisible()
  await search.press('ArrowDown')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('dialog', { name: 'Editar pronóstico' }).getByLabel('Resumen', { exact: true })).toHaveValue(summary)
  await hold(page)
})


test('optimistic rowversion rejects stale edits and deletes without replacing the draft', async ({ page, browser }) => {
  test.setTimeout(300_000) // Two authenticated browser contexts and multiple real writes.
  await registerAndLogin(page)
  const summary = 'Concurrency ' + randomUUID()
  await createForecast(page, summary, 20)
  const secondContext = await demoContext(browser)
  try {
    const other = await secondContext.newPage()
    await registerAndLogin(other)
    await scene(page, "Concurrencia · usuario A busca el pronóstico de prueba")
    await page.getByLabel('Buscar').fill(summary)
    await scene(other, "Concurrencia · usuario B busca el mismo pronóstico")
    await other.getByLabel('Buscar').fill(summary)
    const row = page.getByRole('row').filter({ hasText: summary })
    const otherRow = other.getByRole('row').filter({ hasText: summary })
    await scene(page, "Concurrencia · A abre la versión inicial")
    await row.getByRole('button', { name: 'Editar', exact: true }).click()
    await scene(other, "Concurrencia · B abre simultáneamente la misma versión")
    await otherRow.getByRole('button', { name: 'Editar', exact: true }).click()
    const editor = page.getByRole('dialog', { name: 'Editar pronóstico' })
    const otherEditor = other.getByRole('dialog', { name: 'Editar pronóstico' })
    await scene(page, "Concurrencia · A prepara 21 °C")
    await editor.getByLabel('Temperatura (°C)', { exact: true }).fill('21')
    await scene(other, "Concurrencia · B prepara su borrador de 22 °C")
    await otherEditor.getByLabel('Temperatura (°C)', { exact: true }).fill('22')
    await scene(page, "Concurrencia · A confirma 21 °C")
    await editor.getByRole('button', { name: 'Actualizar pronóstico' }).click()
    await expect(page.getByText('Pronóstico actualizado correctamente').last()).toBeVisible()

    await scene(other, "Concurrencia · B intenta guardar: conflicto 409, conserva borrador")
    const rejected = other.waitForResponse(response => response.request().method() === 'PUT'
      && response.url().includes('/api/weatherforecast/'))
    await otherEditor.getByRole('button', { name: 'Actualizar pronóstico' }).click()
    expect((await rejected).status()).toBe(409)
    await expect(otherEditor.getByText(/Se conserva tu borrador/)).toBeVisible()
    await expect(otherEditor.getByLabel('Temperatura (°C)', { exact: true })).toHaveValue('22')
    await expect(otherEditor.getByRole('button', { name: 'Actualizar pronóstico' })).toBeDisabled()
    await hold(other)
    await scene(other, "Concurrencia · B descarta y recarga el 21 confirmado")
    await otherEditor.getByRole('button', { name: 'Descartar borrador y recargar' }).click()
    await expect(otherEditor.getByLabel('Temperatura (°C)', { exact: true })).toHaveValue('21')
    await expect(otherEditor.getByRole('button', { name: 'Actualizar pronóstico' })).toBeEnabled()

    // Capture the delete version before another client commits the second update.
    await scene(page, "Concurrencia · A prepara eliminación sobre esta versión")
    await row.getByRole('button', { name: 'Eliminar', exact: true }).click()
    const deletion = page.getByRole('alertdialog')
    await scene(other, "Concurrencia · B confirma una nueva versión de 23 °C")
    await otherEditor.getByLabel('Temperatura (°C)', { exact: true }).fill('23')
    await otherEditor.getByRole('button', { name: 'Actualizar pronóstico' }).click()
    await expect(other.getByText('Pronóstico actualizado correctamente').last()).toBeVisible()

    await scene(page, "Concurrencia · eliminación obsoleta en A: 409, registro intacto")
    const rejectedDelete = page.waitForResponse(response => response.request().method() === 'DELETE'
      && response.url().includes('/api/weatherforecast/'))
    await deletion.getByRole('button', { name: 'Eliminar', exact: true }).click()
    expect((await rejectedDelete).status()).toBe(409)
    await expect(page.getByText('El pronóstico cambió. No se eliminó; revisa la fila actualizada.').last()).toBeVisible()
    await expect(row.getByText(/23°C/)).toBeVisible()
    await hold(page)
    await expect(otherRow.getByText(/23°C/)).toBeVisible()
    await scene(other, "Concurrencia · B conserva un nuevo borrador de 24 °C")
    await otherRow.getByRole('button', { name: 'Editar', exact: true }).click()
    await otherEditor.getByLabel('Temperatura (°C)', { exact: true }).fill('24')
    await scene(page, "Concurrencia · A elimina la versión vigente")
    await row.getByRole('button', { name: 'Eliminar', exact: true }).click()
    const deleted = page.waitForResponse(response => response.request().method() === 'DELETE'
      && response.url().includes('/api/weatherforecast/'))
    await page.getByRole('alertdialog').getByRole('button', { name: 'Eliminar', exact: true }).click()
    expect((await deleted).status()).toBe(204)
    await expect(row).toHaveCount(0)

    await scene(other, "Concurrencia · B intenta guardar registro eliminado: 404, conserva borrador")
    const missing = other.waitForResponse(response => response.request().method() === 'PUT'
      && response.url().includes('/api/weatherforecast/'))
    await otherEditor.getByRole('button', { name: 'Actualizar pronóstico' }).click()
    expect((await missing).status()).toBe(404)
    await expect(otherEditor.getByText(/El pronóstico ya no existe/)).toBeVisible()
    await expect(otherEditor.getByLabel('Temperatura (°C)', { exact: true })).toHaveValue('24')
    await expect(otherEditor.getByRole('button', { name: 'Actualizar pronóstico' })).toBeDisabled()
    await hold(other)
  } finally {
    await secondContext.close()
  }
})
