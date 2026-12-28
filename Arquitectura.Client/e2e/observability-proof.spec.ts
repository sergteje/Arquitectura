import { test, expect, type Page, type BrowserContext, type Locator, type Request } from '@playwright/test'
import { randomUUID, randomBytes } from 'node:crypto'
import { mkdir, writeFile, readFile } from 'node:fs/promises'
import { execFileSync } from 'node:child_process'
import { register, login, sql, goModule } from './fixtures/organizationFixture'

const out = process.env.OBS_EVIDENCE!
const weatherPath = '/laboratory/weather'
const actions: { name: string; startedUtc: string; endedUtc?: string; passed?: boolean }[] = []
const requests: { action: string; startedUtc: string; endedUtc: string; method: string; path: string; status: number; elapsedMs: number; correlationId: string | null; suppliedTraceId: string | null }[] = []
let active = 'initial'
const notes: Record<string, unknown> = {}
const now = () => new Date().toISOString()
const safePath = (p: string) => p.replace(/\b[0-9a-f]{8}-(?:[0-9a-f]{4}-){3}[0-9a-f]{12}\b/gi, '{guid}').replace(/\/\d+(?=\/|$)/g, '/{id}')
const isApi = (url: string) => { const u = new URL(url); return u.hostname === 'localhost' && u.pathname.startsWith('/api/') }
async function step(name: string, f: () => Promise<void>) {
  active = name; const row = { name, startedUtc: now(), endedUtc: '', passed: false }; actions.push(row)
  try { await f(); row.passed = true } finally { row.endedUtc = now() }
}
async function instrument(ctx: BrowserContext, page: Page) {
  const starts = new WeakMap<Request, { action: string; time: number; utc: string; trace: string }>()
  await ctx.route('**/api/**', async route => {
    const req = route.request()
    if (!isApi(req.url())) return route.continue()
    const trace = randomBytes(16).toString('hex')
    const correlation = 'obs-' + randomUUID()
    starts.set(req, { action: active, time: Date.now(), utc: now(), trace })
    await route.continue({ headers: { ...await req.allHeaders(), 'x-correlation-id': correlation, traceparent: '00-' + trace + '-' + randomBytes(8).toString('hex') + '-01' } })
  })
  page.on('response', r => {
    const req = r.request()
    if (!isApi(req.url())) return
    const path = new URL(req.url()).pathname
    // SignalR long-poll calls would drown the action list; their real metrics remain in Prometheus.
    if (path.includes('/notifications-hub')) return
    const start = starts.get(req)
    const correlation = r.headers()['x-correlation-id']
    requests.push({ action: start?.action ?? active, startedUtc: start?.utc ?? now(), endedUtc: now(), method: req.method(),
      path: safePath(path), status: r.status(), elapsedMs: start ? Date.now() - start.time : 0,
      correlationId: correlation && /^(?:obs-)?[0-9a-f-]{36}$/i.test(correlation) ? correlation : null,
      suppliedTraceId: start?.trace ?? null })
  })
}
async function shot(page: Page, name: string) {
  // All screenshots occur only after login and never on any credential/recovery dialog.
  await page.screenshot({ path: out + '/' + name + '.png', animations: 'disabled' })
}
async function selectOrganization(page: Page, org: string) {
  const selector = page.getByRole('combobox', { name: 'Empresa', exact: true })
  await expect(selector.locator('option[value="' + org + '"]')).toHaveCount(1)
  await selector.selectOption(org); await expect(page.getByText('Identificador: ' + org, { exact: true })).toBeVisible()
}
const grid = (page: Page) => page.getByRole('region', { name: 'Solicitudes de laboratorio', exact: true })
async function openRequest(page: Page, subject: string) {
  const row = grid(page).getByRole('row').filter({ hasText: subject }); await expect(row).toHaveCount(1)
  await row.getByRole('button', { name: /Abrir solicitud / }).click()
  const dialog = page.getByRole('dialog', { name: 'Detalle de solicitud', exact: true })
  await expect(dialog.getByLabel('Asunto')).toHaveValue(subject); return dialog
}
async function confirmAction(page: Page, dialog: Locator, label: string) {
  await dialog.getByRole('button', { name: label, exact: true }).click()
  const confirmation = page.getByRole('alertdialog')
  await confirmation.getByRole('button', { name: 'Confirmar acción', exact: true }).click()
}
async function closeDetail(page: Page, dialog: Locator) { await page.keyboard.press('Escape'); await expect(dialog).toHaveCount(0) }
function sqlRows(query: string) {
  const container = process.env.CI_SQL_CONTAINER
  const password = process.env.ConnectionStrings__DefaultConnection?.match(/(?:^|;)Password=([^;]+)/i)?.[1]
  if (process.env.CI !== 'true' || process.env.OBS_DISPOSABLE !== '1' || !container || !/^[0-9a-f]{12,64}$/.test(container) || !password) throw Error('Disposable SQL guard refused evidence read')
  try {
    return execFileSync('docker', ['exec','-e','SQLCMDPASSWORD',container,'/opt/mssql-tools18/bin/sqlcmd','-S','localhost','-U','sa','-C','-d','Arquitectura','-b','-h','-1','-W','-s','|','-Q','SET NOCOUNT ON; '+query], {
      env: { ...process.env, SQLCMDPASSWORD: password }, stdio: ['ignore','pipe','pipe'], timeout: 15_000, encoding: 'utf8',
    }).trim().split(/\r?\n/).filter(Boolean).map(line => line.split('|').map(x => x.trim()))
  } catch { throw Error('Could not read disposable SQL evidence') }
}

