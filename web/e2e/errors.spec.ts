import { expect, test } from '@playwright/test'
import { mockApi, problem, searches } from './support/mockApi'

test.describe('when things go wrong', () => {
  test('Open Library down: the message, a reference to report, and a working retry', async ({ page }) => {
    let down = true
    await mockApi(page, {
      search: () => (down ? problem(503, 'Book search is temporarily unavailable', 'Open Library isn’t responding right now.') : undefined),
    })
    await page.goto('/?q=hobbit%20dixon')

    const alert = page.locator('.panel[role=alert]')
    await expect(alert).toContainText('Book search is temporarily unavailable. Open Library isn’t responding right now.')
    await expect(alert).toContainText('Reference: 4bf92f3577b34da6a3ce929d0e0e4736')

    down = false
    await alert.getByRole('button', { name: 'Try again' }).click()
    await expect(page.getByRole('heading', { name: 'Best match' })).toBeVisible()
  })

  test('a search over its time budget asks to try again', async ({ page }) => {
    await mockApi(page, { search: () => problem(504, 'The search took too long', 'Please try again.') })

    await page.goto('/?q=dickens')

    await expect(page.locator('.panel[role=alert]')).toContainText('The search took too long. Please try again.')
  })

  test('rate limited: the retry waits out the Retry-After time', async ({ page }) => {
    await mockApi(page, { search: () => ({ ...problem(429, 'Too many searches'), headers: { 'Retry-After': '2' } }) })

    await page.goto('/?q=dickens')

    const retry = page.locator('.panel[role=alert]').getByRole('button')
    await expect(retry).toHaveText('Try again in 2s')
    await expect(retry).toBeDisabled()
    await expect(retry).toHaveText('Try again', { timeout: 5000 })
    await expect(retry).toBeEnabled()
  })

  test('API unreachable: a clear message, and every status shows no connection', async ({ page }) => {
    await mockApi(page, { search: () => ({ unreachable: true }), status: { unreachable: true } })

    await page.goto('/?q=dickens')

    await expect(page.locator('.panel[role=alert]')).toContainText('Can’t reach the Find That Book server.')
    for (const service of ['api', 'gemini', 'openLibrary']) {
      await expect(page.getByTestId(`status-${service}`)).toHaveAttribute('data-state', 'noConnection')
    }
  })

  test('without AI, results still come back, with a banner saying why they are simpler', async ({ page }) => {
    await mockApi(page, {
      search: () => ({ json: { ...(searches['hobbit dixon'] as object), ai_assisted: false } }),
      status: { json: { api: 'live', gemini: 'not_configured', open_library: 'live', checked_at: '2026-12-06T12:00:00Z' } },
    })

    await page.goto('/?q=hobbit%20dixon')

    await expect(page.getByRole('note')).toContainText('AI assistance isn’t set up on this server.')
    await expect(page.getByTestId('status-gemini')).toContainText('Not set up')
    await expect(page.getByRole('heading', { name: 'Best match' })).toBeVisible()
  })
})
