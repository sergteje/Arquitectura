import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled, login, register, sql } from '../e2e/fixtures/organizationFixture'
import { capture, recordMetric } from './visual-support'

// Disposable fixture: no failure traces/screenshots for generated accounts.
test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('visual mobile company selector fits two distinct real organization names', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable SQL service configured by Integration CI')
  test.setTimeout(90_000)
  const member = await register()
  const admin = await register()
  const tag = randomUUID().replaceAll('-', '')
  const north = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 3n).toString()
  const south = (BigInt(north) + 1n).toString()
  const restricted = (BigInt(north) + 2n).toString()
  // Common prefix makes mobile truncation a real ambiguity, with unique synthetic labels.
  const northName = 'Grupo-' + tag.slice(0, 8) + '-Sucursal Norte'
  const southName = 'Grupo-' + tag.slice(0, 8) + '-Sucursal Sur'
  const restrictedName = 'Restricted-' + tag
  const ids = `${north},${south},${restricted}`
  const select = page.getByRole('combobox', { name: 'Empresa', exact: true })
  const refresh = page.getByRole('button', { name: 'Actualizar empresas y permisos' })
  await login(page, member)
  await goModule(page, '/organizations')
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
    const proofs: unknown[] = []
    await page.setViewportSize({ width: 390, height: 844 })
    const expectReadableCompany = async (name: string) => {
      await expect(select.locator('option:checked')).toHaveText(name)
      // Native select reserves room for the arrow. Verify the selected label really fits,
      // not merely that the value exists in the DOM or that horizontal overflow is hidden.
      await expect.poll(() => select.evaluate(element => {
        const control = element as HTMLSelectElement
        const style = getComputedStyle(control)
        const canvas = document.createElement('canvas')
        const ctx = canvas.getContext('2d')
        if (!ctx) return false
        ctx.font = [style.fontWeight, style.fontSize, style.fontFamily].join(' ')
        const usableWidth = control.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - 24
        return ctx.measureText(control.selectedOptions[0].textContent ?? '').width <= usableWidth
      })).toBe(true)
      await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
      const [selectBox, refreshBox] = await Promise.all([select.boundingBox(), refresh.boundingBox()])
      expect(selectBox).not.toBeNull()
      expect(refreshBox).not.toBeNull()
      if (!selectBox || !refreshBox) throw new Error('Missing company controls')
      expect(selectBox.width).toBeGreaterThanOrEqual(300)
      expect(refreshBox.y).toBeGreaterThanOrEqual(selectBox.y + selectBox.height)
      const measurement = await select.evaluate(element => {
        const control = element as HTMLSelectElement
        const style = getComputedStyle(control)
        const ctx = document.createElement('canvas').getContext('2d')
        if (!ctx) throw new Error('Canvas metrics missing')
        ctx.font = [style.fontWeight, style.fontSize, style.fontFamily].join(' ')
        return { usableWidth: control.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight) - 24,
          textWidth: ctx.measureText(control.selectedOptions[0].textContent ?? '').width }
      })
      const docOverflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
      proofs.push({ ...measurement, width: selectBox.width, refreshBelow: refreshBox.y >= selectBox.y + selectBox.height, docOverflow })
    }
    await select.selectOption(north)
    await expect(page.getByText('Identificador: ' + north)).toBeVisible()
    await expect(page.getByText('requests.read', { exact: true })).toBeVisible()
    await expectReadableCompany(northName)
    await select.focus()
    await page.keyboard.press('Tab')
    await expect(refresh).toBeFocused()
    await page.keyboard.press('Shift+Tab')
    await expect(select).toBeFocused()
    await select.selectOption(south)
    await expect(page.getByText('Identificador: ' + south)).toBeVisible()
    await expect(page.getByText('documents.read', { exact: true })).toBeVisible()
    await expect(page.getByText('requests.read', { exact: true })).toHaveCount(0)
    await expectReadableCompany(southName)
    await refresh.click()
    await expect(select).toHaveValue(south)
    await expect(page.getByText('Identificador: ' + south)).toBeVisible()
    await expectReadableCompany(southName)
    await capture(page, 'shell-company-selector-mobile')
    recordMetric('company-selector-geometry', proofs)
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
