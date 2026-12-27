import { expect, type Locator, type Page } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { randomUUID } from 'node:crypto'
import { goModule } from '../e2e/fixtures/organizationFixture'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

const pairs: [string, string, number][] = [
  ['foreground', 'background', 4.5], ['card-foreground', 'card', 4.5],
  ['muted-foreground', 'background', 4.5], ['muted-foreground', 'card', 4.5],
  ['muted-foreground', 'muted', 4.5], ['primary', 'primary-foreground', 4.5],
  ['primary-hover', 'primary-foreground', 4.5], ['primary', 'card', 4.5],
  ['accent-foreground', 'accent', 4.5], ['secondary-foreground', 'secondary', 4.5],
  ['destructive', 'card', 4.5], ['destructive', 'background', 4.5],
  ['destructive-action', 'destructive-foreground', 4.5],
  ['destructive-hover', 'destructive-foreground', 4.5],
  ['destructive', 'destructive-muted', 4.5], ['success', 'success-muted', 4.5],
  ['warning', 'warning-muted', 4.5], ['info', 'info-muted', 4.5],
  ['input', 'card', 3], ['input', 'background', 3], ['ring', 'card', 3], ['ring', 'background', 3],
]

/** Test the rendered stylesheet, including the actual CSS custom properties resolved on html. */
async function expectTheme(page: Page, mode: 'light' | 'dark') {
  await expect(page.locator('html')).toHaveCSS('color-scheme', mode)
  const ratios = await page.evaluate(pairs => {
    const style = getComputedStyle(document.documentElement)
    const luminance = (token: string) => {
      const value = style.getPropertyValue('--color-' + token).trim()
      const hex = /^#[0-9a-f]{3}$/i.test(value) ? '#' + value.slice(1).split('').map(digit => digit + digit).join('') : value
      if (!/^#[0-9a-f]{6}$/i.test(hex)) throw new Error('Missing or non-sRGB token: ' + token)
      const channels = [1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16) / 255)
        .map(n => n <= 0.04045 ? n / 12.92 : ((n + 0.055) / 1.055) ** 2.4)
      return channels[0] * 0.2126 + channels[1] * 0.7152 + channels[2] * 0.0722
    }
    return pairs.map(([fg, bg]) => {
      const a = luminance(fg)
      const b = luminance(bg)
      return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)
    })
  }, pairs)
  for (const [i, [fg, bg, minimum]] of pairs.entries()) {
    expect(ratios[i], mode + ': ' + fg + ' / ' + bg).toBeGreaterThanOrEqual(minimum)
  }
  await expect(page.locator('body')).toHaveCSS('background-color', mode === 'dark' ? 'rgb(17, 28, 36)' : 'rgb(243, 246, 245)')
}

async function expectContrast(foreground: Locator, background: Locator, minimum: number, property: 'color' | 'borderTopColor' = 'color') {
  const color = await foreground.evaluate((node, property) => getComputedStyle(node)[property], property)
  const bg = await background.evaluate(node => getComputedStyle(node).backgroundColor)
  const luminance = (rgb: string) => {
    const channels = rgb.match(/^rgb\((\d+), (\d+), (\d+)\)$/)?.slice(1).map(Number)
    if (!channels) throw new Error('Expected opaque sRGB, received ' + rgb)
    const values = channels.map(n => n / 255).map(n => n <= 0.04045 ? n / 12.92 : ((n + 0.055) / 1.055) ** 2.4)
    return values[0] * 0.2126 + values[1] * 0.7152 + values[2] * 0.0722
  }
  const a = luminance(color), b = luminance(bg)
  expect((Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05)).toBeGreaterThanOrEqual(minimum)
}

/** Actual active Sonner toast must follow the resolved theme, not the OS. */
async function expectToastTheme(page: Page, mode: 'light' | 'dark', message: string) {
  const toaster = page.locator('[data-sonner-toaster]')
  await expect(toaster).toHaveAttribute('data-sonner-theme', mode)
  const toast = toaster.locator('[data-sonner-toast][data-front="true"]').filter({ hasText: message })
  await expect(toast).toBeVisible()
  await expect.poll(() => toast.evaluate(element => {
    const channels = getComputedStyle(element).backgroundColor.match(/^rgb\((\d+), (\d+), (\d+)\)$/)?.slice(1).map(Number)
    if (!channels) return null
    return channels.reduce((a, b) => a + b, 0) / 3 < 128 ? 'dark' : 'light'
  })).toBe(mode)
  await expectContrast(toast, toast, 4.5)
}

test('explicit theme overrides opposite OS and persists; reset follows system again', async ({ page }) => {
  await page.emulateMedia({ colorScheme: 'light' })
  await page.goto('/login')
  await scene(page, "Tema explícito claro con sistema claro")
  await expectTheme(page, 'light')
  await page.getByRole('button', { name: 'Cambiar tema' }).click()
  await scene(page, "Tema oscuro explícito aunque el sistema sea claro")
  await expectTheme(page, 'dark')
  await page.reload()
  await expectTheme(page, 'dark')
  await scene(page, "Tema persistente · sistema opuesto")
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.getByRole('button', { name: 'Cambiar tema' }).click()
  await expectTheme(page, 'light')
  await page.reload()
  await expectTheme(page, 'light')
  // ThemeToggle currently offers a two-way explicit choice. Removing the preference restores system.
  await scene(page, "Tema · restablecer preferencia y seguir al sistema")
  await page.evaluate(() => localStorage.removeItem('theme'))
  await page.reload()
  await expectTheme(page, 'dark')
  await page.emulateMedia({ colorScheme: 'light' })
  await expectTheme(page, 'light')
})

