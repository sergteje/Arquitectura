import { expect } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import {randomUUID} from 'node:crypto'
import {readFile} from 'node:fs/promises'
import { goModule,fixtureEnabled,login,register,sql} from '../e2e/fixtures/organizationFixture'
import { assertMonitoringReflow } from '../e2e/fixtures/monitoringLayout'

test.use({trace:'off',screenshot:'off',video:'off'})
test('real scoped jobs panel generates and downloads PDF/CSV, cancels a queued report and isolates owners',async({page,browser})=>{
  test.skip(!fixtureEnabled,'Requires disposable Integration SQL service');test.setTimeout(900_000)
  const member=await register();const other=await register();const tag=randomUUID().replaceAll('-','')
  const north=(9007199254740993n+BigInt('0x'+tag.slice(0,8))*3n).toString();const south=(BigInt(north)+1n).toString();const requestId=(BigInt(north)+2n).toString();const ids=`${north},${south}`;const subject=`Jobs fixture ${tag}`;const queuedId=randomUUID()
  try{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON; INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${north},N'Jobs-North-${tag}',1),(${south},N'Jobs-South-${tag}',1); SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES (${north},${member.id},1),(${south},${member.id},1),(${north},${other.id},1),(${south},${other.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${north},N'Jobs member'),(${south},N'Jobs member'),(${north},N'Jobs admin'),(${south},N'Jobs admin');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('jobs.read'),('jobs.manage'),('requests.read'),('requests.notes.read'),('documents.read'),('documents.write')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Jobs member';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('jobs.read'),('jobs.manage'),('requests.read'),('requests.notes.read'),('documents.read'),('documents.write'),('organizations.members.manage'),('organizations.roles.manage')) c(Code) WHERE r.OrganizationId IN (${ids}) AND r.Name=N'Jobs admin';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT OrganizationId,CASE WHEN Name=N'Jobs admin' THEN ${other.id} ELSE ${member.id} END,RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN (${ids});
      SET IDENTITY_INSERT dbo.LabRequests ON;
      INSERT dbo.LabRequests(OrganizationId,RequestId,Subject,Notes,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc) VALUES (${north},${requestId},N'${subject}',N'Fixture note','draft',${member.id},${member.id},SYSUTCDATETIME(),SYSUTCDATETIME());
      SET IDENTITY_INSERT dbo.LabRequests OFF;
      INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,Text) VALUES (${north},${requestId},1,N'Fixture line');
      COMMIT TRANSACTION;`)
    await scene(page,'Trabajos · bandeja privada para informes y exportaciones');
    await login(page,member)
    const selector=page.getByRole('combobox',{name:'Empresa',exact:true});await expect(selector.locator(`option[value="${north}"]`)).toHaveCount(1);await selector.selectOption(north)
    await goModule(page, `/organizations/${north}/requests`)
    const grid=page.getByRole('region',{name:'Solicitudes de laboratorio',exact:true});const jobs=page.getByRole('region',{name:'Mis trabajos',exact:true})
    await expect(grid.getByText(subject,{exact:true})).toBeVisible();await goModule(page, `/organizations/${north}/jobs`);await expect(jobs.getByText('No hay trabajos',{exact:true})).toBeVisible();await goModule(page, `/organizations/${north}/requests`)
    await scene(page,'PDF · solicitar informe real en segundo plano');
    await grid.getByLabel(`Seleccionar fila ${requestId}`,{exact:true}).check();await grid.getByRole('button',{name:'Generar informe PDF',exact:true}).click();await expect(grid.getByText(/Informe solicitado/)).toBeVisible()
    await goModule(page, `/organizations/${north}/jobs`)
    const pdf=jobs.getByRole('row').filter({hasText:'Informe'}).filter({hasText:'Completado'});await expect(pdf).toHaveCount(1,{timeout:60_000});await expect(pdf.getByText('Completado',{exact:true})).toHaveAttribute('data-status-variant','success')
    await assertMonitoringReflow(page,jobs)
    await scene(page, "PDF · completado y descarga real")
    const pdfDownload=page.waitForEvent('download');await pdf.getByRole('button',{name:'Descargar resultado',exact:true}).click();const pdfFile=await pdfDownload;expect((await readFile(await pdfFile.path())).subarray(0,4).toString()).toBe('%PDF');await pdfFile.saveAs(test.info().outputPath('informe-real.pdf'));await hold(page)
    await goModule(page, `/organizations/${north}/requests`)
    await scene(page,'Exportación CSV · generar desde selección');
    await grid.getByLabel(`Seleccionar fila ${requestId}`,{exact:true}).check()
    await grid.getByRole('button',{name:'Exportar',exact:true}).click();await grid.getByRole('menuitem',{name:'Exportar filas seleccionadas (CSV)'}).click()
    await goModule(page, `/organizations/${north}/jobs`)
    const csv=jobs.getByRole('row').filter({hasText:'Exportación'}).filter({hasText:'Completado'});await expect(csv).toHaveCount(1,{timeout:60_000})
    await scene(page, "CSV · completado y descarga real")
    const csvDownload=page.waitForEvent('download');await csv.getByRole('button',{name:'Descargar resultado',exact:true}).click();const csvFile=await csvDownload;const csvText=await readFile(await csvFile.path(),'utf8');expect(csvText).toContain(subject);expect(csvText).toContain(requestId);await csvFile.saveAs(test.info().outputPath('exportacion-real.csv'));await hold(page)
    // Deterministic queued fixture: real durable job, valid source and store scope, dispatch deferred.
    // No application test endpoint or fake Hangfire action; cancellation uses the actual SQL CAS.
    sql(`INSERT dbo.PdfReportJobs(Id,StorageScope,OrganizationId,OwnerUserId,RequestId,SourceVersion,Locale,State,AttemptCount,DispatchAfter,CreatedAt,ExpiresAt)
      SELECT TOP(1) '${queuedId}',j.StorageScope,j.OrganizationId,j.OwnerUserId,j.RequestId,j.SourceVersion,'es-ES','Pending',0,DATEADD(minute,30,SYSDATETIMEOFFSET()),SYSDATETIMEOFFSET(),DATEADD(hour,1,SYSDATETIMEOFFSET())
      FROM dbo.PdfReportJobs j WHERE j.OrganizationId=${north} AND j.OwnerUserId=${member.id} AND j.RequestId=${requestId} AND j.State='Completed';
      IF @@ROWCOUNT<>1 THROW 51000,'Cannot create queued fixture',1;`)
    await scene(page,'Trabajos · cancelar una solicitud pendiente');
    await jobs.getByRole('button',{name:'Actualizar trabajos',exact:true}).click()
    const queued=jobs.getByRole('row').filter({hasText:'Informe'}).filter({hasText:'Pendiente'});await expect(queued).toHaveCount(1);await expect(queued.getByText('Pendiente',{exact:true})).toHaveAttribute('data-status-variant','warning');await queued.getByRole('button',{name:'Cancelar trabajo',exact:true}).click()
    const confirmation=page.getByRole('alertdialog');await expect(confirmation).toBeVisible();await confirmation.getByRole('button',{name:'Confirmar cancelación',exact:true}).click()
    const cancelled=jobs.getByRole('row').filter({hasText:'Informe'}).filter({hasText:'Cancelado'});await expect(cancelled).toHaveCount(1);await expect(cancelled.getByText('Cancelado',{exact:true})).toHaveAttribute('data-status-variant','secondary');sql(`IF NOT EXISTS(SELECT 1 FROM dbo.PdfReportJobs WHERE Id='${queuedId}' AND OrganizationId=${north} AND OwnerUserId=${member.id} AND State='Cancelled') THROW 51000,'Cancellation did not persist',1;`)
    await expect(jobs.getByRole('button',{name:/reintentar/i})).toHaveCount(0)
    await scene(page,'Trabajos · aislar empresas');
    await selector.selectOption(south);await expect(jobs.getByText('No hay trabajos',{exact:true})).toBeVisible();await expect(jobs.getByRole('button',{name:'Descargar resultado',exact:true})).toHaveCount(0)
    const another=await demoContext(browser);try{
      const actor=await another.newPage();await scene(actor,'Trabajos · otro usuario no ve mis descargas');await login(actor,other);const otherSelector=actor.getByRole('combobox',{name:'Empresa',exact:true});await expect(otherSelector.locator(`option[value="${north}"]`)).toHaveCount(1);await otherSelector.selectOption(north);await goModule(actor, `/organizations/${north}/jobs`);const otherJobs=actor.getByRole('region',{name:'Mis trabajos',exact:true});await expect(otherJobs.getByText('No hay trabajos',{exact:true})).toBeVisible();await expect(otherJobs.getByRole('button',{name:'Descargar resultado',exact:true})).toHaveCount(0);await hold(actor)
    }finally{await another.close()}
  }finally{
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      DELETE dbo.PdfReportJobs WHERE OrganizationId IN (${ids});
      DELETE dbo.PrivateDocuments WHERE OrganizationId IN (${ids});
      DELETE dbo.ExportRequests WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotificationReceipts WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationNotifications WHERE OrganizationId IN (${ids});
      DELETE r FROM dbo.LabRequestOutboxReceipts r JOIN dbo.LabRequestAudit a ON a.EventId=r.EventId WHERE a.OrganizationId IN (${ids});
      DELETE o FROM dbo.LabRequestOutbox o JOIN dbo.LabRequestAudit a ON a.EventId=o.EventId WHERE a.OrganizationId IN (${ids});
      DELETE dbo.LabRequestAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.LabRequestCommandReceipts WHERE OrganizationId IN (${ids});
      DELETE dbo.OrganizationRbacAudit WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTableViews WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferencesHistory WHERE OrganizationId IN (${ids});
      DELETE dbo.UserTablePreferences WHERE OrganizationId IN (${ids});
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
