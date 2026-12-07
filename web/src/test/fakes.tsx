import type { ReactNode } from 'react'
import type { ApiClient } from '../api/client'
import type { SearchResponseDto } from '../api/dto'
import { toSearchResult } from '../api/mappers'
import { ApiClientProvider } from '../hooks/ApiClientProvider'

/** A real search response from the API for "hobbit dixon" (trimmed to two results). */
export const hobbitDixonDto: SearchResponseDto = {
  query: 'hobbit dixon',
  ai_assisted: false,
  reranked: false,
  best_match: true,
  interpretation: [{ title: null, author: null, year: null, keywords: [], free_terms: ['hobbit', 'dixon'], source: 'literal' }],
  results: [
    {
      title: 'The Hobbit',
      author: 'J.R.R. Tolkien',
      first_publish_year: 1990,
      explanation: 'Exact title match; Charles Dixon is listed as an adaptor, not the author; J.R.R. Tolkien is the primary author.',
      subtitle: null,
      match_tier: 'exact_title_contributor',
      tier: 2,
      primary_authors: [{ name: 'J.R.R. Tolkien', key: 'OL26320A' }],
      contributors: [{ name: 'Charles Dixon', role: 'adaptor' }, { name: 'David Wenzel', role: 'illustrator' }],
      work_key: 'OL219602W',
      open_library_url: 'https://openlibrary.org/works/OL219602W',
      cover_url: 'https://covers.openlibrary.org/b/id/8406766-M.jpg',
    },
    {
      title: 'Bilbo le Hobbit, tome 1',
      author: 'Charles Dixon',
      first_publish_year: 2001,
      explanation: 'Title contains "hobbit"; Charles Dixon is the primary author.',
      subtitle: null,
      match_tier: 'near_title',
      tier: 3,
      primary_authors: [{ name: 'Charles Dixon', key: 'OL2453782A' }],
      contributors: [],
      work_key: 'OL14925974W',
      open_library_url: 'https://openlibrary.org/works/OL14925974W',
      cover_url: null,
    },
  ],
}

export const hobbitDixon = toSearchResult(hobbitDixonDto)

/** An ApiClient whose methods are vi.fn() mocks; override any of them. */
export function fakeClient(overrides: Partial<ApiClient> = {}): ApiClient {
  return {
    search: vi.fn(async () => hobbitDixon),
    rankingRules: vi.fn(async () => ({ tiers: [], withinTierOrder: [] })),
    about: vi.fn(async () => {
      throw new Error('not stubbed')
    }),
    status: vi.fn(async () => ({ api: 'live' as const, gemini: 'live' as const, openLibrary: 'live' as const, checkedAt: new Date(0) })),
    ...overrides,
  }
}

/** Wraps hooks/components under test in a provider holding `client`. */
export function withClient(client: ApiClient) {
  return ({ children }: { children: ReactNode }) => <ApiClientProvider client={client}>{children}</ApiClientProvider>
}

/** A Response, as fetch would return it. */
export function jsonResponse(body: unknown, status = 200, headers: Record<string, string> = {}): Response {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json', ...headers } })
}
