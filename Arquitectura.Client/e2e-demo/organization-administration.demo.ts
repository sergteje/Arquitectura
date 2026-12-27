import { expectResponsiveRegion } from '../e2e/fixtures/layoutAssertions'
import { expect, type Page } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled, fillSecret, login, register, sql } from '../e2e/fixtures/organizationFixture'

// Generated invitation tokens/passwords must never appear in traces, screenshots or video.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('admin roles, explicit one-time admission, scope switch, last administrator and membership revocation', async ({ page, context }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable Integration SQL service')
  test.setTimeout(900_000)
  const admin = await register()
  const recipient = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 4n).toString()
  const south = (BigInt(north) + 1n).toString()
  const readerName = 'Reader-' + tag.slice(0, 8)
  const ids = north + ',' + south
  let recipientPage: Page | undefined
  try {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations (Id,Name,IsActive) VALUES
        (${north},N'Admission North-${tag}',1),(${south},N'Admission South-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships VALUES(${north},${admin.id},1),(${south},${admin.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(${north},N'Fixture admin'),(${south},N'Fixture admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES ('organizations.members.manage'),('organizations.roles.manage'),('requests.read')) c(Code)
        WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Fixture admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId)
        SELECT OrganizationId,${admin.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      COMMIT TRANSACTION;`)
    await scene(page,'Empresas · acceso de administrador');
    await login(page, admin)
    const select = page.getByRole('combobox', { name: 'Empresa', exact: true })
    await expect(select.locator('option', { hasText: 'Admission North-' + tag })).toHaveCount(1)
    await select.selectOption(north)
    await expect(page.getByText('Identificador: ' + north)).toBeVisible()
    await goModule(page, `/organizations/${north}/admin`)
    const adminToggle = page.getByRole('button', { name: 'Administrar empresa', exact: true })
    await expect(adminToggle).toBeVisible()
    if (await adminToggle.getAttribute('aria-expanded') === 'false') await adminToggle.click()
    await scene(page,'RBAC · crear rol con permiso de lectura');
    const roles = page.getByRole('region', { name: 'Roles de empresa' })
    await roles.getByLabel('Nombre del rol').fill(readerName)
    await roles.getByRole('checkbox', { name: 'requests.read', exact: true }).check()
    await expectResponsiveRegion(page, roles)
    await expect(roles.getByLabel('Nombre del rol')).toHaveValue(readerName)
    await expect(roles.getByRole('checkbox', { name: 'requests.read', exact: true })).toBeChecked()
    await roles.getByRole('button', { name: 'Crear rol' }).click()
    await expect(roles.getByText(readerName, { exact: true })).toBeVisible()

    await scene(page,'RBAC · generar invitación de un solo uso (token oculto)');
    const invitations = page.getByRole('region', { name: 'Invitaciones de empresa' })
    await invitations.getByLabel('ID de usuario destinatario').fill(String(recipient.id))
    await invitations.getByRole('checkbox', { name: readerName, exact: true }).check()
    const issuedPromise = page.waitForResponse(response => response.request().method() === 'POST'
      && response.url().endsWith('/api/organizations/' + north + '/invitations'))
    await invitations.getByRole('button', { name: 'Emitir invitación' }).click()
    const issued = await issuedPromise
    expect(issued.status()).toBe(201)
    const receipt = await issued.json() as { token?: unknown }
    if (typeof receipt.token !== 'string' || !/^[0-9a-f]{64}$/.test(receipt.token)) throw new Error('Invalid invitation receipt')
    const token = receipt.token
    const issuedTokenInput = invitations.locator('input').and(invitations.getByLabel('Token de invitación emitido', { exact: true }))
    await expect.poll(() => issuedTokenInput.evaluateAll(nodes => nodes.length === 1
      && nodes[0] instanceof HTMLInputElement && nodes[0].type === 'password'
      && nodes[0].value.length === 64 && !nodes[0].hasAttribute('value'))).toBe(true)
    await expectResponsiveRegion(page, invitations)
    await expect.poll(() => issuedTokenInput.evaluateAll(nodes => nodes.length === 1
      && nodes[0] instanceof HTMLInputElement && nodes[0].type === 'password'
      && nodes[0].value.length === 64 && !nodes[0].hasAttribute('value'))).toBe(true)

    // A verified scope change unmounts the one-time token and all admin data.
    await scene(page,'RBAC · cambiar de empresa, sin compartir roles ni tokens');
    await select.selectOption(south)
    await expect(page.getByText('Identificador: ' + south)).toBeVisible()
    await expect.poll(() => page.getByLabel('Token de invitación emitido', { exact: true }).count()).toBe(0)
    await goModule(page, `/organizations/${south}/admin`)
    await expect(adminToggle).toBeVisible()
    if (await adminToggle.getAttribute('aria-expanded') === 'false') await adminToggle.click()
    const southRoles = page.getByRole('region', { name: 'Roles de empresa' })
    await expect(southRoles).toBeVisible()
    await expect(southRoles.getByText(readerName, { exact: true })).toHaveCount(0)

    recipientPage = await context.newPage()
    await scene(recipientPage,'RBAC · aceptar invitación desde otra cuenta');
    await login(recipientPage, recipient)
    await goModule(recipientPage, '/organizations')
    const recipientSelect = recipientPage.getByRole('combobox', { name: 'Empresa', exact: true })
    await expect(recipientPage.getByText('No tienes pertenencias activas a ninguna empresa.')).toBeVisible()
    await recipientPage.getByRole('button', { name: 'Aceptar invitación', exact: true }).click()
    await recipientPage.getByLabel('ID de empresa').fill(north)
    const receive = recipientPage.getByLabel('Token de invitación recibido', { exact: true })
    await expect.poll(() => receive.evaluateAll(nodes => nodes.length === 1
      && nodes[0] instanceof HTMLInputElement && nodes[0].type === 'password'
      && !nodes[0].hasAttribute('value'))).toBe(true)
    await fillSecret(receive, token)
    await expect.poll(() => receive.evaluateAll(nodes => nodes.length === 1
      && nodes[0] instanceof HTMLInputElement && nodes[0].value.length === 64
      && !nodes[0].hasAttribute('value'))).toBe(true)
    await recipientPage.getByRole('button', { name: 'Confirmar invitación' }).click()
    await expect(recipientPage.getByText('Invitación aceptada. Selecciona la empresa para continuar.')).toBeVisible()
    await expect(recipientSelect.locator('option', { hasText: 'Admission North-' + tag })).toHaveCount(1)
    await expect(recipientSelect).toHaveValue('')
    await recipientSelect.selectOption(north)
    await expect(recipientPage.getByText('requests.read', { exact: true })).toBeVisible()
    await expect(recipientPage.getByRole('navigation', { name: 'Menú de módulos' }).locator(`a[href="/organizations/${north}/admin"]`)).toHaveCount(0)

    await scene(page,'RBAC · impedir eliminar al último administrador y revocar miembro');
    await select.selectOption(north)
    await expect(page.getByText('Identificador: ' + north)).toBeVisible()
    await goModule(page, `/organizations/${north}/admin`)
    await expect(adminToggle).toBeVisible()
    if (await adminToggle.getAttribute('aria-expanded') === 'false') await adminToggle.click()
    const members = page.getByRole('region', { name: 'Miembros de empresa' })
    await members.getByRole('button', { name: 'Editar miembro ' + admin.id }).click()
    await members.getByLabel('Pertenencia activa').uncheck()
    await members.getByRole('button', { name: 'Guardar pertenencia' }).click()
    await expect(members.getByText('La organización debe conservar un administrador activo.')).toBeVisible()
    await members.getByRole('button', { name: 'Cancelar' }).click()
    await members.getByRole('button', { name: 'Editar miembro ' + recipient.id }).click()
    await members.getByLabel('Pertenencia activa').uncheck()
    await members.getByRole('button', { name: 'Guardar pertenencia' }).click()
    const recipientRow = members.getByRole('listitem').filter({ has: page.getByText('Usuario ' + recipient.id, { exact: true }) })
    await expect(recipientRow.getByText('Inactivo', { exact: true })).toBeVisible()

    await scene(recipientPage,'RBAC · miembro revocado; reutilizar token no funciona');
    await recipientPage.getByRole('button', { name: 'Actualizar empresas y permisos' }).click()
    await expect(recipientSelect).toHaveValue('')
    await expect(recipientPage.getByText('requests.read', { exact: true })).toHaveCount(0)
    // An already consumed token never reactivates a deactivated membership.
    await goModule(recipientPage, '/organizations')
    await recipientPage.getByRole('button', { name: 'Aceptar invitación', exact: true }).click()
    await recipientPage.getByLabel('ID de empresa').fill(north)
    await fillSecret(recipientPage.getByLabel('Token de invitación recibido', { exact: true }), token)
    await recipientPage.getByRole('button', { name: 'Confirmar invitación' }).click()
    await expect(recipientPage.getByText('La invitación no está disponible.')).toBeVisible()
    await expect(recipientSelect).toHaveValue('')
  } finally {
    await recipientPage?.close()
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.OrganizationInvitationPermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationInvitationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationInvitations WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRbacAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT TRANSACTION;`)
  }
})
