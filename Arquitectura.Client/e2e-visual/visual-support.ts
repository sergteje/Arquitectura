import { test, type Page } from '@playwright/test'
import { createHash } from 'node:crypto'
import { appendFileSync, existsSync, mkdirSync, writeFileSync } from 'node:fs'
import { join, resolve } from 'node:path'

const artifact = resolve('visual-artifacts')
const sizes = [{ width: 1440, height: 900 }, { width: 768, height: 1024 }, { width: 390, height: 844 }]
const named = /^[a-z0-9][a-z0-9-]{2,100}$/

function requireDisposableCi() {
  const sql = process.env.CI_SQL_CONTAINER
  if (process.env.RUN_LAB_VISUAL_CAPTURE !== '1' || process.env.CI !== 'true'
      || process.env.RUN_ORG_BROWSER_INTEGRATION !== '1' || process.env.VITE_API_URL !== 'http://localhost:8080'
      || process.env.ASPNETCORE_ENVIRONMENT !== 'Development' || process.env.ASPNETCORE_URLS !== 'http://localhost:8080'
      || !sql || !/^[a-f0-9]{12,64}$/i.test(sql) || sql !== process.env.AUTH_RECOVERY_E2E_SQL_CONTAINER
      || !/^Server=localhost,1433;Database=Arquitectura;/i.test(process.env.ConnectionStrings__DefaultConnection ?? '')
      || !/^[a-f0-9]{40}$/i.test(process.env.VISUAL_BASE_SHA ?? '')
      || !/^[a-f0-9]{40}$/i.test(process.env.GITHUB_SHA ?? ''))
    throw new Error('Visual capture requires the exact disposable localhost CI fixture')
  mkdirSync(join(artifact, 'screens'), { recursive: true })
}

async function settle(page: Page) {
  await page.evaluate(async () => {
    await document.fonts.ready
    const short = document.getAnimations().filter(animation => {
      const endTime = animation.effect?.getComputedTiming().endTime
      return animation.playState === 'running' && typeof endTime === 'number' && Number.isFinite(endTime) && endTime <= 700
    })
    await Promise.race([Promise.allSettled(short.map(animation => animation.finished)), new Promise<void>(resolve => setTimeout(resolve, 750))])
    await new Promise<void>(resolve => requestAnimationFrame(() => requestAnimationFrame(() => resolve())))
  })
}

