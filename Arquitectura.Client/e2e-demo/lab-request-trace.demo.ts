import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import {randomUUID} from 'node:crypto'
import { goModule,fixtureEnabled,login,register,sql} from '../e2e/fixtures/organizationFixture'
import { assertMonitoringReflow } from '../e2e/fixtures/monitoringLayout'

test.use({trace:'off',screenshot:'off',video:'off'})
test('links reveal only authorized requests and download a privately attached file',async({page})=>{
  test.skip(!fixtureEnabled,'Requires disposable Integration SQL service');test.setTimeout(900_000)
  const member=await register();const tag=randomUUID().replaceAll('-','')
  const north=(9007199254740993n+BigInt('0x'+tag.slice(0,8))*3n).toString();const south=(BigInt(north)+1n).toString();const ids=`${north},${south}`
  const source=`Trace source ${tag}`;const target=`Trace target ${tag}`;const outside=`Trace other ${tag}`
  try{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON;
      INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'Trace-North-${tag}',1),(${south},N'Trace-South-${tag}',1);
      SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships VALUES (${north},${member.id},1),(${south},${member.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Trace member'),(${south},N'Trace member');
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT OrganizationId,${member.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.write'),('requests.notes.read'),('documents.read'),('documents.write')) c(Code) WHERE r.OrganizationId IN (${ids});
      INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc) VALUES
      (${north},N'${source}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME()),
      (${north},N'${target}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME()),
      (${south},N'${outside}','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,Text) SELECT OrganizationId,RequestId,1,N'Trace line' FROM dbo.LabRequests WHERE OrganizationId IN (${ids}); COMMIT TRANSACTION;`)
    await login(page,member)
    const selector=page.getByRole('combobox',{name:'Empresa',exact:true});await selector.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    const grid=page.getByRole('region',{name:'Solicitudes de laboratorio',exact:true});const targetRow=grid.getByRole('row').filter({hasText:target})
    await scene(page,"08 · Abrir solicitud relacionada");
    await targetRow.getByRole('button',{name:/Abrir solicitud /}).click()
    let dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true})
    const targetId=(await dialog.locator('dd').first().textContent())!.trim()
    await dialog.getByRole('button',{name:'Cancelar',exact:true}).click()
    await grid.getByRole('row').filter({hasText:source}).getByRole('button',{name:/Abrir solicitud /}).click()
    dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true})
    await scene(page,"08 · Trazabilidad: relación de documentos");
    await dialog.getByRole('button',{name:'Trazabilidad y adjuntos'}).click()
    const trace=dialog.getByRole('region',{name:'Trazabilidad y adjuntos'})
    await trace.getByLabel('ID de la otra solicitud').fill(targetId)
    await trace.getByLabel('Tipo de relación').selectOption('predecessor')
    await trace.getByRole('button',{name:'Consultar solicitud'}).click()
    await scene(page,"08 · Confirmar vínculo bidireccional autorizado");
    await trace.getByRole('button',{name:'Confirmar vínculo'}).click()
    await expect(trace.getByRole('button',{name:new RegExp(target)})).toBeVisible()
    await scene(page,"08 · Navegar al documento enlazado y regresar");
    await trace.getByRole('button',{name:new RegExp(target)}).click()
    await expect(trace.getByRole('button',{name:new RegExp(source)})).toBeVisible()
    await trace.getByRole('button',{name:'Volver a la solicitud original'}).click()
    await expect(trace.getByRole('heading',{name:new RegExp(source)})).toBeVisible()
    // setInputFiles can inject a file into a disabled fieldset. Real users must
    // wait for the fresh authorized request and trace to finish loading first.
    const input=trace.getByLabel('Elegir archivo PDF, CSV o XLSX')
    await expect(input).toBeEnabled()
    await input.setInputFiles({name:'trace-fixture.csv',mimeType:'text/csv',buffer:Buffer.from('Item,Value\nAlpha,1')})
    const attachButton=trace.getByRole('button',{name:'Adjuntar archivo'})
    await expect(attachButton).toBeEnabled()
    await scene(page,"08 · Adjuntar archivo privado");
    await attachButton.click()
    const attachment=trace.getByRole('button',{name:'trace-fixture.csv'});await expect(attachment).toBeVisible()
    await assertMonitoringReflow(page,trace)
    await scene(page,"08 · Descargar archivo privado y comprobar contenido");
    const downloadPromise=page.waitForEvent('download');await attachment.click();const download=await downloadPromise
    const stream=await download.createReadStream();const chunks:Buffer[]=[];for await(const chunk of stream)chunks.push(Buffer.from(chunk))
    expect(Buffer.concat(chunks).toString()).toBe('Item,Value\nAlpha,1');await download.saveAs(test.info().outputPath('adjunto-real.csv'));await hold(page)
    await dialog.getByRole('button',{name:'Cancelar',exact:true}).click()
    await scene(page,"08 · Aislar relaciones y adjuntos de otra empresa");
    await selector.selectOption(south);await expect(grid.getByText(outside,{exact:true})).toBeVisible();await expect(grid.getByText(source,{exact:true})).toHaveCount(0)
  }finally{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.PrivateDocuments WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestLinks WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTableViews WHERE OrganizationId IN (${ids});DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId IN (${ids});DELETE dbo.UserTablePreferences WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestLines WHERE OrganizationId IN (${ids});DELETE dbo.LabRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRbacAudit WHERE OrganizationId IN (${ids});DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});DELETE dbo.Organizations WHERE Id IN (${ids});COMMIT TRANSACTION;`)
  }
})
