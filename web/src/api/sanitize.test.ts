import { checkQuery, cleanQuery, MAX_QUERY_LENGTH } from './sanitize'

describe('cleanQuery (same rules as the API)', () => {
  it.each([
    ['  tolkien   hobbit  ', 'tolkien hobbit'],
    ['tolkien\thobbit\n', 'tolkien hobbit'], // tabs and newlines are word breaks
    ['tolkien\u0000hobbit', 'tolkienhobbit'], // control characters are dropped
    ['a ​ b', 'a b'], // a zero-width space between spaces doesn't leave a double space
    ['‮evil', 'evil'], // bidi override dropped
    ['Brontë', 'Brontë'], // ordinary accents are kept
  ])('%j → %j', (raw, expected) => expect(cleanQuery(raw)).toBe(expected))
})

describe('checkQuery', () => {
  it('accepts a normal query', () => expect(checkQuery(' austen bennet ')).toEqual({ ok: true, query: 'austen bennet' }))

  it('rejects an empty or invisible-only query', () => {
    expect(checkQuery('   ')).toMatchObject({ ok: false, message: 'Enter a title, an author or some keywords.' })
    expect(checkQuery('​\u0000')).toMatchObject({ ok: false })
  })

  it('reports an over-long query instead of cutting it', () => {
    const check = checkQuery('a'.repeat(MAX_QUERY_LENGTH + 1))
    expect(check).toMatchObject({ ok: false, message: 'Queries can be at most 200 characters.' })
    expect(check.query).toHaveLength(MAX_QUERY_LENGTH + 1)
  })
})
