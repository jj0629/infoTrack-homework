import { expect, test } from '@playwright/test'
import { mockApi, searches } from './support/mockApi'

test.describe('searching', () => {
  test('an example search shows ranked results with explanations', async ({ page }) => {
    await mockApi(page)
    await page.goto('/')

    await page.getByRole('button', { name: 'tolkien hobbit illustrated deluxe 1937' }).click()

    await expect(page).toHaveURL(/\?q=tolkien\+hobbit\+illustrated\+deluxe\+1937$/)
    await expect(page.getByRole('heading', { name: 'Best match' })).toBeVisible()
    const first = page.locator('ol.results > li').first()
    await expect(first.getByRole('heading', { level: 3 })).toContainText('The Hobbit (1937)')
    await expect(first).toContainText('Tier 1 · Exact title + primary author')
    await expect(first).toContainText('first published in 1937, matching your year')
    await expect(first.getByRole('link', { name: /View on Open Library/ })).toHaveAttribute('href', 'https://openlibrary.org/works/OL27482W')
  })

  test('contributors are shown with their roles', async ({ page }) => {
    await mockApi(page)
    await page.goto('/?q=hobbit%20dixon')

    const first = page.locator('ol.results > li').first()
    await expect(first).toContainText('Tier 2 · Exact title + contributor')
    await expect(first).toContainText('Charles Dixon (adaptor)')
    await expect(first).toContainText('Charles Dixon is listed as an adaptor, not the author')
  })

  test('typing a search and pressing Enter', async ({ page }) => {
    const log = await mockApi(page)
    await page.goto('/')

    await page.getByRole('searchbox', { name: 'Search for a book' }).fill('  hobbit   dixon ')
    await page.keyboard.press('Enter')

    await expect(page.getByRole('heading', { name: 'Best match' })).toBeVisible()
    expect(log.requests).toEqual([{ query: 'hobbit dixon', rerank: false }]) // cleaned before sending
  })

  test('a link with a query searches straight away', async ({ page }) => {
    await mockApi(page)

    await page.goto('/?q=dickens')

    await expect(page.getByRole('searchbox')).toHaveValue('dickens')
    await expect(page.locator('ol.results > li')).toHaveCount(5)
  })

  test('the back button returns to the previous search', async ({ page }) => {
    await mockApi(page)
    await page.goto('/?q=hobbit%20dixon')
    await expect(page.getByRole('heading', { name: 'Best match' })).toBeVisible()

    await page.getByRole('button', { name: 'dickens' }).click()
    await expect(page.getByRole('searchbox')).toHaveValue('dickens')

    await page.goBack()
    await expect(page.getByRole('searchbox')).toHaveValue('hobbit dixon')
    await expect(page.locator('ol.results > li').first()).toContainText('Charles Dixon')
  })

  test('an empty search is explained, not sent', async ({ page }) => {
    const log = await mockApi(page)
    await page.goto('/')

    await page.getByRole('button', { name: 'Search', exact: true }).click()

    await expect(page.getByRole('alert')).toHaveText('Enter a title, an author or some keywords.')
    expect(log.requests).toHaveLength(0)
  })

  test('nothing found shows suggestions', async ({ page }) => {
    await mockApi(page)

    await page.goto('/?q=zzqx')

    await expect(page.getByText('No books found for “zzqx”.')).toBeVisible()
  })

  test('AI re-rank sends the setting and says when it was applied', async ({ page }) => {
    const log = await mockApi(page)
    await page.goto('/?q=hobbit%20dixon')
    await expect(page.getByRole('heading', { name: 'Best match' })).toBeVisible()

    await page.getByRole('switch', { name: 'Smarter ordering (AI re-rank)' }).click()

    await expect(page).toHaveURL(/rerank=true/)
    await expect(page.getByText('AI adjusted the order within tiers.')).toBeVisible()
    expect(log.requests.at(-1)).toEqual({ query: 'hobbit dixon', rerank: true })
  })

  test('the reading of the query is shown, with any inferred book', async ({ page }) => {
    await mockApi(page, {
      search: () => ({
        json: {
          ...(searches['hobbit dixon'] as object),
          interpretation: [
            { title: null, author: 'austen', year: null, keywords: [], free_terms: ['bennet'], source: 'literal' },
            { title: 'Pride and Prejudice', author: 'Jane Austen', year: null, keywords: [], free_terms: [], source: 'inferred' },
          ],
        },
      }),
    })

    await page.goto('/?q=austen%20bennet')

    await expect(page.getByText(/We read this as/)).toContainText('Author austen · Words bennet · Inferred Pride and Prejudice by Jane Austen')
  })
})
