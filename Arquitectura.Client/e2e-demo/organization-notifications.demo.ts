import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import {randomUUID} from 'node:crypto'
import { goModule,fixtureEnabled,login,register,sql,type OrganizationFixtureAccount} from '../e2e/fixtures/organizationFixture'
import { assertMonitoringReflow } from '../e2e/fixtures/monitoringLayout'

test.use({trace:'off',screenshot:'off',video:'off'})
const api='http://localhost:8080'
async function session(account:OrganizationFixtureAccount):Promise<string>{
  // Disposable account credentials and token remain in memory; failures contain no response body.
  const response=await fetch(`${api}/api/auth/login`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({email:account.email,password:account.password})})
  if(!response.ok)throw new Error('Disposable notification fixture login failed: '+response.status)
  const body=await response.json() as {accessToken?:string};if(typeof body.accessToken!=='string')throw new Error('Disposable notification session unavailable')
  return body.accessToken
}
async function createRequest(token:string,orgId:string,subject:string):Promise<string>{
  const response=await fetch(`${api}/api/organizations/${orgId}/lab-requests`,{method:'POST',headers:{Authorization:`Bearer ${token}`,'Content-Type':'application/json'},body:JSON.stringify({subject,notes:'Fixture text must not appear in notification',lines:['Fixture line']})})
  if(response.status!==201)throw new Error('Disposable request creation failed: '+response.status)
  const body=await response.json() as {requestId?:string};if(typeof body.requestId!=='string'||!/^[1-9]\d{0,18}$/.test(body.requestId))throw new Error('Disposable request identity invalid')
  return body.requestId
}

