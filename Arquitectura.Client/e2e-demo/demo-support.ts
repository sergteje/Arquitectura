import { test as base, type Page, type Browser, type BrowserContext } from '@playwright/test'
import { appendFileSync } from 'node:fs'
import { relative, resolve } from 'node:path'

// Recording-only fixture. Original e2e tests and secret-retention policy stay unchanged.
// This context is created only on the isolated Integration runner with generated .invalid accounts.
const size = { width: 1440, height: 900 }
const starts = new WeakMap<Page, number>()
const demoRoot = resolve('demo-results')

export async function demoContext(browser: Browser): Promise<BrowserContext> {
  if (process.env.RUN_LAB_DEMO !== '1' || process.env.CI !== 'true' || process.env.VITE_API_URL !== 'http://localhost:8080')
    throw new Error('Recording is restricted to disposable CI')
  const context = await browser.newContext({ baseURL: 'http://localhost:5173', viewport: size, colorScheme: 'light',
    recordVideo: { dir: base.info().outputPath('recordings'), size } })
  await context.addInitScript(() => {
    const setup = () => {
      if (!document.documentElement) return
      const style = document.createElement('style')
      // Never render credential characters. Browser chrome, URLs, network traces and clipboard are not captured.
      style.textContent = 'input[type=password],input[autocomplete=one-time-code],input[autocomplete=current-password],input[autocomplete=new-password],input[id*=token i],input[name*=token i],textarea[id*=token i],textarea[name*=token i]{color:transparent!important;caret-color:transparent!important;-webkit-text-security:disc!important}'
      document.documentElement.append(style)
      const pointer = document.createElement('div')
      Object.assign(pointer.style, { position:'fixed', width:'22px', height:'22px', border:'2px solid #087f8c', background:'#76ebe640', borderRadius:'50%', pointerEvents:'none', zIndex:'2147483647', transform:'translate(-50%, -50%)', display:'none' })
      document.documentElement.append(pointer)
      document.addEventListener('mousemove', e => { pointer.style.display='block'; pointer.style.left=e.clientX+'px'; pointer.style.top=e.clientY+'px' }, true)
      document.addEventListener('mousedown', () => { pointer.style.background='#14b8a677'; pointer.style.scale='1.35' }, true)
      document.addEventListener('mouseup', () => { pointer.style.background='#76ebe640'; pointer.style.scale='1' }, true)
    }
    if (document.documentElement) setup(); else document.addEventListener('DOMContentLoaded', setup, { once:true })
  })
  context.on('page', page => starts.set(page, Date.now()))
  return context
}

export async function scene(page: Page, title: string) {
  const now=Date.now()
  const video=page.video()
  if(!video) throw new Error('Recording unavailable for selected page')
  const file=relative(demoRoot,await video.path())
  appendFileSync(base.info().outputPath('scenes.jsonl'),JSON.stringify({test:base.info().title,title,file,at:now,offset:Math.max(0,(now-(starts.get(page)??now))/1000)})+'\n')
  await page.waitForTimeout(3000)
}

const titles: [RegExp,string][] = [
  [/recovery link/, '01 · Identidad: recuperar y verificar cuenta'], [/refreshes in memory/, '01 · Identidad: renovación y cierre de sesión'],
  [/changes password/, '01 · Identidad: cambiar contraseña'], [/manages only own sessions/, '01 · Identidad: sesiones activas y revocación'],
  [/explicit organization/, '02 · Empresas: aislamiento y permisos'], [/admin roles/, '02 · Empresas: roles y admisión'],
  [/es\/en switches/, '02 · Interfaz: idiomas y borradores'], [/scoped master\/detail/, '07 · Solicitudes: maestro-detalle y cantidades exactas'],
  [/work context creates/, '04 · Contexto de trabajo y períodos fiscales'], [/company settings and branch/, '05 · Configuración empresarial'], [/configure fiscal series/, '06 · Numeración documental'], [/links reveal only authorized/, '08 · Trazabilidad y adjuntos privados'], [/scoped request grid/, '03 · Workspace y DataGrid por empresa'], [/organization import/, '11 · Importación: vista previa y confirmación'],
  [/scoped jobs/, '12 · Documentos: informe PDF y trabajos'], [/real inbox/, '13 · Notificaciones en tiempo real'], [/real workflow/, '13 · Flujo de aprobación, ejecución y rechazo'],
  [/exports filtered/, '14 · DataGrid: exportar filtro completo'], [/exports only/, '14 · DataGrid: exportar selección de varias páginas'],
  [/search, filter/, '14 · DataGrid: ordenación, búsqueda y filtros'], [/hide, reorder/, '14 · DataGrid: columnas, fijación, ancho y densidad'], [/shared view/, '14 · DataGrid: vistas compartidas'],
  [/group filtered/, '14 · DataGrid: agrupación y agregación'], [/expand a leaf/, '14 · DataGrid: desplegar detalle de grupos'], [/navigate real/, '14 · DataGrid: teclado, paginación y selección'],
  [/edit active filter/, '14 · DataGrid: filtros y grupos Y/O'], [/create new forecast/, '14 · DataGrid: crear registro'], [/edit existing forecast/, '14 · DataGrid: editar registro'], [/delete forecast/, '14 · DataGrid: eliminar registro'],
  [/dirty Weather editor/, '14 · DataGrid: proteger cambios sin guardar'], [/remote Weather lookup/, '14 · DataGrid: búsqueda remota'],
]
function chapterTitle(title:string) { return titles.find(([pattern])=>pattern.test(title))?.[1] ?? title }

export const test = base.extend({
  context: async ({browser}, consume) => {
    const context=await demoContext(browser)
    try { await consume(context) } finally { await context.close() }
  },
  page: async ({context}, consume, info) => {
    const page=await context.newPage()
    await scene(page,chapterTitle(info.title))
    try { await consume(page) } finally {
      if(!page.isClosed()) await page.waitForTimeout(3000)
      appendFileSync(info.outputPath('scenes.jsonl'),JSON.stringify({end:true,at:Date.now(),status:info.status,test:info.title})+'\n')
    }
  },
})
