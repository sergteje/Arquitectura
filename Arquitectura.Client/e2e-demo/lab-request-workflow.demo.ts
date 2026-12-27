import { expect, type Page, type Locator } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import {randomUUID} from 'node:crypto'
import { goModule,fixtureEnabled,login,register,sql,type OrganizationFixtureAccount} from '../e2e/fixtures/organizationFixture'
import { assertMonitoringReflow } from '../e2e/fixtures/monitoringLayout'

test.use({trace:'off',screenshot:'off',video:'off'})
const api='http://localhost:8080'
async function selectOrganization(page:Page,orgId:string){const selector=page.getByRole('combobox',{name:'Empresa',exact:true});await expect(selector.locator(`option[value="${orgId}"]`)).toHaveCount(1);await selector.selectOption(orgId);await expect(page.getByText(`Identificador: ${orgId}`,{exact:true})).toBeVisible()}
function grid(page:Page){return page.getByRole('region',{name:'Solicitudes de laboratorio',exact:true})}
async function openRequest(page:Page,subject:string):Promise<Locator>{const row=grid(page).getByRole('row').filter({hasText:subject});await expect(row).toHaveCount(1);await row.getByRole('button',{name:/Abrir solicitud /}).click();const dialog=page.getByRole('dialog',{name:'Detalle de solicitud',exact:true});await expect(dialog.getByLabel('Asunto')).toHaveValue(subject);return dialog}
async function createRequest(page:Page,subject:string){await page.getByRole('button',{name:'Nueva solicitud',exact:true}).click();const dialog=page.getByRole('dialog',{name:'Nueva solicitud',exact:true});await dialog.getByLabel('Asunto').fill(subject);await dialog.getByLabel('Notas').fill('Neutral private note');await dialog.getByLabel('Línea 1',{exact:true}).fill('Neutral line');await dialog.getByRole('button',{name:'Guardar',exact:true}).click();await expect(dialog).toHaveCount(0)}
async function confirmAction(page:Page,dialog:Locator,label:string){await dialog.getByRole('button',{name:label,exact:true}).click();const confirmation=page.getByRole('alertdialog');await expect(confirmation).toBeVisible();await confirmation.getByRole('button',{name:'Confirmar acción',exact:true}).click()}
async function closeDetail(page:Page,dialog:Locator){await page.keyboard.press('Escape');await expect(dialog).toHaveCount(0)}
async function identity(dialog:Locator){const id=await dialog.locator('dl dd').first().textContent();if(!id||!/^[1-9]\d{0,18}$/.test(id))throw new Error('Invalid fixture request identifier');return id}
async function tokenFor(account:OrganizationFixtureAccount){const response=await fetch(`${api}/api/auth/login`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({email:account.email,password:account.password})});if(!response.ok)throw new Error('Disposable session unavailable: '+response.status);const body=await response.json() as {accessToken?:string};if(typeof body.accessToken!=='string')throw new Error('Disposable bearer unavailable');return body.accessToken}
async function verifyExecutedPdf(account:OrganizationFixtureAccount,orgId:string,id:string){
  const token=await tokenFor(account);const headers={Authorization:`Bearer ${token}`}
  const detail=await fetch(`${api}/api/organizations/${orgId}/lab-requests/${id}`,{headers});if(!detail.ok)throw new Error('Executed request unavailable: '+detail.status);const source=await detail.json() as {state?:string;version?:string};expect(source.state).toBe('executed');expect(typeof source.version==='string'&&/^[a-f0-9]{16}$/i.test(source.version)).toBe(true)
  const created=await fetch(`${api}/api/documents/${orgId}/reports/${id}`,{method:'POST',headers:{...headers,'Content-Type':'application/json'},body:JSON.stringify({locale:'es-ES'})});if(created.status!==202)throw new Error('Report request failed: '+created.status)
  const queued=await created.json() as {id?:string};if(typeof queued.id!=='string'||!/^[a-f0-9-]{36}$/i.test(queued.id))throw new Error('Invalid report identifier')
  let documentId:string|null=null
  await expect.poll(async()=>{const response=await fetch(`${api}/api/documents/${orgId}/reports/${queued.id}`,{headers});if(!response.ok)return 'unavailable';const body=await response.json() as {state?:string;documentId?:string|null;sourceVersion?:string};if(body.state==='Completed'&&body.sourceVersion===source.version&&typeof body.documentId==='string'&&/^[a-f0-9-]{36}$/i.test(body.documentId))documentId=body.documentId;return body.state},{timeout:60_000,intervals:[1000,2000,3000]}).toBe('Completed')
  if(!documentId)throw new Error('Executed report has no authorized document')
  const file=await fetch(`${api}/api/documents/${orgId}/${documentId}/content`,{headers});expect(file.status).toBe(200);expect(file.headers.get('Content-Type')).toContain('application/pdf');expect(Buffer.from(await file.arrayBuffer()).subarray(0,4).toString()).toBe('%PDF')
}

