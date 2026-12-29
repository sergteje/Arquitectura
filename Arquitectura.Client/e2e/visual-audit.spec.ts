import { test, expect, type Locator } from '@playwright/test'
import { mkdir, writeFile } from 'node:fs/promises'
import { randomUUID } from 'node:crypto'
import { fixtureEnabled, login, register, sql } from './fixtures/organizationFixture'

const views = [{id:'desktop',width:1440,height:960},{id:'tablet',width:768,height:1024},{id:'mobile',width:390,height:844}] as const
const suiteSections = ['actions','forms','document-lines','field-controls','overlays','feedback','states','charts','dates','productivity','composites','selectors','hierarchy','sheets','attachments','wizard','planner','master-detail']
const out = process.env.VISUAL473_EVIDENCE!
test.use({trace:'off',screenshot:'off',video:'off'})

test('audit exact real laboratory routes and representative states', async ({page}) => {
  test.setTimeout(600_000)
  if (!fixtureEnabled || process.env.VISUAL473_DISPOSABLE !== '1' || !out) throw new Error('Disposable actual browser required')
  await mkdir(out,{recursive:true})
  const actor = await register()
  const org = (9007199254740993n + BigInt('0x'+randomUUID().replaceAll('-','').slice(0,8))*3n).toString()
  const restricted = (BigInt(org)+1n).toString()
  const report: Array<Record<string,unknown>> = []
  const measurements: Array<Record<string,unknown>>=[]
  const gaps: Array<{id:string,reason:string}> = []
  const checkpoint = async () => writeFile(out+'/manifest.json', JSON.stringify({source:process.env.GITHUB_SHA, fixture:'Fictitious isolated CI only', screenshots:report, gaps, measurements},null,2))
  const routeScope = (segment='') => `/organizations/${org}${segment?'/'+segment:''}`
  const routes = [
    ['home','/','Inicio','heading'], ['organizations','/organizations','Contexto de empresa','heading'],
    ['weather','/laboratory/weather','Pronósticos del tiempo','heading'], ['suite','/laboratory/components','Suite de componentes','heading'],
    ['overview',routeScope(),'Contexto de empresa verificado','region'], ['requests',routeScope('requests'),'Solicitudes de laboratorio','region'],
    ['imports',routeScope('imports'),'Importar solicitudes de prueba','region'], ['admin',routeScope('admin'),'Roles de empresa','region'],
    ['work-context',routeScope('work-context'),'Contexto de trabajo','button'], ['settings',routeScope('settings'),'Configuración empresarial','region'],
    ['document-series',routeScope('document-series'),'Series de documentos','region'], ['dashboard',routeScope('dashboard'),'Indicadores','region'],
    ['jobs',routeScope('jobs'),'Mis trabajos','region'], ['inbox',routeScope('inbox'),'Actividad de la empresa','region'], ['audit',routeScope('audit'),'Centro de auditoría','region'],
  ] as const
  async function nav(path:string) {
    if(path.startsWith(routeScope())&&!new URL(page.url()).pathname.startsWith(routeScope())){await page.getByRole('combobox',{name:'Empresa',exact:true}).selectOption(org);await expect(page).toHaveURL(url=>url.pathname===routeScope());await expect(page.getByRole('region',{name:'Contexto de empresa verificado'})).toBeVisible();if(path===routeScope())return}
    const menu=page.getByRole('navigation',{name:/^(Menú de módulos|Module navigation|Module menu)$/})
    if (!(await menu.isVisible())) await page.getByRole('button',{name:/^(Módulos|Modules)$/}).click()
    const link=menu.locator(`a[href="${path}"]`).first()
    await expect(link).toBeVisible({timeout:10_000})
    await link.click()
    await expect(page).toHaveURL(url=>url.pathname===path&&!url.search)
  }
  async function capture(id:string, target?:Locator, focus?:boolean) {
    const vp=page.viewportSize()!
    if (target) await target.scrollIntoViewIfNeeded()
    else if (!id.endsWith('-anchor')) await page.evaluate(()=>window.scrollTo(0,0))
    await page.evaluate(async()=>{await document.fonts.ready; await new Promise<void>(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r())))})
    await page.waitForTimeout(220)
    // Never persist raw text, headers, body, storage or account credentials. Allow only the
    // exact synthetic actor email when a member table renders it; mask that text in the PNG.
    const safe=await page.evaluate(({email,password})=>{
      const body=document.body.innerText.replaceAll(email,'[fixture]')
      const secretInputs=Array.from(document.querySelectorAll<HTMLInputElement>('input[type=password],input[type=email]')).some(x=>x.value.length>0&&x.getBoundingClientRect().width>0)
      return !secretInputs&&!body.includes(password)&&!/[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}/.test(body)&&!/eyJ[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{20,}\.[A-Za-z0-9_-]{20,}/.test(body)&&!/[A-Fa-f0-9]{64}/.test(body)
    },{email:actor.email,password:actor.password})
    if(!safe) throw new Error('Unsafe visual state')
    const metrics=await page.evaluate(()=>{
      const d=document.documentElement;const cv=document.createElement('canvas');cv.width=cv.height=1;const ctx=cv.getContext('2d',{willReadFrequently:true})!
      function rgba(value:string){ctx.clearRect(0,0,1,1);ctx.fillStyle=value;ctx.fillRect(0,0,1,1);return Array.from(ctx.getImageData(0,0,1,1).data).map(x=>x/255)}
      function luminance(c:number[]){const l=c.slice(0,3).map(n=>n<=.04045?n/12.92:Math.pow((n+.055)/1.055,2.4));return .2126*l[0]+.7152*l[1]+.0722*l[2]}
      function blend(f:number[],b:number[]){return [0,1,2].map(i=>f[i]*f[3]+b[i]*(1-f[3])).concat(1)}
      const weak:Array<Record<string,unknown>>=[];let checked=0,uncertain=0,overflow=0,smallTouch=0
      for (const e of document.querySelectorAll<HTMLElement>('main *,header *,aside *,form *')) {
        if (!(e instanceof HTMLElement))continue
        const box=e.getBoundingClientRect(),s=getComputedStyle(e)
        if(box.width===0||box.height===0||s.visibility==='hidden'||s.display==='none'||box.bottom<0||box.top>innerHeight)continue
        if(box.right>innerWidth+2&&s.position!=='absolute'&&s.position!=='fixed')overflow++
        if(e.matches('button,a,input,select,[role=button]')&&innerWidth<1024&&box.width>0&&box.height<24)smallTouch++
        if(!Array.from(e.childNodes).some(n=>n.nodeType===3&&!!n.textContent?.trim())||e.matches('input,textarea,select'))continue
        let bg:number[]=[1,1,1,1];let valid=true;const chain:HTMLElement[]=[];let a:HTMLElement|null=e
        while(a){chain.unshift(a);a=a.parentElement}
        for(const node of chain){const style=getComputedStyle(node);if(style.backgroundImage!=='none'||Number(style.opacity)!==1){valid=false;break}bg=blend(rgba(style.backgroundColor),bg)}
        if(!valid){uncertain++;continue}
        const fg=blend(rgba(s.color),bg),l1=luminance(fg),l2=luminance(bg),ratio=(Math.max(l1,l2)+.05)/(Math.min(l1,l2)+.05)
        const disabled=!!e.closest('[disabled],[aria-disabled=true]');const required=parseFloat(s.fontSize)>=24||(parseFloat(s.fontSize)>=18.66&&Number(s.fontWeight)>=700)?3:4.5
        checked++;if(ratio+0.02<required&&!disabled&&weak.length<25)weak.push({tag:e.tagName.toLowerCase(),role:e.getAttribute('role')||'',ratio:Number(ratio.toFixed(2)),required,size:parseFloat(s.fontSize),fg:s.color,bg:bg.slice(0,3).map(v=>Math.round(v*255))})
      }
      const active=document.activeElement;const fs=active?getComputedStyle(active):null
      return {viewport:{width:innerWidth,height:innerHeight},document:{width:d.scrollWidth,client:d.clientWidth,height:d.scrollHeight},globalOverflow:d.scrollWidth>d.clientWidth+1,visibleRightOverhang:overflow,smallTouchCandidates:smallTouch,checkedText:checked,uncertainText:uncertain,lowContrastCandidates:weak,focus:{tag:active?.tagName.toLowerCase(),outline:fs?.outlineStyle,outlineWidth:fs?.outlineWidth,boxShadow:fs?.boxShadow},lang:d.lang,dark:d.classList.contains('dark')}
    })
    const mask=[page.getByText(actor.email,{exact:false})]
    if(id.includes('admin'))mask.push(page.getByText(String(actor.id),{exact:true}))
    const path=out+'/'+id+'.png'
    if(target)await target.screenshot({path,mask,animations:'disabled',timeout:15_000})
    else await page.screenshot({path,mask,animations:'disabled',timeout:15_000})
    report.push({id, width:vp.width,height:vp.height,focusRequested:!!focus,...metrics});await checkpoint()
  }
  async function attempt(id:string,action:()=>Promise<void>){try{await action()}catch{gaps.push({id,reason:'interaction or privacy preflight failed; no unverified screenshot counted'});await checkpoint();console.log('AUDIT GAP '+id);if(id.includes('-form')||id.includes('-dialog')){await page.keyboard.press('Escape').catch(()=>{});const discard=page.getByRole('button',{name:'Descartar cambios',exact:true});if(await discard.isVisible())await discard.click().catch(()=>{})}}}
  await page.setViewportSize({width:views[0].width,height:views[0].height}); await page.emulateMedia({colorScheme:'light',reducedMotion:'reduce'})
  sql(`SET XACT_ABORT ON; BEGIN TRANSACTION;
    SET IDENTITY_INSERT dbo.Organizations ON;
    INSERT dbo.Organizations(Id,Name,IsActive) VALUES(${org},N'Comercial Ficticia',1),(${restricted},N'Empresa restringida ficticia',1);
    SET IDENTITY_INSERT dbo.Organizations OFF;
    INSERT dbo.OrganizationMemberships VALUES(${org},${actor.id},1),(${restricted},${actor.id},1);
    INSERT dbo.OrganizationRoles(OrganizationId,Name) VALUES(${org},N'Operador laboratorio'),(${restricted},N'Lectura limitada');
    INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode)
      SELECT OrganizationId,RoleId,c.Code FROM dbo.OrganizationRoles CROSS JOIN (VALUES('organizations.roles.manage'),('organizations.members.manage'),('requests.read'),('requests.audit.read'),('requests.notes.read'),('requests.customFields.manage'),('requests.write'),('requests.approve'),('requests.execute'),('documents.read'),('documents.write'),('documents.delete'),('jobs.read'),('jobs.manage'),('notifications.read.own')) c(Code) WHERE OrganizationId=${org};
    INSERT dbo.OrganizationRolePermissions(OrganizationId,RoleId,PermissionCode) SELECT OrganizationId,RoleId,'documents.read' FROM dbo.OrganizationRoles WHERE OrganizationId=${restricted};
    INSERT dbo.OrganizationMembershipRoles SELECT OrganizationId,${actor.id},RoleId FROM dbo.OrganizationRoles WHERE OrganizationId IN(${org},${restricted});
    INSERT dbo.OrganizationBranches(OrganizationId,Name) VALUES(${org},N'Delegación Centro');
    INSERT dbo.OrganizationBranchMembers SELECT OrganizationId,BranchId,${actor.id} FROM dbo.OrganizationBranches WHERE OrganizationId=${org};
    INSERT dbo.LabRequests(OrganizationId,Subject,State,CreatedByUserId,UpdatedByUserId,CreatedAtUtc,UpdatedAtUtc) VALUES(${org},N'Revisión de material de oficina','draft',${actor.id},${actor.id},SYSUTCDATETIME(),SYSUTCDATETIME()),(${org},N'Solicitud de transporte ficticia','draft',${actor.id},${actor.id},SYSUTCDATETIME(),SYSUTCDATETIME());
    INSERT dbo.LabRequestLines(OrganizationId,RequestId,LineNumber,[Text]) SELECT OrganizationId,RequestId,1,N'Línea de prueba' FROM dbo.LabRequests WHERE OrganizationId=${org};
    COMMIT;`)
  await login(page,actor)
  const select=page.getByRole('combobox',{name:'Empresa',exact:true});await select.selectOption(org)
  await expect(page).toHaveURL(url=>url.pathname===routeScope())
  for(const view of views){
    await page.setViewportSize({width:view.width,height:view.height})
    await nav('/laboratory/components')
    for(const sec of ['states','hierarchy','attachments','planner']){
      const section=page.locator('section#'+sec)
      await expect(section).toBeVisible()
      // Only the actual Suspense fallback is a direct status paragraph. The normal select options are not loading.
      await expect(section.locator('p[role=status]').filter({hasText:/^Cargando$/})).toHaveCount(0)
      await capture(view.id+'-suite-'+sec,section)
    }
    await page.evaluate(()=>window.scrollTo(0,0));const index=page.getByRole('navigation',{name:'Secciones del catálogo'});const anchor=index.locator('a[href="#dates"]');await anchor.click();await page.waitForTimeout(500)
    const anchorGeometry=await page.evaluate(()=>{const h=document.querySelector('header')?.getBoundingClientRect();const heading=document.querySelector('#dates h2')?.getBoundingClientRect();return {headerBottom:h?.bottom,headingTop:heading?.top,headingBottom:heading?.bottom}})
    measurements.push({view:view.id,kind:'anchor-click',...anchorGeometry});await checkpoint();expect(anchorGeometry.headingTop!).toBeGreaterThanOrEqual(anchorGeometry.headerBottom!);await capture(view.id+'-suite-anchor')
    const charts=page.locator('section#charts');await charts.scrollIntoViewIfNeeded();await expect(charts.locator('.recharts-surface').first()).toBeVisible();await page.waitForTimeout(500)
    const chart=await charts.evaluate(el=>Array.from(el.querySelectorAll('svg.recharts-surface')).slice(0,4).map(svg=>{const box=svg.getBoundingClientRect();const texts=Array.from(svg.querySelectorAll('text')).filter(t=>t.getAttribute('text-anchor')==='end'&&/\d/.test(t.textContent||''));return {width:box.width,ticks:texts.map(t=>{const b=t.getBoundingClientRect();return {left:Number((b.left-box.left).toFixed(2)),right:Number((box.right-b.right).toFixed(2)),label:t.textContent}})}}));measurements.push({view:view.id,kind:'chart-ticks',chart});await checkpoint();await capture(view.id+'-suite-charts',charts);expect(chart).toHaveLength(4);expect(chart[0].ticks.length).toBeGreaterThan(0);expect(chart[0].ticks.every(t=>t.left>=-1&&t.right>=-1)).toBe(true)
    const areaCard=charts.getByRole('group',{name:'Área · importe mensual',exact:true});const chartSvg=charts.locator('svg.recharts-surface').first();await chartSvg.scrollIntoViewIfNeeded();const box=await chartSvg.boundingBox();if(!box)throw Error('Missing actual chart bounds');await page.mouse.move(box.x+box.width*.6,box.y+box.height*.45);const tooltip=charts.locator('.recharts-tooltip-wrapper').first();await expect(tooltip).toBeVisible();const tipBox=await tooltip.boundingBox();if(!tipBox)throw Error('Missing tooltip bounds');measurements.push({view:view.id,kind:'chart-tooltip',left:tipBox.x-box.x,right:box.x+box.width-tipBox.x-tipBox.width});await checkpoint();expect(tipBox.x).toBeGreaterThanOrEqual(box.x-1);expect(tipBox.x+tipBox.width).toBeLessThanOrEqual(box.x+box.width+1);await capture(view.id+'-suite-tooltip',areaCard);await page.mouse.move(1,1);
    await charts.getByRole('link',{name:'Ver detalle de datos'}).first().click();await page.waitForTimeout(500);const detail=await charts.getByRole('region',{name:'Detalle de datos del gráfico',exact:true}).evaluate(el=>({top:el.querySelector('h3')!.getBoundingClientRect().top,headerBottom:document.querySelector('header')!.getBoundingClientRect().bottom}));measurements.push({view:view.id,kind:'chart-detail-anchor',...detail});await checkpoint();expect(detail.top).toBeGreaterThanOrEqual(detail.headerBottom);await capture(view.id+'-chart-detail-anchor')
    const stats=page.locator('section#states');await stats.scrollIntoViewIfNeeded();const statGeometry=await stats.getByRole('region',{name:'Indicadores de ejemplo'}).evaluate(el=>Array.from(el.querySelectorAll('.text-2xl')).map(x=>({top:x.getBoundingClientRect().top,width:x.getBoundingClientRect().width})));measurements.push({view:view.id,kind:'sample-kpi',statGeometry});await checkpoint();expect(statGeometry).toHaveLength(2);if(view.width>=640)expect(Math.abs(statGeometry[0].top-statGeometry[1].top)).toBeLessThanOrEqual(1);await capture(view.id+'-suite-stats',stats)
    const sw=page.locator('section#field-controls');await sw.scrollIntoViewIfNeeded();const toggleGeometry=await sw.evaluate(el=>Array.from(el.querySelectorAll('input[role=switch]')).map(i=>{const b=i.getBoundingClientRect(),l=el.querySelector('label[for="'+i.id+'"]')?.getBoundingClientRect();return {switchX:b.x,switchY:b.y,labelRight:l?.right,labelBottom:l?.bottom}}));measurements.push({view:view.id,kind:'switch-label',toggleGeometry});await checkpoint();expect(toggleGeometry.every(x=>x.labelBottom!==undefined&&x.switchY-x.labelBottom>=5)).toBe(true);await capture(view.id+'-suite-switch',sw)
    await nav(routeScope('dashboard'));const dashboard=page.getByRole('region',{name:'Indicadores',exact:true});await expect(dashboard.getByRole('button',{name:'Actualizar indicadores'})).toBeVisible();await expect(dashboard.getByRole('button',{name:/Borrador.*2/})).toBeVisible();await page.evaluate(()=>window.scrollTo(0,0));await capture(view.id+'-dashboard');const dashboardGeometry=await dashboard.evaluate(el=>({top:el.getBoundingClientRect().top,firstAction:(el.querySelector('button')!).getBoundingClientRect().bottom,kpis:Array.from(el.querySelectorAll('p.tabular-nums')).slice(0,4).map(p=>p.getBoundingClientRect().top)}));measurements.push({view:view.id,kind:'dashboard-fold-and-kpis',...dashboardGeometry});await checkpoint();expect(dashboardGeometry.kpis).toHaveLength(4);if(view.width===1440)expect(Math.max(...dashboardGeometry.kpis)-Math.min(...dashboardGeometry.kpis)).toBeLessThanOrEqual(1);if(view.width===390)expect(dashboardGeometry.firstAction).toBeLessThanOrEqual(view.height);
    if(view.width===390){const summary=page.getByRole('region',{name:'Contexto de empresa verificado'});await expect(select).toHaveValue(org);await expect(summary.getByText('Identificador: '+org)).toBeVisible();await summary.locator('summary').click();await expect(summary.getByText('requests.read',{exact:true})).toBeVisible();await summary.locator('summary').click();
      const refresh=page.getByRole('button',{name:'Actualizar empresas y permisos'});await expect(refresh).toBeVisible();const refreshBounds=await refresh.boundingBox();const selectBounds=await select.boundingBox();expect(selectBounds!.width).toBeGreaterThanOrEqual(300);expect(refreshBounds!.y).toBeGreaterThanOrEqual(selectBounds!.y+selectBounds!.height);expect(refreshBounds!.width).toBeGreaterThanOrEqual(44);expect(refreshBounds!.height).toBeGreaterThanOrEqual(44);await refresh.click();await expect(select).toHaveValue(org);
      const trigger=page.getByRole('button',{name:/^Búsqueda global de solicitudes/});const input=page.getByLabel('Búsqueda global de solicitudes');await expect(trigger).toHaveAttribute('aria-expanded','false');await expect(input).not.toBeVisible();await page.keyboard.press('Control+k');await expect(input).toBeFocused();await input.fill('Revisión de material de oficina');await page.getByRole('button',{name:'Buscar solicitudes',exact:true}).click();const hits=page.getByRole('list',{name:'Resultados de búsqueda'});await expect(hits.getByRole('button',{name:/Revisión de material de oficina/})).toBeVisible();await capture('mobile-search-expanded');
      await trigger.click();await expect(input).not.toBeVisible();await expect(trigger).toHaveAttribute('aria-expanded','false');await capture('mobile-search-collapsed-result');await page.keyboard.press('Meta+k');await expect(input).toBeFocused();await expect(input).toHaveValue('Revisión de material de oficina');await expect(hits.getByRole('button',{name:/Revisión de material de oficina/})).toBeVisible();await page.getByRole('button',{name:'Limpiar búsqueda'}).click();await expect(input).toHaveValue('');await expect(hits).toHaveCount(0);await trigger.click();await expect(input).not.toBeVisible();measurements.push({view:view.id,kind:'search-and-scope',ctrlFocus:true,metaFocus:true,draftAndResultsPreserved:true,clear:true,refreshWidth:refreshBounds!.width,refreshHeight:refreshBounds!.height,selectWidth:selectBounds!.width,refreshBelow:true});await checkpoint()
    }else{await expect(page.getByLabel('Búsqueda global de solicitudes')).toBeVisible()}
    await nav(routeScope('settings'));const panel=page.getByRole('region',{name:'Configuración empresarial',exact:true});await expect(panel).toBeVisible();await expect(panel.getByLabel('Importación de solicitudes habilitada')).toBeVisible();const settingsGeometry=await panel.evaluate(el=>Array.from(el.querySelectorAll('form select,form input[type=number]')).map(e=>{const b=e.getBoundingClientRect();return {tag:e.tagName,top:b.top,bottom:b.bottom}}));measurements.push({view:view.id,kind:'settings-inputs',settingsGeometry});await checkpoint();expect(settingsGeometry).toHaveLength(2);if(view.width>=640)expect(Math.abs(settingsGeometry[0].top-settingsGeometry[1].top)).toBeLessThanOrEqual(1);await capture(view.id+'-settings-panel',panel)
    await nav(routeScope('requests'));await expect(page.getByRole('region',{name:'Solicitudes de laboratorio',exact:true})).toBeVisible();console.log('RESTRICTED before switch '+view.id);await select.selectOption(restricted);await expect(page).toHaveURL(url=>url.pathname===`/organizations/${restricted}/requests`);console.log('RESTRICTED scoped '+view.id);await expect(page.getByRole('alert').filter({hasText:'No tienes permiso para esta acción en la empresa.'})).toBeVisible();console.log('RESTRICTED alert '+view.id);await capture(view.id+'-restricted');await select.selectOption(org);await expect(page).toHaveURL(url=>url.pathname===routeScope('requests'));await checkpoint()
  }
  await checkpoint();expect(report.length).toBe(41)
})
