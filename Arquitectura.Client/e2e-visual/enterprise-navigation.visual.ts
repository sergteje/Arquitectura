// Recording-only fixture copy from e2e/enterprise-navigation.spec.ts at 7d2c44aab793509cc3ecfc33e787dfb4ef3028f5; assertions unchanged.
import { capture, captureResponsive } from './visual-support'
import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { fixtureEnabled, fillSecret, goModule, login, register, sql } from '../e2e/fixtures/organizationFixture'

// Real synthetic account/scope fixture. Never include credentials in failure artifacts.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

const requestRegion = 'Solicitudes de laboratorio'
const forbidden = 'No tienes permiso para esta acción en la empresa.'

test('route navigation preserves dirty Back guard and rejects unverified scopes before module requests', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable Integration SQL service')
  test.setTimeout(120_000)
  const actor = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 3n).toString()
  const south = (BigInt(north) + 1n).toString()
  const nonmember = (BigInt(north) + 2n).toString()
  const ids = `${north},${south},${nonmember}`
  const requests: string[] = []
  // Inspect URL paths only, no headers/bodies/authentication material.
  page.on('request', request => requests.push(new URL(request.url()).pathname))
  const moduleRequests = (org: string) => requests.filter(path =>
    path.startsWith(`/api/organizations/${org}/datatable/`) ||
    path.startsWith(`/api/organizations/${org}/lab-requests`))

  try {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations (Id,Name,IsActive) VALUES
        (${north},N'Route North-${tag}',1),(${south},N'Route South-${tag}',1),(${nonmember},N'Route Restricted-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships VALUES(${north},${actor.id},1),(${south},${actor.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(${north},N'Route writer'),(${south},N'Route other');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES('requests.read'),('requests.write'),('requests.notes.read')) c(Code)
        WHERE r.OrganizationId=${north} AND r.Name=N'Route writer';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT OrganizationId,RoleId,'documents.read' FROM dbo.OrganizationRoles WHERE OrganizationId=${south};
      INSERT dbo.OrganizationMembershipRoles SELECT OrganizationId,${actor.id},RoleId FROM dbo.OrganizationRoles
        WHERE OrganizationId IN (${north},${south});
      COMMIT;`)
    await login(page, actor)
    const selector = page.getByRole('combobox', { name: 'Empresa', exact: true })
    await expect(selector.locator(`option[value="${north}"]`)).toHaveCount(1)
    await expect(selector).toHaveValue('')
    await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
    await expect(page.getByRole('region', { name: requestRegion, exact: true })).toHaveCount(0)
    expect(moduleRequests(north)).toHaveLength(0)
    expect(requests.some(path => path.startsWith('/api/datatable/WeatherForecasts'))).toBe(false); await captureResponsive(page, "shell-home")

    await selector.selectOption(north)
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${north}`)
    await goModule(page, `/organizations/${north}/requests`)
    const grid = page.getByRole('region', { name: requestRegion, exact: true })
    await expect(grid).toBeVisible(); await capture(page, "shell-scoped-requests")
    // UI01 keeps effective permissions disclosed on demand rather than always
    // expanded. Same real scope and permissions as BEFORE, now accessible.
    const verified = page.getByRole('region', { name: 'Contexto de empresa verificado' })
    await expect(verified.getByText('Identificador: ' + north)).toBeVisible()
    const disclosure = verified.locator('summary')
    await expect(disclosure).toHaveText('Permisos efectivos (3)')
    await expect(verified.getByText('requests.read', { exact: true })).not.toBeVisible()
    await disclosure.click()
    await expect(verified.getByText('requests.read', { exact: true })).toBeVisible()
    await capture(page, "shell-permission-disclosure")
    await disclosure.click()
    await page.getByRole('button', { name: 'Nueva solicitud', exact: true }).click()
    const editor = page.getByRole('dialog', { name: 'Nueva solicitud', exact: true })
    await editor.getByLabel('Asunto').fill('Route draft ' + tag)
    // Browser Back is real history navigation, not another application link click.
    await page.evaluate(() => window.history.back())
    const guard = page.getByRole('alertdialog')
    await expect(guard).toBeVisible(); await captureResponsive(page, "shell-dirty-back")
    await guard.getByRole('button', { name: 'Seguir editando', exact: true }).click()
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${north}/requests`)
    await expect(editor.getByLabel('Asunto')).toHaveValue('Route draft ' + tag)
    await page.evaluate(() => window.history.back())
    await expect(guard).toBeVisible()
    await guard.getByRole('button', { name: 'Descartar cambios', exact: true }).click()
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${north}`)
    await expect(editor).toHaveCount(0)

    await goModule(page, `/organizations/${north}/requests`)
    await selector.selectOption(south)
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${south}/requests`)
    await expect(page.getByRole('alert').filter({ hasText: forbidden })).toBeVisible()
    await expect(grid).toHaveCount(0)
    expect(moduleRequests(south)).toHaveLength(0); await captureResponsive(page, "shell-scope-forbidden")
    await expect(page.getByRole('navigation', { name: 'Menú de módulos' })
      .locator(`a[href="/organizations/${south}/requests"]`)).toHaveCount(0)

    // Direct same-document URL navigation must still check membership rather than trust the pathname.
    // The full page reload case below independently verifies that in-memory auth is never persisted.
    await page.evaluate(path => {
      const current = window.history.state
      const next = { ...current, idx: (current?.idx ?? 0) + 1, key: 'direct-scope-probe', usr: null }
      window.history.pushState(next, '', path)
      window.dispatchEvent(new PopStateEvent('popstate', { state: next }))
    }, `/organizations/${nonmember}/requests`)
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${nonmember}/requests`)
    await expect(page.getByRole('alert').filter({ hasText: forbidden })).toBeVisible()
    await expect(grid).toHaveCount(0)
    expect(moduleRequests(nonmember)).toHaveLength(0)
    expect(requests).not.toContain(`/api/organizations/${nonmember}/context`)

    await page.reload()
    await expect(page).toHaveURL(/\/login$/)
    await page.getByLabel('Correo electrónico').fill(actor.email)
    await fillSecret(page.getByLabel('Contraseña'), actor.password)
    await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
    // One-time initial URL intent is restored and revalidated, never admitted from the URL itself.
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${nonmember}/requests`)
    await expect(page.getByRole('alert').filter({ hasText: forbidden })).toBeVisible()
    await expect(grid).toHaveCount(0)
    expect(moduleRequests(nonmember)).toHaveLength(0)

    await selector.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    await expect(grid).toBeVisible()
    await page.reload()
    await expect(page).toHaveURL(/\/login$/)
    await page.getByLabel('Correo electrónico').fill(actor.email)
    await fillSecret(page.getByLabel('Contraseña'), actor.password)
    await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
    await expect(page).toHaveURL(url => url.pathname === `/organizations/${north}/requests`)
    await expect(grid).toBeVisible()
    // Explicit logout must not retain an earlier account's route or scope.
    await page.getByRole('button', { name: 'Cerrar sesión', exact: true }).click()
    await expect(page).toHaveURL(/\/login$/)
    await page.getByLabel('Correo electrónico').fill(actor.email)
    await fillSecret(page.getByLabel('Contraseña'), actor.password)
    await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
    await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
    await expect(page).toHaveURL(url => url.pathname === '/')
    await expect(selector).toHaveValue('')
    await expect(grid).toHaveCount(0)

    // Desktop sidebar starts expanded and supports keyboard collapse/expand, without changing route.
    const desktopExpanded = page.getByRole('button', { name: 'Contraer menú', exact: true })
    const desktopCollapsed = page.getByRole('button', { name: 'Expandir menú', exact: true })
    const desktopNav = page.getByRole('navigation', { name: 'Menú de módulos' })
    await expect(desktopExpanded).toHaveAttribute('aria-expanded', 'true')
    await expect(desktopNav).toBeVisible()
    await desktopExpanded.click()
    await expect(desktopCollapsed).toHaveAttribute('aria-expanded', 'false')
    // UI01 intentionally leaves an accessible icon rail when collapsed;
    // verify its actual navigability instead of obsolete hidden-nav behavior.
    await expect(desktopNav).toBeVisible()
    const railWeather = desktopNav.getByRole('link', { name: 'Pronósticos del tiempo', exact: true })
    await expect(railWeather).toHaveAttribute('title', 'Pronósticos del tiempo')
    await expect(railWeather).toBeVisible()
    await railWeather.click()
    await expect(page).toHaveURL(url => url.pathname === '/laboratory/weather')
    await expect(railWeather).toHaveAttribute('aria-current', 'page')
    await expect(desktopCollapsed).toHaveAttribute('aria-expanded', 'false')
    await desktopNav.getByRole('link', { name: 'Inicio', exact: true }).click()
    await expect(page).toHaveURL(url => url.pathname === '/')
    await desktopCollapsed.press('Enter')
    await expect(desktopExpanded).toHaveAttribute('aria-expanded', 'true')
    const homeLink = desktopNav.locator('a[href="/"]').first()
    await homeLink.focus()
    await homeLink.press('Escape')
    await expect(desktopCollapsed).toHaveAttribute('aria-expanded', 'false')
    await expect(desktopCollapsed).toBeFocused(); await capture(page, "shell-desktop-rail")
    await desktopCollapsed.press('Enter')
    await expect(desktopExpanded).toHaveAttribute('aria-expanded', 'true')
    await expect(desktopNav).toBeVisible()

    // Mobile menu supports keyboard opening, Escape, and returns focus to its trigger.
    await page.setViewportSize({ width: 390, height: 844 })
    await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
    const account = page.getByRole('button', { name: 'Menú de cuenta', exact: true })
    await account.click()
    await expect(account).toHaveAttribute('aria-expanded', 'true')
    await expect(page.getByRole('button', { name: 'Mis sesiones', exact: true })).toBeVisible()
    await capture(page, "shell-account-menu")
    await page.keyboard.press('Escape')
    await expect(account).toHaveAttribute('aria-expanded', 'false')
    await expect(account).toBeFocused()
    const toggle = page.getByRole('button', { name: 'Módulos', exact: true })
    await expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await toggle.focus()
    await toggle.press('Enter')
    await expect(toggle).toHaveAttribute('aria-expanded', 'true')
    const menu = page.getByRole('navigation', { name: 'Menú de módulos' })
    const weatherLink = menu.locator('a[href="/laboratory/weather"]').first()
    await expect(weatherLink).toBeVisible(); await capture(page, "shell-mobile-open")
    await weatherLink.focus()
    await weatherLink.press('Escape')
    await expect(toggle).toHaveAttribute('aria-expanded', 'false')
    await expect(toggle).toBeFocused(); await capture(page, "shell-mobile-focus-return")
    await toggle.click()
    await weatherLink.click()
    await expect(page).toHaveURL(url => url.pathname === '/laboratory/weather')
    await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
    await expect(grid).toHaveCount(0)
  } finally {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT;`)
  }
})