test('disposable observability real UI scenario', async ({ browser, page, context }) => {
  test.setTimeout(300_000)
  if (process.env.OBS_DISPOSABLE !== '1' || process.env.CI !== 'true') throw Error('Disposable proof only')
  await mkdir(out, { recursive: true })
  await instrument(context, page)
  const reviewerContext = await browser.newContext({ baseURL: 'http://localhost:5173', viewport: { width:1440,height:960 } })
  const executorContext = await browser.newContext({ baseURL: 'http://localhost:5173', viewport: { width:1440,height:960 } })
  const review = await reviewerContext.newPage(), run = await executorContext.newPage()
  await instrument(reviewerContext, review); await instrument(executorContext, run)
  const creator = await register(), reviewer = await register(), executor = await register()
  const org = '9007199254740993'
  const subject = 'OBS Solicitud ficticia'
  const summary = 'OBS Pronóstico de prueba'
  const date = new Date(Date.now()+86400000).toISOString().slice(0,10)
  try {
    // All rows, users and organizations in this stack are disposable. No production data.
    sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
      SET IDENTITY_INSERT dbo.Organizations ON; INSERT dbo.Organizations(Id,Name,IsActive) VALUES (${org},N'OBS Empresa ficticia',1); SET IDENTITY_INSERT dbo.Organizations OFF;
      INSERT dbo.OrganizationMemberships(OrganizationId,UserId,IsActive) VALUES (${org},${creator.id},1),(${org},${reviewer.id},1),(${org},${executor.id},1);
      INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES (${org},N'OBS creator'),(${org},N'OBS reviewer'),(${org},N'OBS executor');
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.write'),('requests.notes.read'),('notifications.read.own'),('documents.read'),('documents.write'),('jobs.read')) c(Code) WHERE r.OrganizationId=${org} AND r.Name=N'OBS creator';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.approve')) c(Code) WHERE r.OrganizationId=${org} AND r.Name=N'OBS reviewer';
      INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT r.OrganizationId,r.RoleId,c.Code FROM dbo.OrganizationRoles r CROSS JOIN (VALUES ('requests.read'),('requests.execute')) c(Code) WHERE r.OrganizationId=${org} AND r.Name=N'OBS executor';
      INSERT dbo.OrganizationMembershipRoles(OrganizationId,UserId,RoleId) SELECT OrganizationId,CASE Name WHEN N'OBS creator' THEN ${creator.id} WHEN N'OBS reviewer' THEN ${reviewer.id} ELSE ${executor.id} END,RoleId FROM dbo.OrganizationRoles WHERE OrganizationId=${org};
      INSERT dbo.WeatherForecasts([Date],TemperatureC,Summary) SELECT DATEADD(day,1,CONVERT(date,SYSUTCDATETIME())),v.n,N'OBS Warm seed '+CONVERT(nvarchar(3),v.n) FROM (VALUES(1),(2),(3),(4),(5),(6),(7),(8),(9),(10),(11),(12))v(n);
      COMMIT TRANSACTION;`)
    await step('01-login', async () => { await login(page,creator); await shot(page,'01-home') })
    await step('02-weather-read-filter-page', async () => {
      await goModule(page,weatherPath); await expect(page.getByRole('heading',{name:'Pronósticos del tiempo'})).toBeVisible()
      await page.getByLabel('Filas por página').selectOption('10')
      await page.getByLabel('Buscar',{exact:true}).fill('OBS Warm seed')
      await expect(page.getByText('12 filas',{exact:true})).toBeVisible()
      await page.getByRole('button',{name:'Añadir filtro',exact:true}).click()
      await page.getByLabel('Columna del filtro').selectOption('Summary')
      await page.getByLabel('Operador del filtro').selectOption('contains')
      await page.getByLabel('Valor del filtro').selectOption('Warm')
      await page.getByRole('button',{name:'Aplicar',exact:true}).click()
      await expect(page.getByText(/Resumen: Contiene Templado/i)).toBeVisible()
      await page.getByRole('button',{name:'Página siguiente',exact:true}).click()
      await expect(page.getByText('Página 2 de 2',{exact:true})).toBeVisible(); await shot(page,'02-grid-filter-page')
      await page.getByRole('button',{name:/Borrar filtros/}).click()
      await page.getByRole('button',{name:'Borrar búsqueda'}).click()
    })
    await step('03-weather-create', async () => {
      await page.getByRole('button',{name:'Crear',exact:true}).click(); const d=page.getByRole('dialog')
      await d.getByLabel('Fecha',{exact:true}).fill(date); await d.getByLabel('Temperatura (°C)',{exact:true}).fill('20')
      await d.getByLabel('Resumen',{exact:true}).fill(summary)
      await page.getByRole('button',{name:'Crear pronóstico'}).click()
      await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({timeout:15000})
      await page.getByLabel('Buscar',{exact:true}).fill(summary)
      await expect(page.getByRole('row').filter({hasText:summary})).toHaveCount(1); await shot(page,'03-weather-created')
    })
    await step('04-export-csv-job', async () => {
      await page.getByRole('button',{name:'Exportar',exact:true}).click()
      await page.getByRole('menuitem',{name:'Exportar todo lo filtrado',exact:true}).click()
      const button=page.getByRole('button',{name:'Descargar CSV',exact:true}); await expect(button).toBeVisible({timeout:45000})
      await shot(page,'04-export-ready')
      const [download,response]=await Promise.all([page.waitForEvent('download'),page.waitForResponse(r=>/\/api\/datatable\/exports\/.*\/download$/.test(r.url())),button.click()])
      expect(response.ok()).toBe(true); expect(response.headers()['content-type']).toContain('text/csv')
      const csv=await readFile(await download.path(),'utf8'); expect(csv).toContain(summary); notes.csvDownload={status:response.status(),rows:csv.trimEnd().split(/\r?\n/).length-1,bytes:Buffer.byteLength(csv)}
    })
    await step('05-weather-rowversion-update-conflict', async () => {
      await login(review,reviewer); await goModule(review,weatherPath)
      await review.getByLabel('Buscar',{exact:true}).fill(summary)
      const row=page.getByRole('row').filter({hasText:summary}), other=review.getByRole('row').filter({hasText:summary})
      await row.getByRole('button',{name:'Editar',exact:true}).click(); await other.getByRole('button',{name:'Editar',exact:true}).click()
      const d=page.getByRole('dialog',{name:'Editar pronóstico'}), stale=review.getByRole('dialog',{name:'Editar pronóstico'})
      await d.getByLabel('Temperatura (°C)',{exact:true}).fill('21'); await stale.getByLabel('Temperatura (°C)',{exact:true}).fill('22')
      await d.getByRole('button',{name:'Actualizar pronóstico'}).click(); await expect(page.getByText('Pronóstico actualizado correctamente').last()).toBeVisible()
      const rejected=review.waitForResponse(r=>r.request().method()==='PUT'&&r.url().includes('/api/weatherforecast/'))
      await stale.getByRole('button',{name:'Actualizar pronóstico'}).click(); expect((await rejected).status()).toBe(409)
      await expect(stale.getByText(/Se conserva tu borrador/)).toBeVisible(); await shot(review,'05-rowversion-conflict')
      await stale.getByRole('button',{name:'Descartar borrador y recargar'}).click(); await expect(stale.getByLabel('Temperatura (°C)',{exact:true})).toHaveValue('21')
      await review.keyboard.press('Escape'); await expect(stale).toHaveCount(0)
    })
    await step('06-weather-delete', async () => {
      const row=page.getByRole('row').filter({hasText:summary})
      await row.getByRole('button',{name:'Eliminar',exact:true}).click()
      const deleted=page.waitForResponse(r=>r.request().method()==='DELETE'&&r.url().includes('/api/weatherforecast/'))
      await page.getByRole('alertdialog').getByRole('button',{name:'Eliminar',exact:true}).click(); expect((await deleted).status()).toBe(204)
      await expect(row).toHaveCount(0); await shot(page,'06-weather-deleted')
    })
    await step('07-validation-400', async () => {
      const status=await page.evaluate(async()=>{const r=await fetch('/api/auth/login',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({email:'',password:''})});return r.status})
      expect(status).toBe(400); notes.validationStatus=status
    })
    await step('08-company-context-request-create', async () => {
      await selectOrganization(page,org); await goModule(page,'/organizations/'+org+'/requests')
      await page.getByRole('button',{name:'Nueva solicitud',exact:true}).click(); const d=page.getByRole('dialog',{name:'Nueva solicitud',exact:true})
      await d.getByLabel('Asunto').fill(subject); await d.getByLabel('Notas').fill('OBS dato ficticio'); await d.getByLabel('Línea 1',{exact:true}).fill('OBS línea ficticia')
      await d.getByRole('button',{name:'Guardar',exact:true}).click(); await expect(d).toHaveCount(0); await shot(page,'08-company-request')
    })
    await step('09-request-submit',async()=>{
      const d=await openRequest(page,subject); await confirmAction(page,d,'Enviar solicitud'); await expect(d.getByText(/Transición confirmada: Enviada/)).toBeVisible()
      await shot(page,'09-request-submitted'); await closeDetail(page,d)
    })
    await step('10-request-approve',async()=>{
      await selectOrganization(review,org); await goModule(review,'/organizations/'+org+'/requests')
      const d=await openRequest(review,subject); await confirmAction(review,d,'Aprobar solicitud'); await expect(d.getByText(/Transición confirmada: Aprobada/)).toBeVisible()
      await shot(review,'10-request-approved'); await closeDetail(review,d)
    })
    await step('11-request-execute',async()=>{
      await login(run,executor); await selectOrganization(run,org); await goModule(run,'/organizations/'+org+'/requests')
      const d=await openRequest(run,subject); await confirmAction(run,d,'Ejecutar solicitud'); await expect(d.getByText(/Transición confirmada: Ejecutada/)).toBeVisible()
      await shot(run,'11-request-executed'); await closeDetail(run,d)
    })
    await step('12-inbox-outbox-terminal',async()=>{
      await goModule(page,'/organizations/'+org+'/inbox')
      const inbox=page.getByRole('region',{name:'Actividad de la empresa',exact:true}); await inbox.getByRole('button',{name:'Notificaciones',exact:true}).click()
      await expect(inbox.getByText('Solicitud aprobada',{exact:true})).toBeVisible({timeout:45_000})
      await expect(inbox.getByText('Solicitud ejecutada',{exact:true})).toBeVisible({timeout:45_000}); await shot(page,'12-inbox')
      const audit=sqlRows(`SELECT a.ChangeType,a.CurrentState,a.CorrelationId,CONVERT(varchar(33),a.OccurredAtUtc,126),ISNULL(o.State,'none'),ISNULL(o.AttemptCount,0),CASE WHEN r.EventId IS NULL THEN 0 ELSE 1 END,(SELECT COUNT(*) FROM dbo.OrganizationNotifications n WHERE n.EventId=a.EventId),ISNULL(o.TraceParent,'') FROM dbo.LabRequestAudit a LEFT JOIN dbo.LabRequestOutbox o ON o.EventId=a.EventId LEFT JOIN dbo.LabRequestOutboxReceipts r ON r.EventId=a.EventId WHERE a.OrganizationId=${org} ORDER BY a.AuditId;`)
      const exports=sqlRows(`SELECT [Status],Format,Attempts,CONVERT(varchar(33),CreatedAt,126),CONVERT(varchar(33),CompletedAt,126),ISNULL(TraceParent,'') FROM dbo.ExportRequests WHERE UserId=${creator.id} AND TableKey='WeatherForecasts';`)
      // Same workload and SQL evidence as the original run; additionally bind the durable
      // stored traceparent to the true server origin verified by the collector.
      const traceparent=/^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$/
      expect(audit.map(row=>row[0])).toEqual(['created','submitted','approved','executed'])
      expect(audit.map(row=>row[1])).toEqual(['draft','submitted','approved','executed'])
      for (const row of audit) {
        expect(row[4]).toBe('completed'); expect(Number(row[5])).toBeGreaterThanOrEqual(1)
        expect(row[6]).toBe('1'); expect(Number(row[7])).toBeGreaterThanOrEqual(1)
        expect(row[8]).toMatch(traceparent); expect(row[2]).toMatch(/^[0-9a-f]{32}$/)
      }
      expect(exports).toHaveLength(1); expect(exports[0][0]).toBe('Completed')
      expect(exports[0][1]).toBe('csv'); expect(Number(exports[0][2])).toBeGreaterThanOrEqual(1)
      expect(exports[0][5]).toMatch(traceparent)
      notes.audit=audit; notes.export=exports
      notes.finalRequestState=sqlRows(`SELECT State FROM dbo.LabRequests WHERE OrganizationId=${org};`)
      expect(notes.finalRequestState).toEqual([['executed']])
    })
    await step('13-grafana-existing-dashboard',async()=>{
      // Allow the existing 15s Prometheus scrape and trace/log batching to observe final activity.
      await page.waitForTimeout(20000)
      const g=await browser.newPage({viewport:{width:1440,height:960}})
      try {
        await g.goto('http://localhost:3000/login')
        await g.locator('input[name="user"]').fill('admin')
        try { await g.locator('input[name="password"]').fill(process.env.GF_SECURITY_ADMIN_PASSWORD!) } catch { throw Error('Could not fill masked Grafana fixture secret') }
        await g.getByRole('button',{name:/Log in|Login|Sign in/i}).click()
        await g.waitForURL(url=>!url.pathname.startsWith('/login'),{timeout:15000})
        await g.goto('http://localhost:3000/d/arq-results?from=now-15m&to=now&refresh=off&var-api_instance=api%3A8080')
        for (const title of ['Technical % (5m)','Expected % (5m)','Cancelled % (5m)']) {
          await expect(g.getByText(title,{exact:true})).toBeVisible({timeout:30000})
        }
        await g.waitForTimeout(6000); await shot(g,'13-grafana-dashboard')
        for (const viewport of [{width:768,height:1024},{width:390,height:844}]) {
          await g.setViewportSize(viewport)
          await expect(g.getByText('Technical % (5m)',{exact:true})).toBeVisible({timeout:15000})
          await shot(g,'13-grafana-'+viewport.width)
        }
        notes.grafana={dashboard:'arq-results',panels:['Technical % (5m)','Expected % (5m)','Cancelled % (5m)'],observed:true,viewports:[1440,768,390]}
      } catch { notes.grafana={dashboard:'arq-results',observed:false}; throw Error('Grafana dashboard could not be captured') }
      finally { await g.close() }
    })
  } finally {
    await writeFile(out+'/actions.json',JSON.stringify({actions,requests,notes},null,2))
    await reviewerContext.close(); await executorContext.close()
  }
})
