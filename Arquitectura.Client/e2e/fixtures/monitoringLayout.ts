import { expect, type Locator, type Page } from '@playwright/test'

/** Actual route/dialog stays within the viewport; only its declared table may scroll horizontally. */
export async function assertMonitoringReflow(page: Page, panel: Locator, tableViewport?: Locator) {
  const previous = page.viewportSize()
  try {
    for (const viewport of [{ width: 390, height: 844 }, { width: 768, height: 900 }, { width: 1440, height: 900 }]) {
      await page.setViewportSize(viewport)
      await expect(panel).toBeVisible()
      await expect.poll(() => page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth))
        .toBe(true)
      await expect.poll(() => panel.evaluate(element => {
        const bounds = element.getBoundingClientRect()
        return bounds.left >= -1 && bounds.right <= document.documentElement.clientWidth + 1
      })).toBe(true)
      if (viewport.width === 390 && tableViewport) {
        await expect.poll(() => tableViewport.evaluate(element => element.scrollWidth > element.clientWidth)).toBe(true)
        await tableViewport.focus()
        await expect(tableViewport).toBeFocused()
      }
    }
  } finally {
    if (previous) await page.setViewportSize(previous)
  }
}
