import { test, expect, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { execFileSync } from 'node:child_process'

// Disposable CI-only SQL fixture. No application admission endpoint or static account credentials.
// Disable failure traces/screenshots for this test so generated credentials cannot enter artifacts.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

const fixtureEnabled = process.env.RUN_ORG_BROWSER_INTEGRATION === '1'

interface Account {
  id: number
  email: string
  password: string
}

async function register(): Promise<Account> {
  const email = `org-browser-${randomUUID()}@example.invalid`
  const password = `Fixture-${randomUUID()}!7a`
  const res = await fetch('http://localhost:8080/api/auth/register', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ email, password, firstName: 'Organization', lastName: 'Fixture' }),
  })
  if (!res.ok) throw new Error('Disposable browser account registration failed: ' + res.status)
  const data = await res.json() as { user?: { id?: number } }
  const id = data.user?.id
  if (!Number.isSafeInteger(id) || id === undefined || id <= 0 || id > 2147483647) throw new Error('Invalid fixture user ID')
  return { id, email, password }
}

async function login(page: Page, account: Account) {
  await page.goto('/login')
  await page.getByLabel('Correo electrónico').fill(account.email)
  await page.getByLabel('Contraseña').fill(account.password)
  await page.locator('form').getByRole('button', { name: 'Iniciar sesión' }).click()
  await expect(page.getByRole('heading', { name: 'Pronósticos del tiempo' })).toBeVisible()
}

function sql(command: string) {
  const container = process.env.CI_SQL_CONTAINER
  const password = process.env.ConnectionStrings__DefaultConnection?.match(/(?:^|;)Password=([^;]+)/i)?.[1]
  if (!fixtureEnabled || process.env.CI !== 'true' || process.env.VITE_API_URL !== 'http://localhost:8080'
    || !container || !/^[0-9a-f]{12,64}$/.test(container) || !password) {
    throw new Error('Organization fixture requires the disposable Integration SQL service')
  }
  // SQLCMDPASSWORD is inherited via docker exec; never put the password in arguments or output.
  execFileSync('docker', ['exec', '-e', 'SQLCMDPASSWORD', container, '/opt/mssql-tools18/bin/sqlcmd',
    '-S', 'localhost', '-U', 'sa', '-C', '-d', 'Arquitectura', '-b', '-r1', '-Q', command], {
    env: { ...process.env, SQLCMDPASSWORD: password },
    stdio: ['ignore', 'pipe', 'pipe'],
    timeout: 15_000,
  })
}

test('explicit organization selection verifies real BIGINT context and isolates tabs, grants and revocation', async ({ page, context }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable SQL service configured by Integration CI')
  test.setTimeout(90_000)
  const member = await register()
  const admin = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 3n).toString()
  const south = (BigInt(north) + 1n).toString()
  const restricted = (BigInt(north) + 2n).toString()
  const northName = 'North-' + tag
  const southName = 'South-' + tag
  const restrictedName = 'Restricted-' + tag
  const ids = `${north},${south},${restricted}`
  const select = page.getByRole('combobox', { name: 'Empresa', exact: true })
  const refresh = page.getByRole('button', { name: 'Actualizar empresas y permisos' })
  await login(page, member)
  await expect(page.getByText('No tienes pertenencias activas a ninguna empresa.')).toBeVisible()
  await expect(select).toHaveValue('')
  try {
    // All interpolated values are generated decimal integers or hexadecimal fixture names.
    // The independent admin holds both manage grants in every organization.
    sql(`
      SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations (Id,Name,IsActive) VALUES
        (${north},N'${northName}',1),(${south},N'${southName}',1),(${restricted},N'${restrictedName}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships (OrganizationId,UserId,IsActive) VALUES
        (${north},${member.id},1),(${south},${member.id},1),
        (${north},${admin.id},1),(${south},${admin.id},1),(${restricted},${admin.id},1);
      INSERT dbo.OrganizationRoles (OrganizationId,Name) VALUES
        (${north},N'Browser member'),(${south},N'Browser member'),
        (${north},N'Fixture admin'),(${south},N'Fixture admin'),(${restricted},N'Fixture admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT OrganizationId,RoleId,CASE WHEN OrganizationId=${north} THEN 'requests.read' ELSE 'documents.read' END
        FROM dbo.OrganizationRoles WHERE OrganizationId IN (${north},${south}) AND Name=N'Browser member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES ('organizations.members.manage'),('organizations.roles.manage')) c(Code)
        WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Fixture admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId)
        SELECT OrganizationId,CASE WHEN Name=N'Fixture admin' THEN ${admin.id} ELSE ${member.id} END,RoleId
        FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      IF dbo.fn_OrganizationHasAdministrator(${north})=0 OR dbo.fn_OrganizationHasAdministrator(${south})=0
        OR dbo.fn_OrganizationHasAdministrator(${restricted})=0 THROW 51000, 'Fixture lacks active administrator', 1;
      COMMIT TRANSACTION;
    `)
    await refresh.click()
    await expect(select.locator('option', { hasText: northName })).toHaveCount(1)
    await expect(select.locator('option', { hasText: southName })).toHaveCount(1)
    await expect(select.locator('option', { hasText: restrictedName })).toHaveCount(0)
    await expect(select).toHaveValue('')
    await select.selectOption(north)
    await expect(page.getByText('Identificador: ' + north)).toBeVisible()
    await expect(page.getByText('requests.read', { exact: true })).toBeVisible()
    await select.selectOption(south)
    await expect(page.getByText('Identificador: ' + south)).toBeVisible()
    await expect(page.getByText('documents.read', { exact: true })).toBeVisible()
    await expect(page.getByText('requests.read', { exact: true })).toHaveCount(0)
    await expect(page.getByText(/Referencia global: los pronósticos no pertenecen/)).toBeVisible()

    // Same browser context, new tab and independent memory-only authentication.
    const other = await context.newPage()
    try {
      await login(other, admin)
      const otherSelect = other.getByRole('combobox', { name: 'Empresa', exact: true })
      await expect(otherSelect.locator('option', { hasText: restrictedName })).toHaveCount(1)
      await expect(otherSelect).toHaveValue('')
      await otherSelect.selectOption(restricted)
      await expect(other.getByText('organizations.roles.manage', { exact: true })).toBeVisible()
      await expect(other.getByText('documents.read', { exact: true })).toHaveCount(0)
      await expect(select).toHaveValue(south)
      await expect(page.getByText('organizations.roles.manage', { exact: true })).toHaveCount(0)
    } finally { await other.close() }

    // Revocation occurs server-side while the original browser session remains authenticated.
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=${south} AND UserId=${member.id};
      UPDATE dbo.OrganizationMemberships SET IsActive=0 WHERE OrganizationId=${south} AND UserId=${member.id};
      COMMIT TRANSACTION;`)
    await refresh.click()
    await expect(page.getByText(/El contexto no está disponible/)).toBeVisible()
    await expect(page.getByText('documents.read', { exact: true })).toHaveCount(0)
    await expect(select).toHaveValue('')
    await expect(select.locator('option', { hasText: southName })).toHaveCount(0)
    await select.selectOption(north)
    await expect(page.getByText('requests.read', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Cerrar sesión', exact: true }).click()
    await expect(page).toHaveURL(/\/login$/)
    await login(page, member)
    await expect(select.locator('option', { hasText: northName })).toHaveCount(1)
    await expect(select).toHaveValue('')
    await expect(page.getByText('Contexto de empresa verificado')).toHaveCount(0)
  } finally {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT TRANSACTION;`)
  }
})