async function metrics(page: Page) {
  return page.evaluate(() => {
    const doc = document.documentElement
    type Rgba = [number, number, number, number]
    const ctx = document.createElement('canvas').getContext('2d', { willReadFrequently: true })
    const round = (n: number) => Math.round(n * 100) / 100
    const box = (el: Element) => {
      const r = el.getBoundingClientRect()
      return { x: round(r.x), y: round(r.y), width: round(r.width), height: round(r.height) }
    }
    const visible = (el: Element) => {
      const r = el.getBoundingClientRect()
      const style = getComputedStyle(el)
      return r.width > 0 && r.height > 0 && style.visibility !== 'hidden' && style.display !== 'none'
    }
    const first = (selector: string) => Array.from(document.querySelectorAll(selector)).find(visible)
    const rgba = (css: string): Rgba | null => {
      if (!ctx || !CSS.supports('color', css)) return null
      ctx.clearRect(0, 0, 1, 1)
      ctx.fillStyle = css
      ctx.fillRect(0, 0, 1, 1)
      const p = ctx.getImageData(0, 0, 1, 1).data
      return [p[0], p[1], p[2], p[3] / 255]
    }
    const over = (front: Rgba, back: Rgba): Rgba => {
      const alpha = front[3] + back[3] * (1 - front[3])
      if (alpha === 0) return [0, 0, 0, 0]
      return [
        (front[0] * front[3] + back[0] * back[3] * (1 - front[3])) / alpha,
        (front[1] * front[3] + back[1] * back[3] * (1 - front[3])) / alpha,
        (front[2] * front[3] + back[2] * back[3] * (1 - front[3])) / alpha,
        alpha,
      ]
    }
    const background = (el: Element | null): { color: Rgba | null; reason: string | null } => {
      let front: Rgba = [0, 0, 0, 0]
      for (let node = el; node; node = node.parentElement) {
        const s = getComputedStyle(node)
        if (s.opacity !== '1') return { color: null, reason: 'element-opacity' }
        if (s.backgroundImage !== 'none' && front[3] < 0.999)
          return { color: null, reason: 'background-image-or-gradient' }
        if (s.backdropFilter !== 'none' && front[3] < 0.999)
          return { color: null, reason: 'backdrop-filter' }
        const color = rgba(s.backgroundColor)
        if (!color) return { color: null, reason: 'unsupported-color' }
        front = over(front, color)
        if (front[3] >= 0.999) return { color: front, reason: null }
      }
      return { color: null, reason: 'background-not-opaque' }
    }
    const luminance = (p: Rgba) => {
      const channel = (v: number) => { const x = v / 255; return x <= 0.04045 ? x / 12.92 : ((x + 0.055) / 1.055) ** 2.4 }
      return 0.2126 * channel(p[0]) + 0.7152 * channel(p[1]) + 0.0722 * channel(p[2])
    }
    const ratio = (a: Rgba, b: Rgba) => {
      const x = luminance(a), y = luminance(b)
      return round((Math.max(x, y) + 0.05) / (Math.min(x, y) + 0.05))
    }
    const sample = (name: string, el: Element, pseudo?: string) => {
      const s = getComputedStyle(el, pseudo)
      const fg = rgba(s.color)
      const bg = background(el)
      const parent = background(el.parentElement)
      const border = rgba(getComputedStyle(el).borderTopColor)
      return { name, color: s.color, backgroundColor: getComputedStyle(el).backgroundColor,
        effectiveBackground: bg.color, unavailableReason: bg.reason,
        textRatio: fg && bg.color ? ratio(over(fg, bg.color), bg.color) : null,
        fontSize: s.fontSize, fontWeight: s.fontWeight,
        borderColor: getComputedStyle(el).borderTopColor,
        borderWidth: getComputedStyle(el).borderTopWidth,
        borderAgainstParentRatio: border && parent.color ? ratio(over(border, parent.color), parent.color) : null,
        ...box(el) }
    }
    // Static selectors only. No DOM text, input values, URLs/query/fragment, session or network material.
    const probes = [
      ['page-heading','main h1, main h2, main [role=heading]'],
      ['secondary-text','main .text-muted-foreground'],
      ['primary-action','button[type=submit], main button[data-variant=default]'],
      ['button','main button'],
      ['input','main input:not([type=hidden]):not([type=checkbox])'],
      ['alert','[role=alert]'],
      ['grid-header','[data-data-grid] th'],
      ['grid-cell','[data-data-grid] td[data-column-key]'],
      ['grid-selected-row','[data-data-grid] tr[data-state=selected]'],
      ['grid-edit','button[aria-label="Editar"],button[aria-label="Edit"]'],
      ['grid-delete','button[aria-label="Eliminar"],button[aria-label="Delete"]'],
    ] as const
    const contrast = probes.flatMap(([label, selector]) => {
      const el = first(selector)
      return el ? [sample(label, el)] : []
    })
    const input = first('main input[placeholder]')
    if (input) contrast.push(sample('placeholder', input, '::placeholder'))
    const controls = Array.from(document.querySelectorAll('button, input:not([type=hidden]), select, textarea, a[href], [role=button], [role=separator]')).filter(visible)
    const undersized = controls.filter(el => { const r = el.getBoundingClientRect(); return r.width < 24 || r.height < 24 })
    // Raw counts are diagnostic, not WCAG conformance (inline/native control and spacing exceptions are not evaluated).
    const overlays = Array.from(document.querySelectorAll('[role=dialog], [role=alertdialog], [role=menu]')).filter(visible).map(el => {
      const b = box(el)
      return { role: el.getAttribute('role'), ...b, scrollHeight: el.scrollHeight, clientHeight: el.clientHeight,
        withinViewport: b.x >= -1 && b.y >= -1 && b.x+b.width <= doc.clientWidth+1 && b.y+b.height <= doc.clientHeight+1 }
    })
    const gridScroll = Array.from(document.querySelectorAll('[data-data-grid] table')).filter(visible).map(table => {
      let p = table.parentElement
      while (p && p !== document.body && !['auto','scroll'].includes(getComputedStyle(p).overflowX)) p = p.parentElement
      return p ? { ...box(p), clientWidth: p.clientWidth, scrollWidth: p.scrollWidth, clientHeight: p.clientHeight,
        scrollHeight: p.scrollHeight, scrollLeft: p.scrollLeft, scrollTop: p.scrollTop } : null
    })
    const importScroll = Array.from(document.querySelectorAll('[role="region"][aria-label="Vista previa de importación"],[role="region"][aria-label="Import preview"]')).filter(visible).map(el => ({
      ...box(el), clientWidth: el.clientWidth, scrollWidth: el.scrollWidth, scrollLeft: el.scrollLeft, overflowX: getComputedStyle(el).overflowX,
    }))
    const active = document.activeElement
    const focusStyle = active ? getComputedStyle(active) : null
    const rawPreference = localStorage.getItem('theme')
    return {
      viewport: { width: window.innerWidth, height: window.innerHeight }, document: {
        clientWidth: doc.clientWidth, scrollWidth: doc.scrollWidth, clientHeight: doc.clientHeight,
        scrollHeight: doc.scrollHeight, scrollX: window.scrollX, scrollY: window.scrollY,
        horizontalOverflow: doc.scrollWidth > doc.clientWidth,
      },
      locale: doc.lang === 'en-US' ? 'en-US' : doc.lang === 'es-ES' ? 'es-ES' : 'other',
      theme: doc.classList.contains('dark') ? 'dark' as const : 'light' as const,
      colorScheme: getComputedStyle(doc).colorScheme,
      systemTheme: matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' as const : 'light' as const,
      preference: rawPreference === 'dark' || rawPreference === 'light' ? rawPreference : 'system',
      route: location.pathname.replace(/\/\d+(?=\/|$)/g, '/:id'),
      focus: active && focusStyle ? { tag: active.tagName, role: active.getAttribute('role'),
        outlineStyle: focusStyle.outlineStyle, outlineWidth: focusStyle.outlineWidth,
        outlineColor: focusStyle.outlineColor, boxShadow: focusStyle.boxShadow, ...box(active) } : null,
      targets: { visible: controls.length, rawUnder24px: undersized.length },
      overlays, gridScroll, importScroll, contrast,
    }
  })
}

