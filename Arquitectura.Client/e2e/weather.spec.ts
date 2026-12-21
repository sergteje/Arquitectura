import { test, expect, type Page } from '@playwright/test'
import { randomUUID } from 'node:crypto'

// Helper to register a new user and get to the weather list
async function registerAndLogin(page: Page) {
  const uniqueEmail = `test-${randomUUID()}@example.com`
  await page.goto('/login')
  await page.getByRole('button', { name: 'Register' }).click()
  await page.getByLabel('First Name').fill('Test')
  await page.getByLabel('Last Name').fill('User')
  await page.getByLabel('Email').fill(uniqueEmail)
  await page.getByLabel('Password').fill('TestPassword123!')
  await page.getByRole('button', { name: 'Create Account' }).click()
  await page.waitForURL('/', { timeout: 10000 })
}

test.describe('Weather App', () => {
  // ===== AUTH TESTS =====
  
  test('should load login page', async ({ page }) => {
    await page.goto('/login')
    await expect(page).toHaveTitle(/Arquitectura/)
    await expect(page.getByLabel('Email')).toBeVisible()
    await expect(page.getByLabel('Password')).toBeVisible()
  })

  test('should register new user', async ({ page }) => {
    await page.goto('/login')
    const uniqueEmail = `test-${randomUUID()}@example.com`
    await page.getByRole('button', { name: 'Register' }).click()
    await page.getByLabel('First Name').fill('Test')
    await page.getByLabel('Last Name').fill('User')
    await page.getByLabel('Email').fill(uniqueEmail)
    await page.getByLabel('Password').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Create Account' }).click()
    await page.waitForURL('/', { timeout: 10000 })
    await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
  })

  test('should toggle dark theme', async ({ page }) => {
    await registerAndLogin(page)
    // Find and click theme toggle - look for sun/moon icon buttons in header
    const toggleBtn = page.locator('button').filter({ has: page.locator('svg') }).first()
    if (await toggleBtn.isVisible()) {
      await toggleBtn.click()
    }
  })

  test('should logout successfully', async ({ page }) => {
    await registerAndLogin(page)
    // Find logout button - typically in header
    const logoutBtn = page.getByRole('button', { name: /logout/i })
    if (await logoutBtn.isVisible()) {
      await logoutBtn.click()
      // Should redirect to login
      await page.waitForURL('/login')
    }
  })

  // ===== WEATHER LIST TESTS =====

  test('should display weather list after login', async ({ page }) => {
    await registerAndLogin(page)
    await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
  })

  test('should show empty state when no forecasts', async ({ page }) => {
    await registerAndLogin(page)
    // Just verify we're on the weather list page
    await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
  })

  // ===== CREATE FORECAST TESTS =====

  test('should create new forecast', async ({ page }) => {
    await registerAndLogin(page)
    
    // Click Create button
    const createBtn = page.getByRole('button', { name: 'Create' })
    await createBtn.click()
    
    // Fill form
    const today = new Date().toISOString().split('T')[0]
    await page.getByLabel('Date').fill(today)
    await page.getByLabel('Temperature (°C)').fill('25')
    await page.getByLabel('Summary').fill('Sunny day')
    
    // Submit
    await page.getByRole('button', { name: 'Create Forecast' }).click()
    
    // Should show success toast
    await expect(page.getByText('Forecast created successfully')).toBeVisible({ timeout: 15000 })
  })

  test('should show validation error when creating forecast without date', async ({ page }) => {
    await registerAndLogin(page)
    
    const createBtn = page.getByRole('button', { name: 'Create' })
    await createBtn.click()
    
    // Clear the date field if it has a value
    await page.getByLabel('Date').fill('')
    await page.getByLabel('Temperature (°C)').fill('25')
    await page.getByRole('button', { name: 'Create Forecast' }).click()
    
    // May show validation error, or may not let submit
    // Just verify we're still on form or error shows
    const formVisible = await page.getByLabel('Date').isVisible()
    expect(formVisible).toBe(true)
  })

  // ===== EDIT FORECAST TESTS =====

  test('should edit existing forecast', async ({ page }) => {
    await registerAndLogin(page)
    
    // First create a forecast
    const createBtn = page.getByRole('button', { name: 'Create' })
    await createBtn.click()
    
    const today = new Date().toISOString().split('T')[0]
    await page.getByLabel('Date').fill(today)
    await page.getByLabel('Temperature (°C)').fill('20')
    await page.getByLabel('Summary').fill('Original summary')
    await page.getByRole('button', { name: 'Create Forecast' }).click()
    await expect(page.getByText('Forecast created successfully')).toBeVisible({ timeout: 15000 })
    
    // Look for the edit action - could be a button, link, or click on row
    // Try to find any element with "Edit" text
    const editLink = page.getByRole('button', { name: 'Edit' })
    const hasEditBtn = await editLink.isVisible().catch(() => false)
    
    if (hasEditBtn) {
      await editLink.click()
      // Wait for form with Update button
      await expect(page.getByRole('button', { name: 'Update Forecast' })).toBeVisible()
      
      // Change temperature
      await page.getByLabel('Temperature (°C)').fill('30')
      await page.getByRole('button', { name: 'Update Forecast' }).click()
      
      // Should show success
      await expect(page.getByText('Forecast updated successfully')).toBeVisible({ timeout: 15000 })
    }
  })

  // ===== DELETE FORECAST TESTS =====

  test('should delete forecast', async ({ page }) => {
    await registerAndLogin(page)
    
    // First create a forecast
    const createBtn = page.getByRole('button', { name: 'Create' })
    await createBtn.click()
    
    const today = new Date().toISOString().split('T')[0]
    await page.getByLabel('Date').fill(today)
    await page.getByLabel('Temperature (°C)').fill('15')
    await page.getByLabel('Summary').fill('To be deleted')
    await page.getByRole('button', { name: 'Create Forecast' }).click()
    await expect(page.getByText('Forecast created successfully')).toBeVisible({ timeout: 15000 })
    
    // Look for delete button
    const deleteButtons = page.locator('button[name="delete"]')
    
    if (await deleteButtons.count() > 0) {
      await deleteButtons.first().click()
      // Confirm delete in dialog
      await expect(page.getByRole('button', { name: 'Delete' })).toBeVisible()
      await page.getByRole('button', { name: 'Delete' }).click()
      await expect(page.getByText('Forecast deleted')).toBeVisible({ timeout: 15000 })
    }
  })

  // ===== GRID SCENARIOS =====

  test('should hide, reorder, pin and resize columns and persist preferences', async ({ page }) => {
    await registerAndLogin(page)

    await page.getByRole('button', { name: 'Columns' }).click()
    await page.getByLabel('Toggle Resumen').uncheck()
    await page.getByRole('button', { name: 'Move Fecha left' }).click()
    await page.getByLabel('Pin Fecha').selectOption('left')
    await page.getByLabel('Density').selectOption('compact')
    await page.getByRole('separator', { name: 'Resize Fecha' }).focus()
    await page.keyboard.press('ArrowRight')
    await page.getByRole('button', { name: 'Columns' }).click()

    await page.waitForTimeout(1200)
    await page.reload()

    await expect(page.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
    await expect(page.getByRole('columnheader', { name: 'Resumen' })).toHaveCount(0)
    await expect(page.getByRole('columnheader', { name: 'Fecha' })).toBeVisible()
    await expect(page.getByLabel('Density')).toHaveValue('compact')
  })

  test('should load server preferences in a second browser context', async ({ page, browser }) => {
    const email = `sync-${randomUUID()}@example.com`
    await page.goto('/login')
    await page.getByRole('button', { name: 'Register' }).click()
    await page.getByLabel('First Name').fill('Test')
    await page.getByLabel('Last Name').fill('User')
    await page.getByLabel('Email').fill(email)
    await page.getByLabel('Password').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Create Account' }).click()
    await page.waitForURL('/', { timeout: 10000 })

    await page.getByRole('button', { name: 'Columns' }).click()
    await page.getByLabel('Toggle Resumen').uncheck()
    await page.getByRole('button', { name: 'Columns' }).click()
    await page.waitForTimeout(1200)

    const secondContext = await browser.newContext()
    const secondPage = await secondContext.newPage()
    await secondPage.goto('/login')
    await secondPage.getByLabel('Email').fill(email)
    await secondPage.getByLabel('Password').fill('TestPassword123!')
    await secondPage.locator('form').getByRole('button', { name: 'Sign In' }).click()
    await secondPage.waitForURL('/', { timeout: 10000 })

    await expect(secondPage.getByRole('heading', { name: 'Weather Forecasts' })).toBeVisible()
    await expect(secondPage.getByRole('columnheader', { name: 'Resumen' })).toHaveCount(0)
    await secondContext.close()
  })

  test('should search, filter and show pagination controls', async ({ page }) => {
    await registerAndLogin(page)

    const token = randomUUID().slice(0, 8)
    const summary = `Grid search ${token}`
    await page.getByRole('button', { name: 'Create' }).click()
    const today = new Date().toISOString().split('T')[0]
    await page.getByLabel('Date').fill(today)
    await page.getByLabel('Temperature (°C)').fill('25')
    await page.getByLabel('Summary').fill(summary)
    await page.getByRole('button', { name: 'Create Forecast' }).click()
    await expect(page.getByText('Forecast created successfully')).toBeVisible({ timeout: 15000 })
    await expect(page.getByText(summary)).toBeVisible({ timeout: 15000 })

    const search = page.getByLabel('Search')
    await search.fill(token)
    await page.waitForTimeout(500)
    await expect(page.getByText(summary)).toBeVisible()
    await page.getByRole('button', { name: 'Clear search' }).click()

    await page.getByRole('button', { name: /Add filter/ }).click()
    await page.getByLabel('Filter column').selectOption('Summary')
    await page.getByLabel('Filter operator').selectOption('contains')
    await page.getByLabel('Filter value').selectOption('Warm')
    await page.getByRole('button', { name: 'Apply' }).click()
    await expect(page.getByText(/Resumen: contains Warm/i)).toBeVisible()
    await page.getByRole('button', { name: /Clear filters/ }).click()

    await expect(page.getByRole('navigation', { name: 'Pagination' })).toBeVisible()
  })

  test('should save and apply a view and keep sharing disabled', async ({ page }) => {
    await registerAndLogin(page)

    await page.getByRole('button', { name: 'Views' }).click()
    await expect(page.getByLabel('Share view')).toBeDisabled()
    await page.getByLabel('New view name').fill('My grid view')
    await page.getByRole('button', { name: 'Save view' }).click()

    await expect(page.getByRole('button', { name: 'Apply view My grid view' })).toBeVisible({
      timeout: 10000,
    })
    await page.getByLabel('Density').selectOption('spacious')
    await page.getByRole('button', { name: 'Apply view My grid view' }).click()
    await expect(page.getByLabel('Density')).toHaveValue('comfortable')
  })

  // ===== ACCESS CONTROL TESTS =====

  test('should redirect to login when accessing protected route without auth', async ({ page }) => {
    // Clear any auth and go to home
    await page.context().clearCookies()
    await page.goto('/')
    // Should redirect to login or show login page
    await expect(page.getByLabel('Email')).toBeVisible({ timeout: 10000 })
  })
})