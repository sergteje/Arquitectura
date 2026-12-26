import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'

test('refreshes in memory and revokes only the logged-out browser session', async ({ page, request }) => {
  const api = process.env.VITE_API_URL ?? 'http://localhost:8080'
  const email = `auth-browser-${randomUUID()}@example.invalid`
  const password = 'Browser-fixture!42'

  // Keep the genuine signed token but simulate the browser reaching its renewal threshold.
  await page.route('**/api/auth/register', async route => {
    if (route.request().method() !== 'POST') return route.continue()
    const response = await route.fetch()
    const body = await response.json()
    await route.fulfill({ response, json: { ...body, expiresAt: '2000-01-01T00:00:00Z' } })
  })

  await page.goto('/login')
  await page.getByRole('button', { name: 'Registrarse' }).click()
  await page.getByLabel('Nombre').fill('Browser')
  await page.getByLabel('Apellidos').fill('Fixture')
  await page.getByLabel('Correo electrónico').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  const refreshed = page.waitForResponse(response => response.url().endsWith('/api/auth/refresh') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Crear cuenta' }).click()
  const refreshResponse = await refreshed
  expect(refreshResponse.ok()).toBe(true)
  const browserSession = await refreshResponse.json()
  await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()

  const stored = await page.evaluate(() => [...Object.values(localStorage), ...Object.values(sessionStorage)])
  for (const value of stored) {
    expect(value).not.toContain(browserSession.accessToken)
    expect(value).not.toContain(browserSession.refreshToken)
  }

  const other = await request.post(`${api}/api/auth/login`, { data: { email, password } })
  expect(other.ok()).toBe(true)
  const otherSession = await other.json()

  const loggedOut = page.waitForResponse(response => response.url().endsWith('/api/auth/logout') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Cerrar sesión', exact: true }).click()
  expect((await loggedOut).status()).toBe(204)
  await expect(page).toHaveURL(/\/login$/)

  const revoked = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: browserSession.refreshToken } })
  expect(revoked.status()).toBe(401)
  const independent = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: otherSession.refreshToken } })
  expect(independent.ok()).toBe(true)
  await page.reload()
  await expect(page.getByLabel('Correo electrónico')).toBeVisible()
})