export async function capture(page: Page, scene: string) {
  requireDisposableCi()
  if (!named.test(scene)) throw new Error('Invalid visual scene identifier')
  const url = new URL(page.url())
  if (url.origin !== 'http://localhost:5173') throw new Error('Only localhost app pages may be captured')
  await settle(page)
  const m = await metrics(page)
  const stem = `${scene}--${m.viewport.width}x${m.viewport.height}--${m.locale}--${m.theme}--os-${m.systemTheme}`
  const file = 'screens/' + stem + '.png'
  const output = join(artifact, file)
  if (existsSync(output)) throw new Error('Duplicate visual capture: ' + stem)
  // No automatic traces/video/failure screenshots. Redact even disposable
  // credential/email/token fields and visible credential-shaped text.
  const mask = [
    page.locator('input[type=password], input[type=email], input[autocomplete="email"], input[autocomplete*="password"], input[autocomplete="one-time-code"], input[id*="password" i], input[name*="password" i], input[id*="token" i], input[name*="token" i], input[aria-label*="token" i], textarea[id*="token" i], textarea[name*="token" i]'),
    page.getByText(/[A-Z0-9._%+-]+@[A-Z0-9.-]+\.[A-Z]{2,}/i),
    page.getByText(/\b[a-f0-9]{64}\b/i),
    page.getByText(/\beyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\b/),
  ]
  const png = await page.screenshot({ animations: 'disabled', caret: 'hide', mask, maskColor: '#838A90', fullPage: false, scale: 'css' })
  writeFileSync(output, png)
  appendFileSync(join(artifact, 'captures.jsonl'), JSON.stringify({
    scene, test: test.info().title, file, sha256: createHash('sha256').update(png).digest('hex'),
    source: process.env.VISUAL_BASE_SHA, harness: process.env.GITHUB_SHA, browser: page.context().browser()?.version(), ...m,
  }) + '\n')
  return m
}

export async function captureResponsive(page: Page, scene: string) {
  requireDisposableCi()
  const initial = page.viewportSize()
  if (!initial) throw new Error('Explicit viewport required')
  const before = await metrics(page)
  const systems: ('light' | 'dark')[] = before.preference === 'system'
    ? [before.systemTheme, before.systemTheme === 'light' ? 'dark' : 'light']
    : [before.systemTheme]
  try {
    for (const system of systems) {
      await page.emulateMedia({ colorScheme: system })
      const expected = before.preference === 'system' ? system : before.theme
      await page.waitForFunction(theme => document.documentElement.classList.contains('dark') === (theme === 'dark'), expected)
      for (const size of sizes) {
        await page.setViewportSize(size)
        await capture(page, scene)
      }
    }
  } finally {
    await page.emulateMedia({ colorScheme: before.systemTheme })
    await page.setViewportSize(initial)
    await page.waitForFunction(theme => document.documentElement.classList.contains('dark') === (theme === 'dark'), before.theme)
  }
}

export function recordMetric(name: string, metric: unknown) {
  requireDisposableCi()
  if (!named.test(name)) throw new Error('Invalid metric identifier')
  writeFileSync(join(artifact, name + '.json'), JSON.stringify(metric, null, 2) + '\n')
}
