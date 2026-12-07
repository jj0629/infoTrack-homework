// The API's JSON exactly as it arrives (snake_case). Only mappers.ts reads these types;
// the rest of the app uses the camelCase models in models.ts.

export type MatchTierKey =
  | 'exact_title_primary_author'
  | 'exact_title_contributor'
  | 'near_title'
  | 'author_only'
  | 'weak'

export type DependencyStateDto = 'live' | 'no_connection' | 'not_configured'

export interface SearchResponseDto {
  query: string
  ai_assisted: boolean
  reranked: boolean
  best_match: boolean
  interpretation: InterpretationDto[]
  results: BookResultDto[]
}

export interface InterpretationDto {
  title: string | null
  author: string | null
  year: number | null
  keywords: string[]
  free_terms: string[]
  source: 'literal' | 'inferred'
}

export interface BookResultDto {
  title: string
  author: string
  first_publish_year: number | null
  explanation: string
  subtitle: string | null
  match_tier: MatchTierKey
  tier: number
  primary_authors: { name: string; key: string }[]
  contributors: { name: string; role: string | null }[]
  work_key: string
  open_library_url: string | null
  cover_url: string | null
}

export interface RankingRulesDto {
  tiers: {
    tier: number
    key: MatchTierKey
    label: string
    description: string
    example_query: string
    example_outcome: string
  }[]
  within_tier_order: string[]
}

export interface AboutDto {
  name: string
  version: string
  author: string
  repository_url: string
  ai: { provider: string; model: string; configured: boolean }
  limits: {
    max_query_length: number
    max_results: number
    search_budget_seconds: number
    rate_limit: { enabled: boolean; permit_limit: number; window_seconds: number }
  }
}

export interface StatusDto {
  api: DependencyStateDto
  gemini: DependencyStateDto
  open_library: DependencyStateDto
  checked_at: string
}

/** RFC 9457 ProblemDetails, as every API error is returned. */
export interface ProblemDto {
  type?: string
  title?: string
  status?: number
  detail?: string
  trace_id?: string
  errors?: Record<string, string[]>
}
