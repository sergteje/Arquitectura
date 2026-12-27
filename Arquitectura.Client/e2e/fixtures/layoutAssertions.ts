import { expect, type Locator, type Page } from '@playwright/test'

/** Actual page and the owning panel must fit; vertical scrolling is allowed. */
export async function expectResponsiveRegion(page: Page, region: Locator) {
  const previous = page.viewportSize()
  if (!previous) throw new Error('Expected measurable viewport')
  try {
    for (const viewport of [
      { width: 390, height: 844 },
      { width: 768, height: 1024 },
      { width: 1440, height: 900 },
    ]) {
      await page.setViewportSize(viewport)
      await expect(region).toBeVisible()
      await expect.poll(async () => {
        const box = await region.boundingBox()
        return !!box && box.x >= 0 && box.x + box.width <= viewport.width + 1
          && await region.evaluate(element => element.scrollWidth <= element.clientWidth + 1)
          && await page.evaluate(() => document.documentElement.scrollWidth <= document.documentElement.clientWidth)
      }, { message: 'Region and document fit viewport ' + viewport.width }).toBe(true)
    }
  } finally {
    await page.setViewportSize(previous)
  }
}
