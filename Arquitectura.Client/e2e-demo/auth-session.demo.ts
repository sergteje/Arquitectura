import { test, scene, hold } from './demo-support'
import { expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'

test('refreshes in memory and revokes only the logged-out browser session', async ({ page, request }) => {
  const api = process.env.VITE_API_URL ?? 'http://localhost:8080'
  const email = `auth-browser-${randomUUID()}@example.invalid`
  const password = randomUUID()

  // Keep the genuine signed token but simulate the browser reaching its renewal threshold.
  await page.route('**/api/auth/register', async route => {
    if (route.request().method() !== 'POST') return route.continue()
    const response = await route.fetch()
    const body = await response.json()
    await route.fulfill({ response, json: { ...body, expiresAt: '2000-01-01T00:00:00Z' } })
  })

  await page.goto('/login')
  await scene(page, "Identidad · alta y renovación real al simular umbral de expiración")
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
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()

  const stored = await page.evaluate(() => [...Object.values(localStorage), ...Object.values(sessionStorage)])
  for (const value of stored) {
    expect(value).not.toContain(browserSession.accessToken)
    expect(value).not.toContain(browserSession.refreshToken)
  }

  const other = await request.post(`${api}/api/auth/login`, { data: { email, password } })
  expect(other.ok()).toBe(true)
  const otherSession = await other.json()

  await scene(page, "Identidad · cerrar solo la sesión del navegador actual")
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
  await hold(page)
})

test('changes password from account toolbar and revokes refresh sessions', async ({ page, request }) => {
  const api = process.env.VITE_API_URL ?? 'http://localhost:8080'
  const email = `password-browser-${randomUUID()}@example.invalid`
  const current = randomUUID()
  const next = randomUUID()

  await page.goto('/login')
  await page.getByRole('button', { name: 'Registrarse' }).click()
  await page.getByLabel('Nombre').fill('Browser')
  await page.getByLabel('Apellidos').fill('Fixture')
  await page.getByLabel('Correo electrónico').fill(email)
  await page.getByLabel('Contraseña').fill(current)
  await page.getByRole('button', { name: 'Crear cuenta' }).click()
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()

  const other = await request.post(`${api}/api/auth/login`, { data: { email, password: current } })
  expect(other.status()).toBe(200)
  const session = await other.json()

  await scene(page, "Identidad · cambio de contraseña con validación")
  await page.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: 'Cambiar contraseña' })
  const fill = async (password: string, confirmation = next) => {
    await dialog.getByLabel('Contraseña actual', { exact: true }).fill(password)
    await dialog.getByLabel('Nueva contraseña', { exact: true }).fill(next)
    await dialog.getByLabel('Confirmar nueva contraseña', { exact: true }).fill(confirmation)
  }
  await fill(current, randomUUID())
  await dialog.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
  await expect(dialog.getByRole('alert')).toHaveText('Las contraseñas nuevas no coinciden.')
  await scene(page, "Identidad · distinguir confirmación y contraseña actual incorrecta")
  await fill(randomUUID())
  await dialog.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
  await expect(dialog.getByRole('alert')).toHaveText('La contraseña actual no es correcta.')
  await scene(page, "Identidad · guardar contraseña válida, revocar sesiones y volver a entrar")
  await fill(current)
  const changed = page.waitForResponse(response => response.url().endsWith('/api/auth/change-password'))
  await dialog.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
  expect((await changed).status()).toBe(204)
  await expect(page).toHaveURL(/\/login$/)

  const revoked = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: session.refreshToken } })
  expect(revoked.status()).toBe(401)
  const rejected = await request.post(`${api}/api/auth/login`, { data: { email, password: current } })
  expect(rejected.status()).toBe(401)
  await page.getByLabel('Correo electrónico').fill(email)
  await page.getByLabel('Contraseña').fill(next)
  await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
  await hold(page)
})

test('manages only own sessions from the account toolbar and revokes refresh credentials', async ({ page, request }) => {
  const api = process.env.VITE_API_URL ?? 'http://localhost:8080'
  const email = `sessions-browser-${randomUUID()}@example.invalid`
  const password = randomUUID()

  await page.goto('/login')
  await page.getByRole('button', { name: 'Registrarse' }).click()
  await page.getByLabel('Nombre').fill('Browser')
  await page.getByLabel('Apellidos').fill('Fixture')
  await page.getByLabel('Correo electrónico').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  const registered = page.waitForResponse(response => response.url().endsWith('/api/auth/register'))
  await page.getByRole('button', { name: 'Crear cuenta' }).click()
  const browserSession = await (await registered).json()
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()

  const other = await request.post(`${api}/api/auth/login`, { data: { email, password } })
  expect(other.status()).toBe(200)
  const otherSession = await other.json()

  await scene(page, "Identidad · consultar y revocar otras sesiones")
  await page.getByRole('button', { name: 'Mis sesiones', exact: true }).click()
  const dialog = page.getByRole('dialog', { name: 'Mis sesiones' })
  await expect(dialog.getByRole('listitem')).toHaveCount(2)
  await expect(dialog.getByText('Sesión actual', { exact: true })).toBeVisible()
  await dialog.getByRole('button', { name: 'Revocar otras sesiones' }).click()
  const confirmation = page.getByRole('alertdialog', { name: '¿Revocar sesiones?' })
  await confirmation.getByRole('button', { name: 'Confirmar revocación' }).click()
  await expect(dialog.getByRole('listitem')).toHaveCount(1)
  const otherRevoked = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: otherSession.refreshToken } })
  expect(otherRevoked.status()).toBe(401)

  await scene(page, "Identidad · revocar todas las sesiones y volver a iniciar sesión")
  await dialog.getByRole('button', { name: 'Revocar todas las sesiones' }).click()
  await confirmation.getByRole('button', { name: 'Confirmar revocación' }).click()
  await expect(page).toHaveURL(/\/login$/)
  const browserRevoked = await request.post(`${api}/api/auth/refresh`, { data: { refreshToken: browserSession.refreshToken } })
  expect(browserRevoked.status()).toBe(401)
  await page.getByLabel('Correo electrónico').fill(email)
  await page.getByLabel('Contraseña').fill(password)
  await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
  await hold(page)
})
