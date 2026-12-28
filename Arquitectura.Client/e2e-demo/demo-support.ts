import { test as base, type Page, type Browser, type BrowserContext } from '@playwright/test'
import { appendFileSync } from 'node:fs'
import { relative, resolve } from 'node:path'
import { demoCase, demoManifest } from './demo-manifest'

// Recording-only fixture. Production application and secret-retention policy
// stay unchanged. All accounts/documents are synthetic in disposable CI.
const size = { width: 1440, height: 960 }
const starts = new WeakMap<Page, number>()
const demoRoot = resolve('demo-results')
let eventSequence = 0

function requireDisposableCi() {
  const sql = process.env.CI_SQL_CONTAINER
  if (!/^[0-9a-f]{40}$/i.test(demoManifest.sourceFrontend)
      || demoManifest.sourceFrontend !== process.env.DEMO_MASTER_SHA
      || process.env.DEMO_MASTER_SHA !== process.env.DEMO_PR_BASE_SHA
      || process.env.RUN_LAB_DEMO !== '1' || process.env.CI !== 'true'
      || process.env.RUN_ORG_BROWSER_INTEGRATION !== '1' || process.env.VITE_API_URL !== 'http://localhost:8080'
      || process.env.ASPNETCORE_ENVIRONMENT !== 'Development' || process.env.ASPNETCORE_URLS !== 'http://localhost:8080'
      || !sql || !/^[a-f0-9]{12,64}$/i.test(sql) || sql !== process.env.AUTH_RECOVERY_E2E_SQL_CONTAINER
      || !/^Server=localhost,1433;Database=Arquitectura;/i.test(process.env.ConnectionStrings__DefaultConnection ?? ''))
    throw new Error('Recording is restricted to the disposable localhost CI fixture')
}

export async function demoContext(browser: Browser): Promise<BrowserContext> {
  requireDisposableCi()
  const context = await browser.newContext({
    baseURL: 'http://localhost:5173', viewport: size, colorScheme: 'light', acceptDownloads: true,
    hasTouch: base.info().title === 'Maestro-detalle y contexto',
    recordVideo: { dir: base.info().outputPath('recordings'), size },
  })
  await context.addInitScript(() => {
    const setup = () => {
      if (!document.documentElement) return
      const style = document.createElement('style')
      // Never render credentials. Browser chrome, URLs, network traces and clipboard are not captured.
      style.textContent = [
        'input[type=password]', 'input[type=email]', 'input[autocomplete=email]', 'input[name*=email i]', 'input[id*=email i]', 'input[autocomplete=one-time-code]', 'input[autocomplete=current-password]',
        'input[autocomplete=new-password]', 'input[id*=password i]', 'input[name*=password i]',
        'input[id*=token i]', 'input[name*=token i]', 'textarea[id*=token i]', 'textarea[name*=token i]',
      ].join(',') + '{color:transparent!important;caret-color:transparent!important;-webkit-text-security:disc!important}'
      // A non-interactive privacy curtain covers every raw pre-auth frame.
      // It never changes element visibility/actionability or the application's state.
      style.textContent += 'html:not([data-demo-reveal])::after{content:"";position:fixed;inset:0;background:#17323a;z-index:2147483647;pointer-events:none}'
      document.documentElement.append(style)
      // Redact only presentation of synthetic email text. Preserve DOM and accessible text for the tests.
      const redactEmail = () => {
        for (const element of document.querySelectorAll<HTMLElement>('span, p, td, option, div, a, li, strong')) {
          if (element.children.length === 0 && /[\w.+-]+@example\.(?:invalid|com)\b/i.test(element.textContent ?? '')) {
            element.style.setProperty('color', 'transparent', 'important')
          }
        }
      }
      new MutationObserver(redactEmail).observe(document.documentElement, { childList: true, subtree: true, characterData: true })
      redactEmail()
      const pointer = document.createElement('div')
      Object.assign(pointer.style, {
        position: 'fixed', width: '22px', height: '22px', border: '2px solid #087f8c',
        background: '#76ebe640', borderRadius: '50%', pointerEvents: 'none', zIndex: '2147483647',
        transform: 'translate(-50%, -50%)', display: 'none',
      })
      document.documentElement.append(pointer)
      document.addEventListener('mousemove', event => {
        pointer.style.display = 'block'; pointer.style.left = event.clientX + 'px'; pointer.style.top = event.clientY + 'px'
      }, true)
      document.addEventListener('mousedown', () => { pointer.style.background = '#14b8a677'; pointer.style.scale = '1.35' }, true)
      document.addEventListener('mouseup', () => { pointer.style.background = '#76ebe640'; pointer.style.scale = '1' }, true)
      document.addEventListener('pointermove', event => {
        if (event.pointerType === 'touch') {
          pointer.style.display = 'block'; pointer.style.left = event.clientX + 'px'; pointer.style.top = event.clientY + 'px'
        }
      }, true)
      document.addEventListener('pointerdown', event => {
        if (event.pointerType === 'touch') {
          pointer.style.display = 'block'; pointer.style.left = event.clientX + 'px'; pointer.style.top = event.clientY + 'px'
          pointer.style.background = '#14b8a677'; pointer.style.scale = '1.35'
        }
      }, true)
      document.addEventListener('pointerup', event => {
        if (event.pointerType === 'touch') { pointer.style.background = '#76ebe640'; pointer.style.scale = '1' }
      }, true)
    }
    if (document.documentElement) setup()
    else {
      const observer = new MutationObserver(() => { if (document.documentElement) { observer.disconnect(); setup() } })
      observer.observe(document, { childList: true })
    }
  })
  context.on('page', page => starts.set(page, performance.now()))
  return context
}

/** Start a real scene on the active page. Caption and pointer do not interact with the app. */
export async function scene(page: Page, title: string, duration = 6500) {
  if (new URL(page.url()).pathname !== '/laboratory/components') throw new Error('Recording left accepted Suite route')
  await page.evaluate(() => document.documentElement.setAttribute('data-demo-reveal', ''))
  const start = starts.get(page)
  const video = page.video()
  if (start === undefined || !video) throw new Error('Recording unavailable for selected page')
  const item = demoCase(base.info().title)
  const now = performance.now()
  const file = relative(demoRoot, await video.path()).replaceAll('\\', '/')
  // Legacy captions may carry old chapter numbers; the new manifest owns chapter ordering.
  const caption = title.replace(/^\d{2}\s*·\s*/, '')
  const viewport = page.viewportSize()
  if (!viewport) throw new Error('Recording viewport unavailable')
  appendFileSync(base.info().outputPath('scenes.jsonl'), JSON.stringify({
    seq: ++eventSequence, test: item.title, chapterId: item.chapterId, title: caption, file, viewport,
    at: now, offset: Math.max(0, (now - start) / 1000),
  }) + '\n')
  await page.waitForTimeout(duration)
}

export async function hold(page: Page, duration = 6500) {
  await page.waitForTimeout(duration)
}

export const test = base.extend({
  context: async ({ browser }, consume) => {
    const context = await demoContext(browser)
    try { await consume(context) } finally { await context.close() }
  },
  page: async ({ context }, consume, info) => {
    const page = await context.newPage()
    // Start markers are explicit in each demo. Repeated fixture setup/login is
    // recorded but may be trimmed; no meaningful action is accelerated.
    try { await consume(page) } finally {
      if (!page.isClosed()) await hold(page)
      appendFileSync(info.outputPath('scenes.jsonl'), JSON.stringify({
        seq: ++eventSequence, end: true, at: performance.now(), status: info.status, test: info.title,
      }) + '\n')
    }
  },
})
