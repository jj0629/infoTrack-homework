import type { MatchTierKey } from '../api/models'

/** The brief's example queries, offered as one-click searches. */
export const EXAMPLE_QUERIES = [
  'tolkien hobbit illustrated deluxe 1937',
  'mark huckleberry',
  'austen bennet',
  'tale two cities',
  'dickens',
  'twilight meyer',
]

export type Tone = 'good' | 'ok' | 'off' | 'bad'

/**
 * What each tier requires, as pills on the ranking ladder. The tier text itself comes from the API
 * (GET /api/ranking-rules); this is only how the UI pictures it.
 */
export const TIER_REQUIREMENTS: Record<MatchTierKey, { title: [string, Tone]; author: [string, Tone] }> = {
  exact_title_primary_author: { title: ['Exact', 'good'], author: ['Primary author (or none given)', 'good'] },
  exact_title_contributor: { title: ['Exact', 'good'], author: ['Contributor only', 'ok'] },
  near_title: { title: ['Near', 'ok'], author: ['Matches (or none given)', 'good'] },
  author_only: { title: ['None given', 'off'], author: ['Matches', 'good'] },
  weak: { title: ['Any / keywords', 'off'], author: ['Conflicts or unknown', 'bad'] },
}
