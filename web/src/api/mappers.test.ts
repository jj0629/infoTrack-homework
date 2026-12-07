import { hobbitDixonDto } from '../test/fakes'
import { safeHttpsUrl, toSearchResult, toServiceStatus } from './mappers'

describe('toSearchResult', () => {
  it('maps the API response to camelCase models', () => {
    const result = toSearchResult(hobbitDixonDto)

    expect(result).toMatchObject({ query: 'hobbit dixon', aiAssisted: false, bestMatch: true })
    expect(result.interpretation[0]).toEqual({ title: null, author: null, year: null, keywords: [], freeTerms: ['hobbit', 'dixon'], inferred: false })
    expect(result.books[0]).toMatchObject({
      workKey: 'OL219602W',
      firstPublishYear: 1990,
      tier: 2,
      tierKey: 'exact_title_contributor',
      contributors: [{ name: 'Charles Dixon', role: 'adaptor' }, { name: 'David Wenzel', role: 'illustrator' }],
      coverUrl: 'https://covers.openlibrary.org/b/id/8406766-M.jpg',
    })
    expect(result.books[1].coverUrl).toBeNull()
  })
})

describe('safeHttpsUrl', () => {
  it.each([
    ['https://openlibrary.org/works/OL1W', 'https://openlibrary.org/works/OL1W'],
    ['javascript:alert(1)', null],
    ['http://example.com', null],
    ['not a url', null],
    [null, null],
  ])('%j → %j', (url, expected) => expect(safeHttpsUrl(url)).toBe(expected))
})

describe('toServiceStatus', () => {
  it('maps each state', () => {
    expect(toServiceStatus({ api: 'live', gemini: 'not_configured', open_library: 'no_connection', checked_at: '2026-12-06T23:46:22Z' }))
      .toEqual({ api: 'live', gemini: 'notConfigured', openLibrary: 'noConnection', checkedAt: new Date('2026-12-06T23:46:22Z') })
  })
})
