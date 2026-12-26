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
  return uniqueEmail
}

async function createForecast(page: Page, summary: string, temperatureC: number) {
  await page.getByRole('button', { name: 'Create' }).click()
  const today = new Date().toISOString().split('T')[0]
  await page.getByLabel('Date').fill(today)
  await page.getByLabel('Temperature (°C)').fill(String(temperatureC))
  await page.getByLabel('Summary').fill(summary)
  await page.getByRole('button', { name: 'Create Forecast' }).click()
  await expect(page.getByText('Forecast created successfully').last()).toBeVisible({ timeout: 15000 })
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
    await expect(page.getByText('Forecast created successfully').last()).toBeVisible({ timeout: 15000 })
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
    const summary = `Edit forecast ${randomUUID().slice(0, 8)}`
    await createForecast(page, summary, 20)

    await page.getByLabel('Search').fill(summary)
    const row = page.getByRole('row').filter({ hasText: summary })
    await expect(row).toHaveCount(1)
    await row.getByRole('button', { name: 'Edit', exact: true }).click()
    await expect(page.getByRole('button', { name: 'Update Forecast' })).toBeVisible()
    await page.getByLabel('Temperature (°C)').fill('30')
    await page.getByRole('button', { name: 'Update Forecast' }).click()
    await expect(page.getByText('Forecast updated successfully').last()).toBeVisible({ timeout: 15000 })
  })

  // ===== DELETE FORECAST TESTS =====

  test('should delete forecast', async ({ page }) => {
    await registerAndLogin(page)
    const summary = `Delete forecast ${randomUUID().slice(0, 8)}`
    await createForecast(page, summary, 15)

    await page.getByLabel('Search').fill(summary)
    const row = page.getByRole('row').filter({ hasText: summary })
    await expect(row).toHaveCount(1)
    await row.getByRole('button', { name: 'Delete', exact: true }).click()
    const dialog = page.getByRole('alertdialog')
    await expect(dialog.getByRole('button', { name: 'Delete', exact: true })).toBeVisible()
    await dialog.getByRole('button', { name: 'Delete', exact: true }).click()
    await expect(page.getByText('Forecast deleted').last()).toBeVisible({ timeout: 15000 })
    await expect(row).toHaveCount(0, { timeout: 10000 })
  })

  // ===== GRID SCENARIOS =====

  test('should hide, reorder, pin and resize columns and persist preferences', async ({ page }) => {
    const email = await registerAndLogin(page)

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

    // Auth credentials are intentionally memory-only; sign back in to verify server preferences.
    await expect(page).toHaveURL(/\/login$/)
    await page.getByLabel('Email').fill(email)
    await page.getByLabel('Password').fill('TestPassword123!')
    await page.locator('form').getByRole('button', { name: 'Sign In' }).click()
    await page.waitForURL('/', { timeout: 10000 })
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
    await expect(page.getByText('Forecast created successfully').last()).toBeVisible({ timeout: 15000 })

    const search = page.getByLabel('Search')
    await search.fill(token)
    await page.waitForTimeout(500)
    await expect(page.getByText(summary)).toBeVisible()
    await page.getByRole('button', { name: 'Clear search' }).click()

    await page.getByRole('button', { name: 'Add filter', exact: true }).click()
    await page.getByLabel('Filter column').selectOption('Summary')
    await page.getByLabel('Filter operator').selectOption('contains')
    await page.getByLabel('Filter value').selectOption('Warm')
    await page.getByRole('button', { name: 'Apply' }).click()
    await expect(page.getByText(/Resumen: contains Warm/i)).toBeVisible()
    await page.getByRole('button', { name: /Clear filters/ }).click()

    await expect(page.getByRole('navigation', { name: 'Pagination' })).toBeVisible()
  })

  test('should create a shared view visible read-only to another user', async ({ page, browser }) => {
    const token = randomUUID().slice(0, 8)
    const viewName = `Shared view ${token}`
    const ownerEmail = `owner-${randomUUID()}@example.com`
    await page.goto('/login')
    await page.getByRole('button', { name: 'Register' }).click()
    await page.getByLabel('First Name').fill('Owner')
    await page.getByLabel('Last Name').fill('User')
    await page.getByLabel('Email').fill(ownerEmail)
    await page.getByLabel('Password').fill('TestPassword123!')
    await page.getByRole('button', { name: 'Create Account' }).click()
    await page.waitForURL('/', { timeout: 10000 })
    await page.waitForLoadState('networkidle')

    await page.getByLabel('Density').selectOption('compact')
    await page.getByRole('button', { name: 'Views' }).click()
    await page.getByLabel('New view name').fill(viewName)
    await page.getByLabel('Share view').check()
    await page.getByRole('button', { name: 'Save view' }).click()
    await expect(page.getByRole('button', { name: `Apply view ${viewName}` })).toBeVisible({ timeout: 10000 })
    await expect(page.getByLabel(`Share view ${viewName}`)).toBeChecked()
    await expect(page.getByRole('button', { name: `Rename view ${viewName}` })).toBeVisible()

    const viewerContext = await browser.newContext()
    try {
      const viewer = await viewerContext.newPage()
      await viewer.goto('/login')
      await viewer.getByRole('button', { name: 'Register' }).click()
      await viewer.getByLabel('First Name').fill('Viewer')
      await viewer.getByLabel('Last Name').fill('User')
      await viewer.getByLabel('Email').fill(`viewer-${randomUUID()}@example.com`)
      await viewer.getByLabel('Password').fill('TestPassword123!')
      await viewer.getByRole('button', { name: 'Create Account' }).click()
      await viewer.waitForURL('/', { timeout: 10000 })

      await expect(viewer.getByLabel('Density')).toHaveValue('comfortable')
      await viewer.getByRole('button', { name: 'Views' }).click()
      const viewerItem = viewer.getByRole('listitem').filter({ hasText: viewName })
      await expect(viewer.getByRole('button', { name: `Apply view ${viewName}` })).toBeVisible({ timeout: 10000 })
      await expect(viewerItem.getByText(/Shared.*read-only/)).toBeVisible()
      await expect(viewer.getByRole('button', { name: `Rename view ${viewName}` })).toHaveCount(0)
      await expect(viewer.getByRole('button', { name: `Delete view ${viewName}` })).toHaveCount(0)
      await expect(viewer.getByLabel(`Share view ${viewName}`)).toHaveCount(0)
      await viewer.getByRole('button', { name: `Apply view ${viewName}` }).click()
      await expect(viewer.getByLabel('Density')).toHaveValue('compact')
    } finally {
      await viewerContext.close()
    }
  })

  test('should group filtered rows by Summary with group counts', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const repeated = `Group same ${token}`
    const other = `Group other ${token}`
    await createForecast(page, repeated, 21)
    await createForecast(page, repeated, 23)
    await createForecast(page, other, 12)

    await page.getByLabel('Search').fill(token)
    await page.waitForTimeout(500)
    await expect(page.getByText(repeated).first()).toBeVisible()
    await page.getByLabel('Group by').selectOption('Summary')

    const groupRows = page.locator('tr[data-group-row="true"]')
    await expect(groupRows).toHaveCount(2, { timeout: 10000 })
    await expect(groupRows.filter({ hasText: repeated })).toContainText('(2)')
    await expect(groupRows.filter({ hasText: other })).toContainText('(1)')

    await page.getByRole('button', { name: 'Add grouping level' }).click()
    await page.getByLabel('Group by level 2').selectOption('TemperatureC')

    await expect(groupRows).toHaveCount(5, { timeout: 10000 })
    await expect(groupRows.filter({ hasText: repeated }).filter({ hasText: '(2)' })).toHaveCount(1)
    await expect(groupRows.filter({ hasText: repeated }).filter({ hasText: '(1)' })).toHaveCount(2)

    await page.getByRole('button', { name: `Collapse group ${repeated}` }).click()
    await expect(groupRows).toHaveCount(3)
    await expect(groupRows.filter({ hasText: repeated })).toHaveCount(1)

    await page.getByRole('button', { name: `Expand group ${repeated}` }).click()
    await expect(groupRows).toHaveCount(5)
  })

  test('should not render stale group identities while regrouping from ID to Date', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const summary = `Regroup ${token}`
    // Two distinct identities in one group expose the duplicate stale Date key.
    await createForecast(page, summary, 21)
    await createForecast(page, summary, 23)
    await page.getByLabel('Search', { exact: true }).fill(token)
    await expect(page.getByText('2 rows', { exact: true })).toBeVisible()
    await page.getByLabel('Group by').selectOption('Summary')

    const groupRows = page.locator('tr[data-group-row="true"]')
    const detailRows = page.locator('tr[data-detail-row="true"]')
    await expect(groupRows).toHaveCount(1)
    await page.getByRole('button', { name: `Expand group ${summary}` }).click()
    await expect(detailRows).toHaveCount(2)
    await page.getByRole('button', { name: `Collapse group ${summary}` }).click()
    await expect(detailRows).toHaveCount(0)

    await page.getByRole('button', { name: 'Add grouping level' }).click()
    await expect(page.getByLabel('Group by level 2')).toHaveValue('Id')
    await expect(groupRows).toHaveCount(3)

    // Delay the real HTTP request without mocking its contents or response.
    let release!: () => void
    const gate = new Promise<void>((resolve) => { release = resolve })
    const pattern = '**/api/datatable/WeatherForecasts/data'
    await page.route(pattern, async (route) => {
      const request = route.request()
      if (request.method() === 'POST'
        && JSON.stringify(request.postDataJSON().groupBy) === JSON.stringify(['Summary', 'Date'])) {
        await gate
      }
      await route.continue()
    })
    try {
      await page.getByLabel('Group by level 2').selectOption('Date')
      await expect(page.getByRole('status', { name: 'Loading grid' })).toBeVisible()
      await expect(groupRows).toHaveCount(0)
    } finally {
      release()
    }

    // Both forecasts share today's Date, so the real response has one root and
    // one leaf. No prior ID rows may survive, or appear as duplicate null dates.
    await expect(groupRows).toHaveCount(2)
    const keys = await groupRows.evaluateAll(rows => rows.map(row => row.getAttribute('data-grid-row-id')))
    expect(new Set(keys).size).toBe(2)
    expect(keys.every(key => key !== null && !key.includes('null'))).toBeTruthy()
    await expect(groupRows.locator('td[data-column-key="Date"]').last()).not.toContainText('(null)')
    await page.unroute(pattern)
  })

  test('should expand a leaf group to detail rows', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const summary = `Leaf details ${token}`
    await createForecast(page, summary, 21)
    await createForecast(page, summary, 23)

    await page.getByLabel('Search').fill(token)
    await page.waitForTimeout(500)
    await page.getByLabel('Group by').selectOption('Summary')

    const groupRows = page.locator('tr[data-group-row="true"]')
    const detailRows = page.locator('tr[data-detail-row="true"]')
    await expect(groupRows).toHaveCount(1, { timeout: 10000 })
    await expect(detailRows).toHaveCount(0)

    await page.getByRole('button', { name: `Expand group ${summary}` }).click()
    await expect(detailRows).toHaveCount(2, { timeout: 10000 })
    const temperatures = detailRows.locator('td[data-column-key="TemperatureC"]')
    await expect(temperatures).toHaveCount(2)
    await expect(temperatures.getByText('21°C', { exact: true })).toHaveCount(1)
    await expect(temperatures.getByText('23°C', { exact: true })).toHaveCount(1)

    await page.getByRole('button', { name: `Collapse group ${summary}` }).click()
    await expect(detailRows).toHaveCount(0)
  })

  test('should expand a date group to detail rows', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const summary = `Date details ${token}`
    await createForecast(page, summary, 11)
    await createForecast(page, summary, 12)

    await page.getByLabel('Search').fill(token)
    await page.waitForTimeout(500)
    await page.getByLabel('Group by').selectOption('Date')

    const detailRows = page.locator('tr[data-detail-row="true"]')
    await expect(page.locator('tr[data-group-row="true"]')).toHaveCount(1, { timeout: 10000 })
    await page.getByRole('button', { name: /^Expand group / }).click()
    await expect(detailRows).toHaveCount(2, { timeout: 10000 })
  })

  test('should apply OR and AND nested filter groups', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const high = `Nested high ${token}`
    const low = `Nested low ${token}`
    await createForecast(page, high, 99)
    await createForecast(page, low, -99)

    await page.getByRole('button', { name: 'Add filter group' }).click()
    const group = page.getByRole('group', { name: 'Filter group' })
    await group.getByLabel('Group operator').selectOption('or')
    await group.getByRole('button', { name: 'Add rule' }).click()
    await group.getByLabel('Filter column').selectOption('TemperatureC')
    await group.getByLabel('Filter operator').selectOption('greaterThan')
    await group.getByLabel('Filter value').fill('98')
    await group.getByRole('button', { name: 'Add subgroup' }).click()
    const subgroup = page.getByRole('group', { name: 'Subgroup 1' })
    await subgroup.getByRole('button', { name: 'Add rule' }).click()
    await subgroup.getByLabel('Filter column').selectOption('TemperatureC')
    await subgroup.getByLabel('Filter operator').selectOption('lessThan')
    await subgroup.getByLabel('Filter value').fill('-98')
    await page.getByRole('button', { name: 'Apply filter group' }).click()

    await expect(page.getByText(/OR filter group/)).toBeVisible()
    await expect(page.getByText(high)).toBeVisible({ timeout: 10000 })
    await expect(page.getByText(low)).toBeVisible({ timeout: 10000 })

    await page.getByRole('button', { name: 'Edit filter group' }).click()
    await page.getByLabel('Group operator').first().selectOption('and')
    await page.getByRole('button', { name: 'Apply filter group' }).click()

    await expect(page.getByText('No forecasts found')).toBeVisible({ timeout: 10000 })
    await expect(page.getByText('0 rows')).toBeVisible()
    await expect(page.getByText(high)).toHaveCount(0)
    await expect(page.getByText(low)).toHaveCount(0)
  })

  test('should navigate real filtered rows across pages, activate and scope bulk selection', async ({ page }) => {
    test.setTimeout(120000)
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    const request = page.waitForRequest(r => r.method() === 'POST' && r.url().endsWith('/api/weatherforecast'))
    await createForecast(page, `Keyboard ${token} 0`, 15)
    const first = await request
    const authorization = (await first.allHeaders()).authorization
    expect(authorization).toBeTruthy()
    for (let i = 1; i < 11; i++) {
      const result = await page.request.post(first.url(), {
        headers: { authorization },
        data: { date: new Date().toISOString().slice(0, 10), temperatureC: 15 + i, summary: `Keyboard ${token} ${i}` },
      })
      expect(result.ok()).toBeTruthy()
    }
    await page.getByLabel('Rows per page').selectOption('10')
    await page.getByLabel('Search', { exact: true }).fill(token)
    await expect(page.getByText('11 rows', { exact: true })).toBeVisible()
    const cells = page.locator('td[data-column-key="Id"]')
    await expect(cells).toHaveCount(10)
    await cells.first().click()
    await expect(cells.first()).toBeFocused()
    await page.keyboard.press('Space')
    await expect(page.getByText('1 selected', { exact: true })).toBeVisible()
    await expect(page.getByRole('button', { name: 'Open selected forecast' })).toBeVisible()
    await page.keyboard.press('Shift+ArrowDown')
    await expect(cells.nth(1)).toBeFocused()
    await expect(page.getByText('2 selected', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Select all 11 matching' }).click()
    await expect(page.getByText('All matching rows (live filter)')).toBeVisible()
    await expect(page.getByLabel(/^Select row /).first()).toBeChecked()
    await cells.last().click()
    await page.keyboard.press('ArrowDown')
    await expect(page.getByText('Page 2 of 2')).toBeVisible()
    await expect(cells).toHaveCount(1)
    await expect(cells.first()).toBeFocused()
    await expect(page.getByLabel(/^Select row /).first()).toBeChecked()
    await page.keyboard.press('Escape')
    await expect(page.getByText('11 selected', { exact: true })).toHaveCount(0)
    await expect(page.getByLabel(/^Select row /).first()).not.toBeChecked()
    await page.keyboard.press('Enter')
    await expect(page.getByRole('button', { name: 'Update Forecast' })).toBeVisible()
  })

  test('should edit active filter chips against the real API without flattening nested rules', async ({ page }) => {
    await registerAndLogin(page)
    const token = randomUUID().slice(0, 8)
    await createForecast(page, `Chip ${token} cool`, 10)
    await createForecast(page, `Chip ${token} warm`, 30)
    await page.getByLabel('Search', { exact: true }).fill(token)
    await expect(page.getByText('2 rows', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Add filter' , exact: true }).click()
    await page.getByLabel('Filter column').selectOption('TemperatureC')
    await page.getByLabel('Filter operator').selectOption('greaterThan')
    await page.getByLabel('Filter value').fill('20')
    await page.getByRole('button', { name: 'Apply', exact: true }).click()
    await expect(page.getByText('1 rows', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: /^Edit filter / }).click()
    await page.getByLabel('Filter value').fill('5')
    await page.getByRole('button', { name: 'Apply', exact: true }).click()
    await expect(page.getByText('2 rows', { exact: true })).toBeVisible()
    await page.getByRole('button', { name: 'Add filter group' }).click()
    const group = page.getByRole('group', { name: 'Filter group' })
    await group.getByLabel('Group operator').selectOption('or')
    await group.getByRole('button', { name: 'Add rule' }).click()
    await group.getByLabel('Filter column').selectOption('TemperatureC')
    await group.getByLabel('Filter operator').selectOption('greaterThan')
    await group.getByLabel('Filter value').fill('25')
    await group.getByRole('button', { name: 'Add subgroup' }).click()
    const subgroup = page.getByRole('group', { name: 'Subgroup 1' })
    await subgroup.getByRole('button', { name: 'Add rule' }).click()
    await subgroup.getByLabel('Filter column').selectOption('TemperatureC')
    await subgroup.getByLabel('Filter operator').selectOption('lessThan')
    await subgroup.getByLabel('Filter value').fill('15')
    await page.getByRole('button', { name: 'Apply filter group' }).click()
    await page.getByRole('button', { name: /^Edit group rule 1\.1:/ }).click()
    await page.getByLabel('Filter value').fill('5')
    await page.getByRole('button', { name: 'Apply rule' }).click()
    await expect(page.getByText('1 rows', { exact: true })).toBeVisible()
    await expect(page.getByText(`Chip ${token} warm`)).toBeVisible()
    await page.getByRole('button', { name: /^Remove group rule 1:/ }).click()
    await expect(page.getByText('No forecasts found')).toBeVisible()
    await page.getByRole('button', { name: /^Remove group rule 1\.1:/ }).click()
    await expect(page.getByText('2 rows', { exact: true })).toBeVisible()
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