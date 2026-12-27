import { expect, type Locator, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { execFileSync } from 'node:child_process'

// Shared disposable CI-only organization fixture. Callers must disable trace/screenshot/video.
export const fixtureEnabled = process.env.RUN_ORG_BROWSER_INTEGRATION === '1'

export interface OrganizationFixtureAccount {
  id: number
  email: string
  password: string
}

export async function register(): Promise<OrganizationFixtureAccount> {
  const email = `org-browser-${randomUUID()}@example.invalid`
  const password = `Fixture-${randomUUID()}!7a`
  const response = await fetch('http://localhost:8080/api/auth/register', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password, firstName: 'Organization', lastName: 'Fixture' }),
  })
  if (!response.ok) throw new Error('Disposable browser account registration failed: ' + response.status)
  const data = await response.json() as { user?: { id?: number } }
  const id = data.user?.id
  if (id === undefined || !Number.isSafeInteger(id) || id <= 0 || id > 2147483647) throw new Error('Invalid fixture user ID')
  return { id, email, password }
}

export async function fillSecret(locator: Locator, secret: string) {
  // Playwright failures can include action arguments; do not retain credentials or invitation tokens.
  try { await locator.fill(secret) } catch { throw new Error('Could not fill masked fixture secret') }
}

export async function login(page: Page, account: OrganizationFixtureAccount) {
  await page.goto('/login')
  await page.getByLabel('Correo electrónico').fill(account.email)
  await fillSecret(page.getByLabel('Contraseña'), account.password)
  await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
}

export function sql(command: string) {
  const container = process.env.CI_SQL_CONTAINER
  const password = process.env.ConnectionStrings__DefaultConnection?.match(/(?:^|;)Password=([^;]+)/i)?.[1]
  if (!fixtureEnabled || process.env.CI !== 'true' || process.env.VITE_API_URL !== 'http://localhost:8080'
    || !container || !/^[0-9a-f]{12,64}$/.test(container) || !password) {
    throw new Error('Organization fixture requires the disposable Integration SQL service')
  }
  // SQLCMDPASSWORD inherited only for docker exec; never put the password in arguments or output.
  execFileSync('docker', ['exec', '-e', 'SQLCMDPASSWORD', container, '/opt/mssql-tools18/bin/sqlcmd',
    '-S', 'localhost', '-U', 'sa', '-C', '-d', 'Arquitectura', '-b', '-r1', '-Q', command],
  { env: { ...process.env, SQLCMDPASSWORD: password }, stdio: ['ignore', 'pipe', 'pipe'], timeout: 15_000 })
}

// Exercise real SPA navigation, preserving authentication and the route leave guard.
// Scoped paths use exact decimal BIGINT strings supplied by each disposable fixture.
export async function goModule(page: Page, path: string) {
  const menu = page.getByRole('navigation', { name: /^(Menú de módulos|Module navigation|Module menu)$/ })
  const link = menu.locator(`a[href="${path}"]`).first()
  await expect(link).toBeVisible()
  await link.click()
  await expect(page).toHaveURL(url => url.pathname === path && !url.search)
  await expect(link).toHaveAttribute('aria-current', 'page')
}