test('real renderer, forms and destructive actions follow the selected theme independently of OS', async ({ page }) => {
  test.setTimeout(900_000)
  await page.emulateMedia({ colorScheme: 'light' })
  await page.goto('/login')
  await page.getByRole('button', { name: 'Cambiar tema' }).click()
  await expectTheme(page, 'dark')
  await scene(page, "Tema oscuro · registro y formulario real")
  await page.getByRole('button', { name: 'Registrarse' }).click()
  await page.getByLabel('Nombre').fill('Theme')
  await page.getByLabel('Apellidos').fill('Fixture')
  await page.getByLabel('Correo electrónico').fill(`theme-${randomUUID()}@example.invalid`)
  await page.getByLabel('Contraseña').fill(`Fixture-${randomUUID()}!7a`)
  await page.getByRole('button', { name: 'Crear cuenta' }).click()
  await expect(page.getByRole('heading', { name: 'Inicio', exact: true })).toBeVisible()
  await goModule(page, '/laboratory/weather')
  await scene(page, "Tema oscuro · acción, formulario y aviso real")
  const summary = 'Theme fixture ' + randomUUID()
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill(summary)
  await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('27')
  await page.getByRole('button', { name: 'Crear pronóstico' }).click()
  await expectToastTheme(page, 'dark', 'Pronóstico creado correctamente')
  await page.getByLabel('Buscar', { exact: true }).fill(summary)
  const row = page.getByRole('row').filter({ hasText: summary })
  await expect(row).toBeVisible()
  const edit = row.getByRole('button', { name: 'Editar', exact: true })
  const color = () => edit.evaluate(node => getComputedStyle(node).color)
  await page.mouse.move(0, 0)
  // Compare settled computed CSS rather than intermediate transition frames.
  await page.addStyleTag({ content: '* { transition-duration: 0s !important; }' })
  const darkColor = await color()
  await page.emulateMedia({ colorScheme: 'dark' })
  await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => resolve())))
  expect(await color()).toBe(darkColor)
  await page.getByRole('button', { name: 'Cambiar tema' }).click()
  await expectTheme(page, 'light')
  await expect.poll(color).not.toBe(darkColor)
  await scene(page, "Tema claro con sistema oscuro")
  const lightColor = await color()
  // The OS remains dark here. A fresh real toast exercises light explicitly,
  // rather than testing an empty toaster or relying on an expired dark toast.
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  await page.getByRole('dialog').getByLabel('Resumen', { exact: true }).fill('Second theme fixture ' + randomUUID())
  await page.getByRole('dialog').getByLabel('Temperatura (°C)', { exact: true }).fill('27')
  await page.getByRole('button', { name: 'Crear pronóstico' }).click()
  await expectToastTheme(page, 'light', 'Pronóstico creado correctamente')
  await page.emulateMedia({ colorScheme: 'light' })
  await page.evaluate(() => new Promise<void>(resolve => requestAnimationFrame(() => resolve())))
  expect(await color()).toBe(lightColor)

  for (const mode of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme: mode === 'light' ? 'dark' : 'light' })
    if (mode === 'dark') await page.getByRole('button', { name: 'Cambiar tema' }).click()
    await scene(page, "Tema · foco visible, validación y acción destructiva")
    await expectTheme(page, mode)
    await page.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
    const dialog = page.getByRole('dialog', { name: 'Cambiar contraseña' })
    const input = dialog.getByLabel('Contraseña actual', { exact: true })
    await expectContrast(input, input, 3, 'borderTopColor')
    await input.focus()
    await page.keyboard.press('Tab')
    const newPassword = dialog.getByLabel('Nueva contraseña', { exact: true })
    await expect(newPassword).toBeFocused()
    expect(await newPassword.evaluate(node => node.matches(':focus-visible') && getComputedStyle(node).boxShadow !== 'none')).toBe(true)
    await expectContrast(dialog.getByRole('button', { name: 'Cambiar contraseña', exact: true }),
      dialog.getByRole('button', { name: 'Cambiar contraseña', exact: true }), 4.5)
    await input.fill('unused')
    await dialog.getByLabel('Nueva contraseña', { exact: true }).fill('DifferentPass1')
    await dialog.getByLabel('Confirmar nueva contraseña', { exact: true }).fill('DifferentPass2')
    await dialog.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
    const alert = dialog.getByRole('alert')
    await expect(alert).toHaveText('Las contraseñas nuevas no coinciden.')
    await expectContrast(alert, alert, 4.5)
    await dialog.getByRole('button', { name: 'Cancelar' }).click()
    await page.getByRole('button', { name: 'Mis sesiones', exact: true }).click()
    const sessions = page.getByRole('dialog', { name: 'Mis sesiones' })
    const revoke = sessions.getByRole('button', { name: 'Revocar todas las sesiones' })
    await expect(revoke).toBeEnabled()
    await expectContrast(revoke, revoke, 4.5)
    await revoke.hover()
    await expect(revoke).toHaveCSS('background-color', mode === 'dark' ? 'rgb(255, 208, 212)' : 'rgb(152, 29, 38)')
    await expectContrast(revoke, revoke, 4.5)
    await page.keyboard.press('Escape')
    await expect(sessions).not.toBeVisible()
  }
})
