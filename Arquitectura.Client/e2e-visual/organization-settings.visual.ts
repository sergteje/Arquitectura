// Recording-only fixture copy from e2e/organization-settings.spec.ts at 7d2c44aab793509cc3ecfc33e787dfb4ef3028f5; assertions unchanged.
import { capture, captureResponsive } from './visual-support'
import { test, expect } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled, login, register, sql } from '../e2e/fixtures/organizationFixture'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('company settings and branch overrides remain scoped and import follows its company flag', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires the disposable Integration SQL service')
  test.setTimeout(120_000)
  const admin = await register()
  const tag = randomUUID().replaceAll('-', '')
  const org = (9007199254740993n + BigInt('0x' + tag.slice(0, 8)) * 4n).toString()
  const branchName = 'Branch-' + tag
  try {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations (Id,Name,IsActive) VALUES (${org},N'Settings-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships VALUES(${org},${admin.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(${org},N'Settings admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r
        CROSS JOIN (VALUES ('organizations.roles.manage'),('requests.read'),('requests.write'),('requests.notes.read'),('documents.read'),('documents.write')) c(Code)
        WHERE r.OrganizationId=${org};
      INSERT dbo.OrganizationMembershipRoles SELECT OrganizationId,${admin.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=${org};
      INSERT dbo.OrganizationBranches(OrganizationId,Name) VALUES(${org},N'${branchName}');
      INSERT dbo.OrganizationBranchMembers SELECT OrganizationId,BranchId,${admin.id} FROM dbo.OrganizationBranches WHERE OrganizationId=${org};
      COMMIT TRANSACTION;`)
    await login(page, admin)
    await page.getByRole('combobox', { name: 'Empresa', exact: true }).selectOption(org)
    await goModule(page, `/organizations/${org}/settings`)
    const panel = page.getByRole('region', { name: 'Configuración empresarial', exact: true })
    await expect(panel).toBeVisible()
    await expect(panel.getByText('Valores efectivos: importación Sí, tamaño de página 20.')).toBeVisible()
    await panel.getByLabel('Importación de solicitudes habilitada').selectOption('false')
    await panel.getByLabel('Tamaño de página predeterminado (10–100)').fill('50')
    await panel.getByRole('button', { name: 'Guardar configuración' }).click()
    await expect(panel.getByText('Valores efectivos: importación No, tamaño de página 50.')).toBeVisible(); await captureResponsive(page, "settings-effective")
    await panel.getByLabel('Ámbito de configuración').selectOption({ label: branchName })
    await expect(panel.getByText('Valores efectivos: importación No, tamaño de página 50.')).toBeVisible()
    await panel.getByLabel('Importación de solicitudes habilitada').selectOption('true')
    await panel.getByRole('button', { name: 'Guardar configuración' }).click()
    await expect(panel.getByText('Valores efectivos: importación Sí, tamaño de página 50.')).toBeVisible(); await capture(page, "settings-branch-effective")
    await goModule(page, `/organizations/${org}/imports`)
    await expect(page.getByText('Importación deshabilitada para esta empresa.')).toBeVisible(); await capture(page, "settings-disabled-import")
    await goModule(page, `/organizations/${org}/settings`)
    await panel.getByLabel('Ámbito de configuración').selectOption('')
    await panel.getByLabel('Importación de solicitudes habilitada').selectOption('true')
    await panel.getByRole('button', { name: 'Guardar configuración' }).click()
    await expect(panel.getByText('Valores efectivos: importación Sí, tamaño de página 50.')).toBeVisible()
    await goModule(page, `/organizations/${org}/imports`)
    await expect(page.getByRole('region', { name: 'Importar solicitudes de prueba', exact: true })).toBeVisible()
    await expect(page.getByText('Importación deshabilitada para esta empresa.')).toHaveCount(0)
  } finally {
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.OrganizationSettingsAudit WHERE OrganizationId=${org};
      DELETE dbo.OrganizationSettings WHERE OrganizationId=${org};
      DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=${org};
      DELETE dbo.OrganizationBranches WHERE OrganizationId=${org};
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=${org};
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=${org};
      DELETE dbo.OrganizationRoles WHERE OrganizationId=${org};
      DELETE dbo.OrganizationMemberships WHERE OrganizationId=${org};
      DELETE dbo.Organizations WHERE Id=${org};
      COMMIT TRANSACTION;`)
  }
})
