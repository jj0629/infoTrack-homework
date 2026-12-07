/** The API's limit. The server enforces it too; this is for instant feedback while typing. */
export const MAX_QUERY_LENGTH = 200

// Control characters (\0, ESC…) and invisible "format" characters (zero-width space, bidi overrides).
const INVISIBLE = /[\p{Cc}\p{Cf}]/gu

/**
 * Same rules as the API's QuerySanitizer: drop control and invisible characters, collapse
 * whitespace, trim. Doesn't truncate: an over-long query is reported, not silently cut.
 */
export function cleanQuery(raw: string): string {
  return raw
    .replace(/\s/g, ' ') // tabs, newlines, non-breaking spaces → spaces (before dropping controls, so "a\tb" stays two words)
    .replace(INVISIBLE, '')
    .replace(/ +/g, ' ')
    .trim()
}

export type QueryCheck = { ok: true; query: string } | { ok: false; query: string; message: string }

export function checkQuery(raw: string): QueryCheck {
  const query = cleanQuery(raw)
  if (query.length === 0) return { ok: false, query, message: 'Enter a title, an author or some keywords.' }
  if (query.length > MAX_QUERY_LENGTH) {
    return { ok: false, query, message: `Queries can be at most ${MAX_QUERY_LENGTH} characters.` }
  }
  return { ok: true, query }
}
