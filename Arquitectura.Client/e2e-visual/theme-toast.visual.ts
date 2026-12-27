import { expect, test, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'
import { fixtureEnabled, goModule, login, register } from '../e2e/fixtures/organizationFixture'
import { capture, recordMetric } from './visual-support'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

async function createAndMeasure(page: Page, mode: 'dark' | 'light') {
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  const dialog = page.getByRole('dialog')
  await dialog.getByLabel('Resumen', { exact: true }).fill('Visual Toast 267 ' + randomUUID())
  await dialog.getByLabel('Temperatura (°C)', { exact: true }).fill('27')
  await page.getByRole('button', { name: 'Crear pronóstico' }).click()
  const toaster = page.locator('[data-sonner-toaster]')
  await expect(toaster).toHaveAttribute('data-sonner-theme', mode)
  const toast = toaster.locator('[data-sonner-toast][data-front="true"]').filter({ hasText: 'Pronóstico creado correctamente' })
  await expect(toast).toBeVisible()
  await expect.poll(() => toast.evaluate(element => {
    const channels = getComputedStyle(element).backgroundColor.match(/^rgb\((\d+), (\d+), (\d+)\)$/)?.slice(1).map(Number)
    if (!channels) return null
    return channels.reduce((a, b) => a + b, 0) / 3 < 128 ? 'dark' : 'light'
  })).toBe(mode)
  const colors = await toast.evaluate(element => {
    const parse = (css: string) => {
      const channels = css.match(/^rgb\((\d+), (\d+), (\d+)\)$/)?.slice(1).map(Number)
      if (!channels) throw new Error('Expected opaque sRGB toast')
      return channels
    }
    const style = getComputedStyle(element)
    const foreground = parse(style.color), background = parse(style.backgroundColor)
    const lum = (ch: number[]) => {
      const c = ch.map(n => n / 255).map(n => n <= 0.04045 ? n / 12.92 : ((n + 0.055) / 1.055) ** 2.4)
      return c[0] * .2126 + c[1] * .7152 + c[2] * .0722
    }
    const a=lum(foreground), b=lum(background)
    return { foreground, background, ratio:(Math.max(a,b)+.05)/(Math.min(a,b)+.05) }
  })
  expect(colors.ratio).toBeGreaterThanOrEqual(4.5)
  await capture(page, mode === 'dark' ? 'visual-toast-dark-os-light' : 'visual-toast-light-os-dark')
  return { mode, ...colors }
}
test('real success toast follows explicit theme opposite OS', async ({ page }) => {
  test.skip(!fixtureEnabled, 'Requires disposable SQL service')
  const member = await register()
  await page.emulateMedia({ colorScheme: 'light' })
  await login(page, member)
  await goModule(page, '/laboratory/weather')
  await page.getByRole('button', { name: 'Cambiar tema' }).click()
  await expect(page.locator('html')).toHaveCSS('color-scheme', 'dark')
  await page.setViewportSize({ width: 390, height: 844 })
  const dark = await createAndMeasure(page, 'dark')
  await page.setViewportSize({ width: 1440, height: 900 })
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.getByRole('button', { name: 'Cambiar tema' }).click()
  await expect(page.locator('html')).toHaveCSS('color-scheme', 'light')
  await page.setViewportSize({ width: 390, height: 844 })
  const light = await createAndMeasure(page, 'light')
  recordMetric('toast-geometry', [dark, light])
})