test('real workflow: submit, segregated approval, same-key recover, execute/reject, history, notifications and PDF',async({page,browser})=>{
  test.skip(!fixtureEnabled,'Requires disposable Integration SQL service');test.setTimeout(900_000)
  const creator=await register();const reviewer=await register();const executor=await register();const tag=randomUUID().replaceAll('-','')
  const north=(9007199254740993n+BigInt('0x'+tag.slice(0,8))*3n).toString();const south=(BigInt(north)+1n).toString();const ids=`${north},${south}`;const subject=`Workflow ${tag}`;const rejectedSubject=`Rejected ${tag}`
  const reviewerContext=await demoContext(browser);const executorContext=await demoContext(browser);const review=await reviewerContext.newPage();const run=await executorContext.newPage()
  try{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON; INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'Workflow-North-${tag}',1),(${south},N'Workflow-South-${tag}',1); SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES (${north},${creator.id},1),(${south},${creator.id},1),(${north},${reviewer.id},1),(${south},${reviewer.id},1),(${north},${executor.id},1),(${south},${executor.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Workflow creator'),(${south},N'Workflow creator'),(${north},N'Workflow reviewer'),(${south},N'Workflow reviewer'),(${north},N'Workflow executor'),(${south},N'Workflow executor');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.write'),('requests.notes.read'),('requests.approve'),('notifications.read.own'),('documents.read'),('documents.write'),('jobs.read')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Workflow creator';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.approve')) c(Code) WHERE r.OrganizationId=${north} AND r.Name=N'Workflow reviewer';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT OrganizationId,RoleId,'requests.read.own' FROM dbo.OrganizationRoles WHERE OrganizationId=${south} AND Name=N'Workflow reviewer';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.execute'),('organizations.members.manage'),('organizations.roles.manage')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Workflow executor';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT OrganizationId,CASE Name WHEN N'Workflow creator' THEN ${creator.id} WHEN N'Workflow reviewer' THEN ${reviewer.id} ELSE ${executor.id} END,RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      COMMIT TRANSACTION;`)
    await scene(page,'Workflow · creador prepara la solicitud');
    await login(page,creator);await selectOrganization(page,north);await goModule(page, `/organizations/${north}/requests`);await createRequest(page,subject)
    let dialog=await openRequest(page,subject);const id=await identity(dialog)
    await assertMonitoringReflow(page,dialog.getByRole('region',{name:'Acciones del flujo'}))
    await dialog.getByLabel('Asunto').fill('Unsaved draft');await expect(dialog.getByRole('button',{name:'Enviar solicitud',exact:true})).toBeDisabled();await dialog.getByLabel('Asunto').fill(subject)
    await scene(page, "Workflow · envío y segregación de funciones")
    await confirmAction(page,dialog,'Enviar solicitud');await expect(dialog.getByText(/Transición confirmada: Enviada/)).toBeVisible();await expect(dialog.getByRole('region',{name:'Historial de la solicitud'}).getByText('Envío',{exact:true})).toBeVisible();await expect(dialog.getByRole('button',{name:'Aprobar solicitud',exact:true})).toHaveCount(0);await expect(dialog.getByRole('button',{name:'Rechazar solicitud',exact:true})).toHaveCount(0);await hold(page);await closeDetail(page,dialog)
    await scene(review,'Workflow · revisor autorizado, sin acceso a notas');
    await login(review,reviewer);await selectOrganization(review,north);await goModule(review, `/organizations/${north}/requests`);dialog=await openRequest(review,subject);await expect(dialog.getByLabel('Asunto')).toBeDisabled();await expect(dialog.getByLabel('Notas')).toHaveCount(0)
    // Real first approval commits, but the client never receives that response. Recover must send exactly the same key/version.
    let first=true,committed=false,replaySame=false,key:string|undefined,body:string|null=null
    await review.route(`**/api/organizations/${north}/lab-requests/${id}/transitions/approve`,async route=>{
      const currentKey=route.request().headers()['idempotency-key'];const currentBody=route.request().postData()
      if(first){first=false;key=currentKey;body=currentBody;const result=await route.fetch();committed=result.status()===200;if(committed)await route.abort('failed');else await route.fulfill({response:result})}
      else{replaySame=Boolean(key&&currentKey===key&&currentBody===body);await route.continue()}
    })
    await scene(review, "Workflow · aprobar y recuperar el mismo recibo")
    await confirmAction(review,dialog,'Aprobar solicitud');await expect(dialog.getByRole('button',{name:'Recuperar el mismo recibo',exact:true})).toBeVisible();await expect(dialog.getByText(/No se pudo confirmar la operación/)).toHaveAttribute('data-feedback-tone','warning');expect(committed).toBe(true);await expect(dialog.getByRole('button',{name:'Rechazar solicitud',exact:true})).toBeDisabled();await hold(review);await dialog.getByRole('button',{name:'Recuperar el mismo recibo',exact:true}).click();await expect(dialog.getByText(/Transición confirmada: Aprobada/)).toBeVisible();expect(replaySame).toBe(true)
    const history=dialog.getByRole('region',{name:'Historial de la solicitud'});await expect(history.getByText('Aprobación',{exact:true})).toHaveCount(1);await expect(dialog.getByRole('button',{name:'Ejecutar solicitud',exact:true})).toHaveCount(0);await hold(review);await closeDetail(review,dialog)
    await scene(run, "Workflow · ejecución por un actor independiente")
    await login(run,executor);await selectOrganization(run,north);await goModule(run, `/organizations/${north}/requests`);dialog=await openRequest(run,subject);await expect(dialog.getByRole('button',{name:'Aprobar solicitud',exact:true})).toHaveCount(0);await confirmAction(run,dialog,'Ejecutar solicitud');await expect(dialog.getByText(/Transición confirmada: Ejecutada/)).toBeVisible();await expect(dialog.getByRole('region',{name:'Historial de la solicitud'}).getByText('Ejecución',{exact:true})).toHaveCount(1);await expect(dialog.getByRole('button',{name:'Ejecutar solicitud',exact:true})).toHaveCount(0);await hold(run);await closeDetail(run,dialog)
    sql(`IF (SELECT COUNT(*) FROM dbo.LabRequestAudit WHERE OrganizationId=${north} AND RequestId=${id} AND ChangeType='approved')<>1 THROW 51000,'Replay duplicated audit',1; IF NOT EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=${north} AND RequestId=${id} AND State='executed') THROW 51000,'Execution not persisted',1;`)
    await verifyExecutedPdf(creator,north,id)
    await scene(page,'Workflow · creador recibe notificaciones de aprobación y ejecución');
    await goModule(page, `/organizations/${north}/inbox`)
    const inbox=page.getByRole('region',{name:'Actividad de la empresa',exact:true});await inbox.getByRole('button',{name:'Notificaciones',exact:true}).click();await expect(inbox.getByText('Solicitud aprobada',{exact:true})).toBeVisible({timeout:35_000});await expect(inbox.getByText('Solicitud ejecutada',{exact:true})).toBeVisible({timeout:35_000});await expect(inbox.getByText('Neutral private note',{exact:true})).toHaveCount(0)
    await scene(page,'Workflow · segunda solicitud para demostrar rechazo');
    await goModule(page, `/organizations/${north}/requests`)
    await createRequest(page,rejectedSubject);dialog=await openRequest(page,rejectedSubject);const rejectedId=await identity(dialog);await confirmAction(page,dialog,'Enviar solicitud');await expect(dialog.getByText(/Transición confirmada: Enviada/)).toBeVisible();await hold(page);await closeDetail(page,dialog)
    // External actor refreshes the real scoped master through its existing search input.
    await scene(review, "Workflow · rechazo por otro actor")
    await grid(review).getByLabel('Buscar',{exact:true}).fill(rejectedSubject);dialog=await openRequest(review,rejectedSubject);await confirmAction(review,dialog,'Rechazar solicitud');await expect(dialog.getByText(/Transición confirmada: Rechazada/)).toBeVisible();await expect(dialog.getByRole('region',{name:'Historial de la solicitud'}).getByText('Rechazo',{exact:true})).toHaveCount(1);await expect(dialog.getByRole('button',{name:/Aprobar solicitud|Rechazar solicitud|Ejecutar solicitud/})).toHaveCount(0);await hold(review);await closeDetail(review,dialog)
    await scene(run, "Workflow · no puede ejecutarse una solicitud rechazada")
    await grid(run).getByLabel('Buscar',{exact:true}).fill(rejectedSubject);dialog=await openRequest(run,rejectedSubject);await expect(dialog.getByRole('button',{name:'Ejecutar solicitud',exact:true})).toHaveCount(0);await hold(run);await closeDetail(run,dialog);
    await scene(page,'Workflow · aviso al creador de solicitud rechazada');await goModule(page, `/organizations/${north}/inbox`);await inbox.getByRole('button',{name:'Notificaciones',exact:true}).click();await expect(inbox.getByText('Solicitud rechazada',{exact:true})).toBeVisible({timeout:35_000})
    sql(`IF NOT EXISTS(SELECT 1 FROM dbo.LabRequests WHERE OrganizationId=${north} AND RequestId=${rejectedId} AND State='rejected') THROW 51000,'Rejection not persisted',1; IF EXISTS(SELECT 1 FROM dbo.LabRequestAudit WHERE OrganizationId=${north} AND RequestId=${rejectedId} AND ChangeType IN ('approved','executed')) THROW 51000,'Rejected request transitioned',1;`)
    await scene(page,'Workflow · no hay registros ni avisos cruzados');
    await selectOrganization(page,south);await goModule(page, `/organizations/${south}/requests`);await expect(grid(page).getByText(subject,{exact:true})).toHaveCount(0);await expect(grid(page).getByText(rejectedSubject,{exact:true})).toHaveCount(0);await goModule(page, `/organizations/${south}/inbox`);await expect(inbox.getByText('0 sin leer',{exact:true})).toBeVisible()
  }finally{
    await reviewerContext.close();await executorContext.close()
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DECLARE @cleanupOrgLocks BIGINT,@cleanupOutboxLocks BIGINT;
      SELECT @cleanupOrgLocks=COUNT_BIG(*) FROM dbo.Organizations WITH(UPDLOCK,HOLDLOCK) WHERE Id IN (${ids});
      SELECT @cleanupOutboxLocks=COUNT_BIG(*) FROM dbo.LabRequestOutbox o WITH(UPDLOCK,HOLDLOCK)
        JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotifications WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId IN (${ids});
      DELETE dbo.PdfReportJobs WHERE OrganizationId IN (${ids});
      DELETE dbo.PrivateDocuments WHERE OrganizationId IN (${ids});
      DELETE dbo.ExportRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTableViews WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferences WHERE OrganizationId IN (${ids});
      DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId IN (${ids});
      DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomValues WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomOptions WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomFields WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCustomSchemas WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestLines WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRbacAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT TRANSACTION;`)
  }
})
