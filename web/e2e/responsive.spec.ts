import { expect, test } from '@playwright/test'
import { mockApi } from './support/mockApi'

// The standing requirement from the plan: usable from a 320 px phone to a desktop, with no
// sideways scrolling and nothing escaping its panel.
const WIDTHS = [320, 375, 768, 1280]

for (const width of WIDTHS) {
  test.describe(`at ${width} px wide`, () => {
    test.use({ viewport: { width, height: 900 } })

    test('nothing scrolls sideways or escapes its panel', async ({ page }) => {
      await mockApi(page)
      await page.goto('/?q=hobbit%20dixon')
      await expect(page.locator('ol.results > li')).toHaveCount(5)

      const scrollWidth = await page.evaluate(() => document.documentElement.scrollWidth)
      expect(scrollWidth).toBeLessThanOrEqual(width)

      const hero = await page.locator('.hero').boundingBox()
      const button = await page.getByRole('button', { name: 'Search', exact: true }).boundingBox()
      expect(button!.x + button!.width).toBeLessThanOrEqual(hero!.x + hero!.width + 0.5)

      for (const card of await page.locator('.card').all()) {
        const box = (await card.boundingBox())!
        expect(box.x).toBeGreaterThanOrEqual(0)
        expect(box.x + box.width).toBeLessThanOrEqual(width + 0.5)
      }
    })

    test('the ranking rules fit on screen', async ({ page }) => {
      await mockApi(page)
      await page.goto('/?q=hobbit%20dixon')

      await page.getByRole('button', { name: 'How results are ranked' }).click()

      const dialog = page.getByRole('dialog', { name: 'How results are ranked' })
      await expect(dialog).toBeVisible()
      const box = (await dialog.locator('.lg-modal-card').boundingBox())!
      expect(box.x).toBeGreaterThanOrEqual(0)
      expect(box.x + box.width).toBeLessThanOrEqual(width + 0.5)
    })
  })
}
