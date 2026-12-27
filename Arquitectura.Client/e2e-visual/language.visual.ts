// Recording-only fixture copy from e2e/language.spec.ts at 7d2c44aab793509cc3ecfc33e787dfb4ef3028f5; assertions unchanged.
import { capture, captureResponsive } from './visual-support'
import { test, expect } from '@playwright/test'
import { goModule } from '../e2e/fixtures/organizationFixture'
import { randomUUID } from 'node:crypto'

test.use({ trace: 'off', screenshot: 'off', video: 'off' })

test('es/en switches real login, metadata and dirty editor without changing user input', async ({ page, context }) => {
  test.setTimeout(60_000)
  await page.goto('/login')
  await page.getByRole('combobox', { name: 'Idioma' }).selectOption('en-US')
  await expect(page.locator('html')).toHaveAttribute('lang', 'en-US')
  await expect(page.getByLabel('Email address')).toBeVisible(); await captureResponsive(page, "language-login-en")
  await page.getByRole('button', { name: 'Sign up' }).click()
  await page.getByLabel('First name').fill('Language')
  await page.getByLabel('Last name').fill('Fixture')
  await page.getByLabel('Email address').fill(`language-${randomUUID()}@example.invalid`)
  await page.getByLabel('Password').fill(`Fixture-${randomUUID()}!7a`)
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByRole('heading', { name: 'Home', exact: true })).toBeVisible()
  await goModule(page, '/laboratory/weather')
  await expect(page.getByRole('heading', { name: 'Weather forecasts' })).toBeVisible()
  // Create a neutral fixture so metadata assertions never depend on earlier tests.
  const savedSummary = 'Original fixture ' + randomUUID()
  await page.getByRole('button', { name: 'Create', exact: true }).click()
  await page.getByRole('dialog').getByLabel('Summary', { exact: true }).fill(savedSummary)
  await page.getByRole('button', { name: 'Create forecast' }).click()
  await expect(page.getByText('Forecast created successfully')).toBeVisible()
  await expect(page.getByRole('columnheader', { name: /Temperature \(°C\)/ })).toBeVisible()
  await page.getByLabel('Search', { exact: true }).fill(savedSummary)
  await expect(page.getByText(savedSummary, { exact: true })).toBeVisible(); await captureResponsive(page, "language-weather-en")
  await page.getByRole('button', { name: 'Create', exact: true }).click()
  const draft = 'Texto original, do not translate'
  await page.getByRole('dialog').getByLabel('Summary', { exact: true }).fill(draft)

  // A second tab changes only the presentation preference. The first tab's dirty
  // form and authentication state remain intact.
  const other = await context.newPage()
  try {
    await other.goto('/login')
    await expect(other.locator('html')).toHaveAttribute('lang', 'en-US')
    await other.getByRole('combobox', { name: 'Language' }).selectOption('es-ES')
    await expect(page.locator('html')).toHaveAttribute('lang', 'es-ES')
    await expect(page.getByRole('dialog').getByLabel('Resumen', { exact: true })).toHaveValue(draft)
    await expect(page.getByText('Hay cambios sin guardar.')).toBeVisible(); await capture(page, "language-dirty-es")
    await page.getByRole('dialog').getByRole('button', { name: 'Cancelar' }).click()
    await expect(page.getByRole('alertdialog')).toBeVisible()
    await page.getByRole('button', { name: 'Descartar cambios' }).click()
    await expect(page.getByRole('columnheader', { name: /Temperatura \(°C\)/ })).toBeVisible()
    await expect(page.getByLabel('Buscar', { exact: true })).toHaveValue(savedSummary)
    await expect(page.getByText(savedSummary, { exact: true })).toBeVisible()
    await other.reload()
    await expect(other.locator('html')).toHaveAttribute('lang', 'es-ES')
    await expect(other.getByLabel('Correo electrónico')).toBeVisible()
  } finally { await other.close() }
})
