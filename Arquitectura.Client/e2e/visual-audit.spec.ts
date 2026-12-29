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
  const gaps: Array<{id:string,reason:string}> = []
  const checkpoint = async () => writeFile(out+'/manifest.json', JSON.stringify({source:process.env.GITHUB_SHA, fixture:'Fictitious isolated CI only', screenshots:report, gaps},null,2))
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
    if (!target) await page.evaluate(()=>window.scrollTo(0,0))
    else await target.scrollIntoViewIfNeeded()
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
  // One actual Weather create transaction, subsequent screenshots read the same persisted row.
  await nav('/laboratory/weather');await page.getByRole('button',{name:'Crear',exact:true}).click()
  let dialog=page.getByRole('dialog');await dialog.getByLabel('Resumen',{exact:true}).fill('Muestra visual ficticia');await dialog.getByLabel('Temperatura (°C)',{exact:true}).fill('23');await dialog.getByRole('button',{name:'Crear pronóstico'}).click();await expect(page.getByText('Pronóstico creado correctamente').last()).toBeVisible({timeout:15_000})
  for(const view of views){
    await page.setViewportSize({width:view.width,height:view.height})
    for(const [id,path,label,role] of routes){
      await attempt(view.id+'-'+id,async()=>{
        await nav(path)
        if(id==='admin'){const toggle=page.getByRole('button',{name:'Administrar empresa',exact:true});if(await toggle.getAttribute('aria-expanded')==='false')await toggle.click()}
        if(id==='work-context'){const toggle=page.getByRole('button',{name:label,exact:true});if(await toggle.getAttribute('aria-expanded')==='false')await toggle.click()}
        await expect(page.getByRole(role,{name:label,exact:true}).first()).toBeVisible({timeout:12_000})
        if(id==='requests')await expect(page.getByText('Revisión de material de oficina',{exact:true})).toBeVisible({timeout:12_000})
        if(id==='weather')await expect(page.getByText('Muestra visual ficticia',{exact:true})).toBeVisible({timeout:12_000})
        if(id==='dashboard')await expect(page.getByRole('button',{name:/Borrador.*2/})).toBeVisible({timeout:12_000})
        await capture(view.id+'-'+id)
        if(role==='region'&&id!=='overview')await attempt(view.id+'-'+id+'-panel',()=>capture(view.id+'-'+id+'-panel',page.getByRole(role,{name:label,exact:true}).first()))
        if(id==='admin')for(const [part,title] of [['members','Miembros de empresa'],['invitations','Invitaciones de empresa']])await attempt(view.id+'-admin-'+part,()=>capture(view.id+'-admin-'+part,page.getByRole('region',{name:title,exact:true})))
        if(id==='suite'){
          for(const sec of suiteSections)await attempt(view.id+'-suite-'+sec,async()=>{const section=page.locator('section#'+sec);await expect(section).toBeVisible();await expect(section.getByText('Cargando',{exact:true})).toHaveCount(0);await capture(view.id+'-suite-'+sec,section)})
          for(const state of ['loading','empty','error'])await attempt(view.id+'-suite-state-'+state,async()=>{const section=page.locator('section#states');await section.getByLabel('Estado de datos').selectOption(state);await capture(view.id+'-suite-state-'+state,section)})
          await page.locator('section#states').getByLabel('Estado de datos').selectOption('normal')
          await attempt(view.id+'-suite-dialog',async()=>{const open=page.locator('section#overlays').getByRole('button',{name:'Abrir diálogo'});await open.focus();await page.keyboard.press('Enter');await expect(page.getByRole('dialog')).toBeVisible();await capture(view.id+'-suite-dialog',undefined,true);await page.keyboard.press('Escape');await expect(open).toBeFocused()})
        }
        if(id==='weather')await attempt(view.id+'-weather-form',async()=>{const open=page.getByRole('button',{name:'Crear',exact:true});await open.focus();await page.keyboard.press('Enter');dialog=page.getByRole('dialog');await expect(dialog).toBeVisible();await capture(view.id+'-weather-form',undefined,true);await dialog.getByRole('button',{name:'Cancelar',exact:true}).click();await expect(dialog).toHaveCount(0)})
        if(id==='requests')await attempt(view.id+'-requests-form',async()=>{await page.getByRole('button',{name:'Nueva solicitud',exact:true}).click();dialog=page.getByRole('dialog',{name:'Nueva solicitud',exact:true});await expect(dialog).toBeVisible();await capture(view.id+'-requests-form');await dialog.getByRole('button',{name:'Guardar',exact:true}).click();await expect(dialog.getByLabel('Asunto')).toHaveAttribute('aria-invalid','true');await capture(view.id+'-requests-validation');await dialog.getByRole('button',{name:'Cancelar',exact:true}).click();if(await page.getByRole('alertdialog').isVisible())await page.getByRole('button',{name:'Descartar cambios'}).click();await expect(dialog).toHaveCount(0)})
      })
    }
    await attempt(view.id+'-menu-keyboard',async()=>{
      await nav(routeScope());if(view.width<1024){const toggle=page.getByRole('button',{name:'Módulos',exact:true});await toggle.focus();await toggle.press('Enter');await expect(toggle).toHaveAttribute('aria-expanded','true');await capture(view.id+'-menu-open',undefined,true);await page.keyboard.press('Escape');await expect(toggle).toBeFocused();await expect(toggle).toHaveAttribute('aria-expanded','false')}else{const toggle=page.getByRole('button',{name:'Contraer menú',exact:true});await toggle.focus();await toggle.press('Enter');await expect(page.getByRole('button',{name:'Expandir menú',exact:true})).toBeFocused();await capture(view.id+'-menu-rail',undefined,true);await page.getByRole('button',{name:'Expandir menú',exact:true}).press('Enter')}
    })
    await attempt(view.id+'-restricted',async()=>{await nav(routeScope('requests'));await select.selectOption(restricted);await expect(page.getByRole('alert').filter({hasText:'No tienes permiso para esta acción en la empresa.'})).toBeVisible();await capture(view.id+'-restricted');await select.selectOption(org);await expect(page).toHaveURL(url=>url.pathname===routeScope('requests'))})
  }
  // Theme/locale representative surfaces (real settings), not a full Cartesian duplicate.
  await page.setViewportSize({width:views[0].width,height:views[0].height}); await nav('/laboratory/components');await page.getByRole('button',{name:'Cambiar tema'}).click();await expect(page.locator('html')).toHaveClass(/dark/)
  await attempt('desktop-suite-dark',()=>capture('desktop-suite-dark'));await attempt('desktop-suite-dark-feedback',()=>capture('desktop-suite-dark-feedback',page.locator('section#feedback')))
  await nav(routeScope('dashboard'));await attempt('desktop-dashboard-dark',()=>capture('desktop-dashboard-dark'))
  await nav('/laboratory/weather');await attempt('desktop-weather-dark',()=>capture('desktop-weather-dark'))
  for(const view of views.slice(1)){await page.setViewportSize({width:view.width,height:view.height});await attempt(view.id+'-weather-dark',()=>capture(view.id+'-weather-dark'));await nav('/laboratory/components');await attempt(view.id+'-suite-dark-feedback',()=>capture(view.id+'-suite-dark-feedback',page.locator('section#feedback')));await nav('/laboratory/weather')}
  await page.setViewportSize({width:1440,height:960});await page.getByRole('combobox',{name:'Idioma'}).selectOption('en-US');await expect(page.locator('html')).toHaveAttribute('lang','en-US');await attempt('desktop-weather-dark-en',()=>capture('desktop-weather-dark-en'))
  await page.getByRole('combobox',{name:'Language'}).selectOption('es-ES');await page.getByRole('button',{name:'Cambiar tema'}).click()
  await page.getByRole('button',{name:'Cerrar sesión',exact:true}).click();await expect(page).toHaveURL(/\/login$/)
  // Login is captured only AFTER successful real login/session use and logout, with empty masked inputs.
  for(const view of views){await page.setViewportSize({width:view.width,height:view.height});await attempt(view.id+'-login',async()=>{await expect(page.getByLabel('Correo electrónico')).toHaveValue('');await expect(page.getByLabel('Contraseña')).toHaveValue('');await capture(view.id+'-login')})}
  await checkpoint()
  const mandatory=views.flatMap(v=>[...routes.map(([id])=>v.id+'-'+id),v.id+'-login'])
  const observed=new Set(report.map(x=>x.id));const missing=mandatory.filter(x=>!observed.has(x));console.log('AUDIT ROUTES '+(mandatory.length-missing.length)+'/'+mandatory.length+'; PNG '+report.length+'; GAPS '+gaps.length)
  expect(missing,'Mandatory real route captures').toEqual([])
})