test('real inbox wakes from durable outbox, marks read, reconnects and isolates company and owner',async({page,browser})=>{
  test.skip(!fixtureEnabled,'Requires disposable Integration SQL service');test.setTimeout(900_000)
  const member=await register();const other=await register();const tag=randomUUID().replaceAll('-','')
  const north=(9007199254740993n+BigInt('0x'+tag.slice(0,8))*3n).toString();const south=(BigInt(north)+1n).toString();const ids=`${north},${south}`
  let rejectHub=false;let tokenInUrl=false;const headerChecks:Promise<boolean>[]=[]
  page.on('request',request=>{
    const url=new URL(request.url())
    if(!url.pathname.startsWith('/api/organizations/notifications-hub'))return
    tokenInUrl ||= url.searchParams.has('access_token')
    if(request.method()!=='OPTIONS'&&!rejectHub)headerChecks.push(request.allHeaders().then(headers=>Boolean(headers.authorization?.startsWith('Bearer '))).catch(()=>false))
  })
  // Controlled transport failure only; the actual SignalR client and REST/outbox remain real.
  await page.route('**/api/organizations/notifications-hub**',route=>rejectHub?route.abort('failed'):route.continue())
  try{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON; INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'Inbox-North-${tag}',1),(${south},N'Inbox-South-${tag}',1); SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES (${north},${member.id},1),(${south},${member.id},1),(${north},${other.id},1),(${south},${other.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Inbox member'),(${south},N'Inbox member'),(${north},N'Inbox admin'),(${south},N'Inbox admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('notifications.read.own'),('requests.read'),('requests.write'),('requests.notes.read')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Inbox member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('notifications.read.own'),('requests.read'),('organizations.members.manage'),('organizations.roles.manage')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Inbox admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT OrganizationId,CASE WHEN Name=N'Inbox admin' THEN ${other.id} ELSE ${member.id} END,RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      COMMIT TRANSACTION;`)
    await scene(page,'Notificaciones · bandeja de actividad de empresa');
    const token=await session(member);await login(page,member)
    const selector=page.getByRole('combobox',{name:'Empresa',exact:true});await expect(selector.locator(`option[value="${north}"]`)).toHaveCount(1);await selector.selectOption(north)
    await goModule(page, `/organizations/${north}/inbox`)
    const inbox=page.getByRole('region',{name:'Actividad de la empresa',exact:true});await expect(inbox.getByText('0 sin leer',{exact:true})).toBeVisible();await inbox.getByRole('button',{name:'Notificaciones',exact:true}).click();await expect(inbox.getByText('Avisos en tiempo real activos.',{exact:true})).toBeVisible({timeout:15_000})
    await scene(page,'SignalR · aviso real al crear una solicitud');
    const first=await createRequest(token,north,`First ${tag}`)
    // Connected safety polling is 60 seconds; this bounded expectation proves the live wake, not a periodic catch-up.
    await expect(inbox.getByText(`Solicitud ${first}`,{exact:true})).toBeVisible({timeout:30_000});await expect(inbox.getByText('1 sin leer',{exact:true})).toBeVisible();await expect(inbox.getByText('Fixture text must not appear in notification',{exact:true})).toHaveCount(0)
    await scene(page, "Notificaciones · estado sin leer y marcar como leída")
    const item=inbox.getByRole('listitem').filter({hasText:`Solicitud ${first}`});await expect(item).toHaveAttribute('data-notification-read','false');await expect(item.getByText('Sin leer',{exact:true})).toHaveAttribute('data-status-tone','info');await assertMonitoringReflow(page,inbox);await item.getByRole('button',{name:/Marcar notificación .* como leída/}).click();await expect(inbox.getByText('0 sin leer',{exact:true})).toBeVisible();await expect(item.getByText('Leída',{exact:true})).toHaveAttribute('data-status-tone','neutral')
    // Release the current long poll with an actual outbox event; the next transport request then fails.
    await scene(page,'Notificaciones · simular desconexión y recuperar avisos duraderos');
    rejectHub=true;await createRequest(token,north,`Disconnect ${tag}`);await expect(inbox.getByText('Comprobación periódica de notificaciones.',{exact:true})).toBeVisible({timeout:35_000})
    const missed=await createRequest(token,north,`Missed wake ${tag}`)
    await expect.poll(()=>{try{sql(`IF NOT EXISTS(SELECT 1 FROM dbo.OrganizationNotifications WHERE OrganizationId=${north} AND RecipientUserId=${member.id} AND RequestId=${missed}) THROW 51000,'Fixture notification pending',1;`);return true}catch{return false}},{timeout:25_000,intervals:[2000,3000]}).toBe(true)
    rejectHub=false;await expect(inbox.getByText('Avisos en tiempo real activos.',{exact:true})).toBeVisible({timeout:40_000});await expect(inbox.getByText(`Solicitud ${missed}`,{exact:true})).toBeVisible();await expect(inbox.getByText('2 sin leer',{exact:true})).toBeVisible()
    expect(tokenInUrl).toBe(false);expect(headerChecks.length).toBeGreaterThan(0);expect((await Promise.all(headerChecks)).every(Boolean)).toBe(true)
    await scene(page,'Notificaciones · cambiar empresa');
    await selector.selectOption(south);await expect(inbox.getByText('0 sin leer',{exact:true})).toBeVisible();await inbox.getByRole('button',{name:'Notificaciones',exact:true}).click();await expect(inbox.getByText('No tienes notificaciones.',{exact:true})).toBeVisible();await expect(inbox.getByText(`Solicitud ${first}`,{exact:true})).toHaveCount(0)
    const another=await demoContext(browser);try{
      const actor=await another.newPage();await scene(actor,'Notificaciones · aislamiento por usuario');await login(actor,other);const otherSelector=actor.getByRole('combobox',{name:'Empresa',exact:true});await expect(otherSelector.locator(`option[value="${north}"]`)).toHaveCount(1);await otherSelector.selectOption(north);await goModule(actor, `/organizations/${north}/inbox`);const otherInbox=actor.getByRole('region',{name:'Actividad de la empresa',exact:true});await expect(otherInbox.getByText('0 sin leer',{exact:true})).toBeVisible();await otherInbox.getByRole('button',{name:'Notificaciones',exact:true}).click();await expect(otherInbox.getByText('No tienes notificaciones.',{exact:true})).toBeVisible();await hold(actor)
    }finally{await another.close()}
    await scene(page,'Notificaciones · permisos revocados, bandeja desaparece');
    await selector.selectOption(north);await expect(inbox.getByText('2 sin leer',{exact:true})).toBeVisible()
    sql(`DELETE p FROM dbo.OrganizationRolePermissions p JOIN dbo.OrganizationRoles r ON r.OrganizationId=p.OrganizationId AND r.RoleId=p.RoleId WHERE p.OrganizationId=${north} AND r.Name=N'Inbox member' AND p.PermissionCode='notifications.read.own';`)
    await page.getByRole('button',{name:'Actualizar empresas y permisos'}).click();await expect(inbox).toHaveCount(0)
  }finally{
    rejectHub=false
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
        -- Match the consumer's first lock so no receipt can be inserted during fixture cleanup.
        DECLARE @fixtureOrganization BIGINT;
        SELECT @fixtureOrganization=Id FROM dbo.Organizations WITH (UPDLOCK,HOLDLOCK) WHERE Id IN (${ids}) ORDER BY Id;
      DELETE dbo.OrganizationNotifications WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId IN (${ids});
      DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId IN (${ids});
      DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
      IF OBJECT_ID(N'dbo.LabRequestCommandReceipts',N'U') IS NOT NULL DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestLines WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMembershipRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRolePermissions WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationMemberships WHERE OrganizationId IN (${ids});
      DELETE dbo.Organizations WHERE Id IN (${ids});
      COMMIT TRANSACTION;`)
  }
})
