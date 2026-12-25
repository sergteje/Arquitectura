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
  await page.getByRole('button', { name: 'Register' }).click()
  await page.getByLabel('First Name').fill('Browser')
  await page.getByLabel('Last Name').fill('Fixture')
  await page.getByLabel('Email').fill(email)
  await page.getByLabel('Password').fill(password)
  const refreshed = page.waitForResponse(response => response.url().endsWith('/api/auth/refresh') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Create Account' }).click()
  const refreshResponse = await refreshed
  expect(refreshResponse.ok()).toBe(true)
  const browserSession = await refreshResponse.json()
  await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()

  const stored = await page.evaluate(() => [...Object.values(localStorage), ...Object.values(sessionStorage)])
  for (const value of stored) {
    expect(value).not.toContain(browserSession.accessToken)
    expect(value).not.toContain(browserSession.refreshToken)
  }

  const other = await request.post(`${api}/api/auth/login`, { data: { email, password } })
  expect(other.ok()).toBe(true)
  const otherSession = await other.json()

  const loggedOut = page.waitForResponse(response => response.url().endsWith('/api/auth/logout') && response.request().method() === 'POST')
  await page.getByRole('button', { name: 'Logout', exact: true }).click()
  expect((await loggedOut).status()).toBe(204)
  await expect(page).toHaveURL(/\/login$/)

  const revoked = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: browserSession.refreshToken } })
  expect(revoked.status()).toBe(401)
  const independent = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: otherSession.refreshToken } })
  expect(independent.ok()).toBe(true)
  await page.reload()
  await expect(page.getByLabel('Email')).toBeVisible()
})

test('isolates private views and preferences after automatic logout in the same SPA', async ({ page }) => {
  const privateView = `Private view ${randomUUID()}`
  const register = async () => {
    await page.getByRole('button', { name: 'Register' }).click()
    await page.getByLabel('First Name').fill('Browser')
    await page.getByLabel('Last Name').fill('Fixture')
    await page.getByLabel('Email').fill(`session-${randomUUID()}@example.invalid`)
    await page.getByLabel('Password').fill('Browser-fixture!42')
    await page.getByRole('button', { name: 'Create Account' }).click()
    await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
  }

  await page.goto('/login')
  await page.evaluate(() => { document.documentElement.dataset.sessionProbe = 'same-document' })
  await register()
  await page.getByLabel('Density').selectOption('compact')
  await page.getByRole('button', { name: 'Views' }).click()
  await page.getByLabel('New view name').fill(privateView)
  await page.getByRole('button', { name: 'Save view' }).click()
  await expect(page.getByRole('button', { name: `Apply view ${privateView}` })).toBeVisible()

  // Force the refresh threshold and simulate a rejected renewal without a navigation.
  await page.route('**/api/auth/refresh', route => route.fulfill({ status: 401 }))
  await page.clock.setFixedTime(new Date(Date.now() + 24 * 60 * 60 * 1000))
  await page.getByLabel('Search').fill('Force renewal')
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
    await register()
    expect(await page.evaluate(() => document.documentElement.dataset.sessionProbe)).toBe('same-document')
    await expect(page.getByLabel('Density')).toHaveValue('comfortable')
    await page.getByRole('button', { name: 'Views' }).click()
    await expect(page.getByRole('button', { name: `Apply view ${privateView}` })).toHaveCount(0)
  } finally {
    gate.resolve()
  }
  expect((await viewsResponse).ok()).toBe(true)
  await expect(page.getByRole('button', { name: `Apply view ${privateView}` })).toHaveCount(0)
})
