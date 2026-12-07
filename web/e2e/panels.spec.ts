import { expect, test } from '@playwright/test'
import { mockApi } from './support/mockApi'

test.describe('ranking rules, usage and about', () => {
  test('a tier badge opens the ladder at that tier', async ({ page }) => {
    await mockApi(page)
    await page.goto('/?q=hobbit%20dixon')

    await page.getByRole('button', { name: /^Tier 2/ }).first().click()

    const dialog = page.getByRole('dialog', { name: 'How results are ranked' })
    await expect(dialog).toBeVisible()
    await expect(dialog.getByRole('button', { name: /Exact title \+ contributor/ })).toHaveAttribute('aria-expanded', 'true')
    await expect(dialog.getByText('This result')).toBeVisible()
    await expect(dialog.getByRole('button', { name: /Exact title \+ primary author/ })).toHaveAttribute('aria-expanded', 'false')
  })

  test('steps expand to show the rule, and an example can be searched directly', async ({ page }) => {
    const log = await mockApi(page)
    await page.goto('/?q=hobbit%20dixon')
    await page.getByRole('button', { name: 'How results are ranked' }).click()
    const dialog = page.getByRole('dialog', { name: 'How results are ranked' })

    await dialog.getByRole('button', { name: /Author only/ }).click()
    await expect(dialog.getByRole('region', { name: 'Tier 4 details' })).toContainText('most widely published works')

    await dialog.getByRole('button', { name: 'dickens', exact: true }).click()

    await expect(dialog).toBeHidden()
    await expect(page).toHaveURL(/\?q=dickens$/)
    expect(log.requests.at(-1)?.query).toBe('dickens')
  })

  test('usage & limits shows the server’s real limits', async ({ page }) => {
    await mockApi(page, {
      about: {
        json: {
          name: 'Find That Book', version: '1.0.0', author: 'Justin Neft', repository_url: 'https://github.com/jj0629/infoTrack-homework',
          ai: { provider: 'Gemini', model: 'gemini-3.5-flash-lite', configured: true },
          limits: { max_query_length: 200, max_results: 5, search_budget_seconds: 10, rate_limit: { enabled: true, permit_limit: 120, window_seconds: 60 } },
        },
      },
    })
    await page.goto('/')

    await page.getByRole('button', { name: 'Usage & limits' }).click()

    const dialog = page.getByRole('dialog', { name: 'Usage & limits' })
    await expect(dialog).toContainText('Queries can be up to 200 characters')
    await expect(dialog).toContainText('You can search up to 120 times every 60 seconds')
  })

  test('about names the author, the model in use and links to the source', async ({ page }) => {
    await mockApi(page)
    await page.goto('/')

    await page.getByRole('button', { name: 'About' }).click()

    const dialog = page.getByRole('dialog', { name: 'About Find That Book' })
    await expect(dialog).toContainText('Justin Neft')
    await expect(dialog).toContainText('gemini-3.5-flash-lite')
    await expect(dialog.getByRole('link', { name: /Source on GitHub/ })).toHaveAttribute('href', 'https://github.com/jj0629/infoTrack-homework')

    // "Done" (not "Close"): the modal's own ✕ button is already labelled "Close".
    await dialog.getByRole('button', { name: 'Done' }).click()
    await expect(dialog).toBeHidden()
  })
})
