import { expectResponsiveRegion } from '../e2e/fixtures/layoutAssertions'
import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { goModule, fixtureEnabled,login,register,sql } from '../e2e/fixtures/organizationFixture'
test.use({ trace:'off',screenshot:'off',video:'off' })
test('work context creates branch and fiscal calendar and assigns a draft',async({page})=>{
  test.skip(!fixtureEnabled,'Requires disposable Integration SQL service')
  test.setTimeout(900_000)
  const actor=await register()
  const tag=randomUUID().replaceAll('-','')
  const org=(9007199254740993n+BigInt('0x'+tag.slice(0,8))*3n).toString()
  const name='Work-'+tag
  try{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES(${org},N'${name}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships VALUES(${org},${actor.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(${org},N'Work admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
        SELECT OrganizationId,RoleId,c.Code FROM dbo.OrganizationRoles
        CROSS JOIN (VALUES('organizations.roles.manage'),('organizations.members.manage'),('requests.read'),('requests.write'),('requests.notes.read')) c(Code)
        WHERE OrganizationId=${org};
      INSERT dbo.OrganizationMembershipRoles SELECT OrganizationId,${actor.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=${org};
      INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc)
        VALUES(${org},N'Documento de prueba','draft',${actor.id},${actor.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) VALUES(${org},CONVERT(BIGINT,SCOPE_IDENTITY()),1,N'Línea de prueba');
      COMMIT;`)
    await login(page,actor)
    await page.getByRole('combobox',{name:'Empresa',exact:true}).selectOption(org)
    await goModule(page, `/organizations/${org}/work-context`)
    await scene(page,"04 · Contexto: abrir ámbito de trabajo");
    const contextToggle = page.getByRole('button',{name:'Contexto de trabajo',exact:true})
    await expect(contextToggle).toBeVisible()
    if (await contextToggle.getAttribute('aria-expanded') === 'false') await contextToggle.click()
    await page.getByText('Administrar contexto',{exact:true}).click()
    const field=page.getByLabel('Nombre',{exact:true})
    await scene(page,"04 · Crear delegación y centro");
    await field.fill('Madrid')
    await page.getByRole('button',{name:'Crear delegación'}).click()
    await expect(page.getByRole('combobox',{name:'Delegación administrativa'}).locator('option',{hasText:'Madrid'})).toHaveCount(1)
    await page.getByRole('combobox',{name:'Delegación administrativa'}).selectOption({label:'Madrid'})
    await field.fill('Centro')
    await page.getByRole('button',{name:'Crear centro'}).click()
    await scene(page,"04 · Ejercicio fiscal y período");
    await field.fill('2027')
    await page.getByLabel('Desde',{exact:true}).fill('2027-01-01')
    await page.getByLabel('Hasta',{exact:true}).fill('2027-12-31')
    await page.getByRole('button',{name:'Crear ejercicio'}).click()
    await expect(page.getByRole('combobox',{name:'Ejercicio administrativo'}).locator('option',{hasText:'2027'})).toHaveCount(1)
    await page.getByRole('combobox',{name:'Ejercicio administrativo'}).selectOption({label:'2027'})
    await field.fill('Enero')
    await page.getByLabel('Hasta',{exact:true}).fill('2027-01-31')
    await page.getByRole('button',{name:'Crear período'}).click()
    await expect(page.getByRole('combobox',{name:'Período administrativo'}).locator('option',{hasText:'Enero'})).toHaveCount(1)
    await scene(page,"04 · Seleccionar delegación, centro, ejercicio y fecha documental");
    await page.getByRole('combobox',{name:'Delegación',exact:true}).selectOption({label:'Madrid'})
    await page.getByRole('combobox',{name:'Centro',exact:true}).selectOption({label:'Centro'})
    await page.getByRole('combobox',{name:'Ejercicio',exact:true}).selectOption({label:'2027'})
    await page.getByRole('combobox',{name:'Período',exact:true}).selectOption({label:'Enero'})
    await page.getByLabel('Fecha documental').fill('2027-01-03')
    await expect(page.getByText('Contexto operativo válido')).toBeVisible()
    const selectedBeforeResize = await Promise.all(['Delegación','Centro','Ejercicio','Período'].map(name =>
      page.getByRole('combobox',{name,exact:true}).inputValue()))
    await expectResponsiveRegion(page, contextToggle.locator('..'))
    expect(await Promise.all(['Delegación','Centro','Ejercicio','Período'].map(name =>
      page.getByRole('combobox',{name,exact:true}).inputValue()))).toEqual(selectedBeforeResize)
    await expect(page.getByLabel('Fecha documental')).toHaveValue('2027-01-03')
    await page.getByRole('combobox',{name:'Borrador',exact:true}).selectOption({label:'Documento de prueba'})
    await scene(page,"04 · Asignar contexto a solicitud");
    await page.getByRole('button',{name:'Asignar contexto al borrador'}).click()
    await expect(page.getByText(/Solicitud con contexto #/)).toContainText('Madrid / Centro')
    await page.getByRole('combobox',{name:'Período administrativo'}).selectOption({label:'Enero'})
    await scene(page,"04 · Cerrar período y comprobar bloqueo del documento");
    await page.getByRole('button',{name:'Cerrar período'}).click()
    await expect(page.getByText('Seleccione un contexto operativo abierto completo')).toBeVisible()
    await scene(page,"04 · Reapertura autorizada del período");
    await page.getByRole('button',{name:'Reabrir período'}).click()
    await expect(page.getByText('Contexto operativo válido')).toBeVisible()
  } finally{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.OrganizationWorkContextAudit WHERE OrganizationId=${org};
      DELETE dbo.LabRequestWorkContexts WHERE OrganizationId=${org};
      DELETE dbo.LabRequestLines WHERE OrganizationId=${org};
      DELETE dbo.LabRequests WHERE OrganizationId=${org};
      DELETE dbo.OrganizationFiscalPeriods WHERE OrganizationId=${org};
      DELETE dbo.OrganizationFiscalYears WHERE OrganizationId=${org};
      DELETE dbo.OrganizationWorkCenters WHERE OrganizationId=${org};
      DELETE dbo.OrganizationBranchMembers WHERE OrganizationId=${org};
      DELETE dbo.OrganizationBranches WHERE OrganizationId=${org};
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId=${org};
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId=${org};
      DELETE dbo.OrganizationRoles WHERE OrganizationId=${org};
      DELETE dbo.OrganizationMemberships WHERE OrganizationId=${org};
      DELETE dbo.Organizations WHERE Id=${org};
      COMMIT;`)
  }
})
