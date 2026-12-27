import { expect, type Locator, type Page } from '@playwright/test'
import { test, scene, hold, demoContext } from './demo-support'
import { goModule, login, register } from '../e2e/fixtures/organizationFixture'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

const viewports = [
  { width: 390, height: 844 },
  { width: 768, height: 1024 },
  { width: 1440, height: 900 },
]

async function expectNoDocumentOverflow(page: Page) {
  expect(await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)).toBe(true)
}

async function expectDialogFits(page: Page, dialog: Locator) {
  await expect(dialog).toBeVisible()
  const viewport = page.viewportSize()
  const bounds = await dialog.boundingBox()
  if (!viewport || !bounds) throw new Error('Expected measurable dialog and viewport')
  expect(bounds.x).toBeGreaterThanOrEqual(0)
  expect(bounds.y).toBeGreaterThanOrEqual(0)
  expect(bounds.x + bounds.width).toBeLessThanOrEqual(viewport.width + 1)
  expect(bounds.y + bounds.height).toBeLessThanOrEqual(viewport.height + 1)
  await expect(dialog).toHaveCSS('overflow-y', 'auto')
}

test('login, register and recovery reflow without horizontal document scrolling or draft loss', async ({ page }) => {
  await page.setViewportSize(viewports[0])
  await page.goto('/login')
  await scene(page, "Móvil · alta y formulario sin desbordamiento")
  await page.getByRole('button', { name: 'Registrarse' }).click()
  const firstName = page.getByLabel('Nombre', { exact: true })
  const lastName = page.getByLabel('Apellidos', { exact: true })
  await firstName.fill('Fixture')
  for (const viewport of viewports) {
    await page.setViewportSize(viewport)
    await expectNoDocumentOverflow(page)
    await scene(page, "Formulario · reflujo de columnas y valores conservados")
    const first = await firstName.boundingBox(), last = await lastName.boundingBox()
    if (!first || !last) throw new Error('Expected two registration fields')
    if (viewport.width < 640) {
      expect(last.y).toBeGreaterThan(first.y)
      expect(first.height).toBeGreaterThanOrEqual(44)
    } else {
      expect(last.x).toBeGreaterThan(first.x)
    }
  }
  await page.setViewportSize(viewports[0])
  await scene(page, "Formulario móvil · idioma sin pérdida del borrador")
  await page.getByRole('combobox', { name: 'Idioma' }).selectOption('en-US')
  await expect(page.getByLabel('First name')).toHaveValue('Fixture')
  await expectNoDocumentOverflow(page)
  await page.getByRole('combobox', { name: 'Language' }).selectOption('es-ES')
  await page.getByRole('button', { name: 'Iniciar sesión', exact: true }).click()
  await scene(page, "Móvil · recuperación de acceso")
  await page.getByRole('button', { name: '¿Has olvidado tu contraseña?' }).click()
  await expect(page.getByLabel('Correo electrónico')).toBeVisible()
  await expect(page.getByRole('button', { name: 'Solicitar enlace' })).toBeVisible()
  await expectNoDocumentOverflow(page)
  await page.getByRole('button', { name: 'Volver al inicio de sesión' }).click()
  await expect(page.getByLabel('Contraseña')).toBeVisible()
})

test('real Weather and account dialogs fit each viewport with linked errors and dirty protection', async ({ page }) => {
  test.setTimeout(900_000)
  const account = await register()
  await page.setViewportSize(viewports[2])
  await login(page, account)
  await goModule(page, '/laboratory/weather')
  await scene(page, "Pronóstico · editor adaptable")
  await page.getByRole('button', { name: 'Crear', exact: true }).click()
  const dialog = page.getByRole('dialog')
  const date = dialog.getByLabel('Fecha', { exact: true })
  await expect(date).not.toHaveAttribute('aria-describedby', /.+/)
  for (const viewport of [...viewports, { width: 390, height: 430 }]) {
    await page.setViewportSize(viewport)
    await expectDialogFits(page, dialog)
  }
  await scene(page, "Validación accesible · error vinculado a la fecha")
  await date.fill('')
  await dialog.getByRole('button', { name: 'Crear pronóstico', exact: true }).click()
  await expect(date).toHaveAttribute('aria-invalid', 'true')
  await expect(date).toHaveAccessibleDescription('La fecha es obligatoria')
  await expect(dialog.getByRole('alert')).toHaveText('La fecha es obligatoria')
  await date.fill(new Date().toISOString().slice(0, 10))
  await expect(date).toHaveAttribute('aria-invalid', 'false')
  await expect(date).not.toHaveAttribute('aria-describedby', /.+/)
  await scene(page, "Borrador · seguir editando o descartar")
  const summary = dialog.getByLabel('Resumen', { exact: true })
  await summary.fill('Responsive draft')
  await dialog.getByRole('button', { name: 'Cancelar', exact: true }).click()
  const confirmation = page.getByRole('alertdialog')
  await expectDialogFits(page, confirmation)
  await confirmation.getByRole('button', { name: 'Seguir editando' }).click()
  await expect(summary).toHaveValue('Responsive draft')
  await dialog.getByRole('button', { name: 'Cancelar', exact: true }).click()
  await confirmation.getByRole('button', { name: 'Descartar cambios' }).click()
  await expect(dialog).not.toBeVisible()
  await page.setViewportSize(viewports[2])
  await scene(page, "Cuenta · formulario de contraseña adaptable")
  await page.getByRole('button', { name: 'Cambiar contraseña', exact: true }).click()
  const passwordDialog = page.getByRole('dialog', { name: 'Cambiar contraseña' })
  for (const viewport of viewports) {
    await page.setViewportSize(viewport)
    await expectDialogFits(page, passwordDialog)
  }
  const currentPassword = passwordDialog.getByLabel('Contraseña actual', { exact: true })
  await currentPassword.focus()
  await page.keyboard.press('Tab')
  await expect(passwordDialog.getByLabel('Nueva contraseña', { exact: true })).toBeFocused()
  await page.setViewportSize(viewports[0])
  await passwordDialog.getByRole('button', { name: 'Cancelar' }).click()
  await expect(passwordDialog).not.toBeVisible()
  await page.setViewportSize(viewports[2])
  await scene(page, "Cuenta · sesiones en móvil")
  await page.getByRole('button', { name: 'Mis sesiones', exact: true }).click()
  const sessions = page.getByRole('dialog', { name: 'Mis sesiones' })
  await page.setViewportSize(viewports[0])
  await expectDialogFits(page, sessions)
  await expect(sessions.getByRole('button', { name: 'Revocar todas las sesiones' })).toBeEnabled()
  await page.keyboard.press('Escape')
  await expect(sessions).not.toBeVisible()
})
