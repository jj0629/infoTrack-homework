// What the UI works with: camelCase, and only what the screens need.

export type MatchTierKey = import('./dto').MatchTierKey

export type DependencyState = 'live' | 'noConnection' | 'notConfigured'

export interface SearchResult {
  query: string
  aiAssisted: boolean
  reranked: boolean
  bestMatch: boolean
  interpretation: Interpretation[]
  books: Book[]
}

export interface Interpretation {
  title: string | null
  author: string | null
  year: number | null
  keywords: string[]
  freeTerms: string[]
  inferred: boolean
}

export interface Book {
  workKey: string
  title: string
  subtitle: string | null
  author: string
  firstPublishYear: number | null
  explanation: string
  tier: number
  tierKey: MatchTierKey
  primaryAuthors: { name: string; key: string }[]
  contributors: { name: string; role: string | null }[]
  openLibraryUrl: string | null
  coverUrl: string | null
}

export interface RankingRules {
  tiers: Tier[]
  withinTierOrder: string[]
}

export interface Tier {
  tier: number
  key: MatchTierKey
  label: string
  description: string
  exampleQuery: string
  exampleOutcome: string
}

export interface AppInfo {
  name: string
  version: string
  author: string
  repositoryUrl: string
  ai: { provider: string; model: string; configured: boolean }
  limits: {
    maxQueryLength: number
    maxResults: number
    searchBudgetSeconds: number
    rateLimit: { enabled: boolean; permitLimit: number; windowSeconds: number }
  }
}

export interface ServiceStatus {
  api: DependencyState
  gemini: DependencyState
  openLibrary: DependencyState
  checkedAt: Date | null
}
