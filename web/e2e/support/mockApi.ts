import type { Page, Route } from '@playwright/test'
import about from '../fixtures/about.json' with { type: 'json' }
import rankingRules from '../fixtures/ranking-rules.json' with { type: 'json' }
import dickens from '../fixtures/search-dickens.json' with { type: 'json' }
import hobbitDixon from '../fixtures/search-hobbit-dixon.json' with { type: 'json' }
import tolkienHobbit from '../fixtures/search-tolkien-hobbit-illustrated-deluxe-1937.json' with { type: 'json' }

// Real responses recorded from the running API (see e2e/fixtures). Unknown queries get no results.
export const searches: Record<string, unknown> = {
  'hobbit dixon': hobbitDixon,
  'tolkien hobbit illustrated deluxe 1937': tolkienHobbit,
  dickens,
}

export type Reply =
  | { json: unknown; status?: number; headers?: Record<string, string> }
  | { unreachable: true } // the API can't be reached at all

export interface MockApiOptions {
  /** Replaces the search answer, e.g. an error or a modified result. */
  search?: (query: string, rerank: boolean) => Reply | undefined
  status?: Reply
  about?: Reply
  rules?: Reply
}

/** Everything the UI asked to search, in order. */
export interface SearchLog {
  requests: { query: string; rerank: boolean }[]
}

/**
 * Intercepts the page's API calls and answers them, like a healthy server by default. Covers from
 * covers.openlibrary.org are blocked so tests never touch the internet (cards show placeholders).
 */
export async function mockApi(page: Page, options: MockApiOptions = {}): Promise<SearchLog> {
  const log: SearchLog = { requests: [] }

  await page.route('https://covers.openlibrary.org/**', (route) => route.abort())

  await page.route('**/api/books/search?*', async (route) => {
    const url = new URL(route.request().url())
    const query = url.searchParams.get('q') ?? ''
    const rerank = url.searchParams.get('rerank') === 'true'
    log.requests.push({ query, rerank })

    const custom = options.search?.(query, rerank)
    if (custom) return reply(route, custom)

    const found = searches[query] as { reranked: boolean } | undefined
    const body = found
      ? { ...found, reranked: rerank }
      : { query, ai_assisted: true, reranked: false, best_match: false, interpretation: [], results: [] }
    return reply(route, { json: body })
  })

  await page.route('**/api/status', (route) =>
    reply(route, options.status ?? { json: { api: 'live', gemini: 'live', open_library: 'live', checked_at: '2026-12-06T12:00:00Z' } }),
  )
  await page.route('**/api/about', (route) => reply(route, options.about ?? { json: about }))
  await page.route('**/api/ranking-rules', (route) => reply(route, options.rules ?? { json: rankingRules }))

  return log
}

function reply(route: Route, r: Reply) {
  if ('unreachable' in r) {
    // What the Vite proxy (or nginx) answers when the API behind it is down: a bare 502.
    return route.fulfill({ status: 502, body: '' })
  }

  return route.fulfill({
    status: r.status ?? 200,
    contentType: r.status && r.status >= 400 ? 'application/problem+json' : 'application/json',
    headers: r.headers,
    body: JSON.stringify(r.json),
  })
}

/** A ProblemDetails error body, as the API returns. */
export function problem(status: number, title: string, detail?: string): Reply {
  return { status, json: { status, title, detail, trace_id: '4bf92f3577b34da6a3ce929d0e0e4736' } }
}
