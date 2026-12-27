import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { goModule } from '../e2e/fixtures/organizationFixture'
import { randomUUID } from 'node:crypto'

test('isolates private views and preferences after automatic logout in the same SPA', async ({ page }) => {
  const privateView = `Private view ${randomUUID()}`
  const register = async () => {
    await page.getByRole('button', { name: 'Registrarse' }).click()
    await page.getByLabel('Nombre').fill('Browser')
    await page.getByLabel('Apellidos').fill('Fixture')
    await page.getByLabel('Correo electrónico').fill(`session-${randomUUID()}@example.invalid`)
    await page.getByLabel('Contraseña').fill('Browser-fixture!42')
    await page.getByRole('button', { name: 'Crear cuenta' }).click()
    await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
    await goModule(page, '/laboratory/weather')
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
  }

  await page.goto('/login')
  await page.evaluate(() => { document.documentElement.dataset.sessionProbe = 'same-document' })
  await register()
  await scene(page, "Aislamiento · guardar preferencias y vista privada de la primera cuenta")
  await page.getByLabel('Densidad').selectOption('compact')
  await page.getByRole('button', { name: 'Vistas' }).click()
  await page.getByLabel('Nombre de la nueva vista').fill(privateView)
  await page.getByRole('button', { name: 'Guardar vista' }).click()
  await expect(page.getByRole('button', { name: `Aplicar vista ${privateView}` })).toBeVisible()

  // Force the refresh threshold and simulate a rejected renewal without a navigation.
  await scene(page, "Aislamiento · simular renovación rechazada en la misma SPA")
  await page.route('**/api/auth/refresh', route => route.fulfill({ status: 401 }))
  await page.clock.setFixedTime(new Date(Date.now() + 24 * 60 * 60 * 1000))
  await page.getByLabel('Buscar').fill('Force renewal')
  await expect(page).toHaveURL(/\/login$/)
  await page.clock.setFixedTime(new Date())
  await page.unroute('**/api/auth/refresh')

  // Hold B's list response so the assertion detects an old fresh cache, rather
  // than passing only because the new response has already overwritten it.
  const gate = Promise.withResolvers<void>()
  await page.route('**/api/datatable/WeatherForecasts/views', async route => {
    if (route.request().method() === 'GET') await gate.promise
    await route.continue()
  })
  const viewsResponse = page.waitForResponse(response => response.url().endsWith('/api/datatable/WeatherForecasts/views') && response.request().method() === 'GET')
  try {
    await scene(page, "Aislamiento · segunda cuenta, sin reutilizar la vista ni preferencias privadas")
    await register()
    expect(await page.evaluate(() => document.documentElement.dataset.sessionProbe)).toBe('same-document')
    await expect(page.getByLabel('Densidad')).toHaveValue('comfortable')
    await page.getByRole('button', { name: 'Vistas' }).click()
    await expect(page.getByRole('button', { name: `Aplicar vista ${privateView}` })).toHaveCount(0)
  } finally {
    gate.resolve()
  }
  expect((await viewsResponse).ok()).toBe(true)
  await expect(page.getByRole('button', { name: `Aplicar vista ${privateView}` })).toHaveCount(0)
})
