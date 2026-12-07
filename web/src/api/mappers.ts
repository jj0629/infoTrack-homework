import type {
  AboutDto,
  BookResultDto,
  DependencyStateDto,
  RankingRulesDto,
  SearchResponseDto,
  StatusDto,
} from './dto'
import type { AppInfo, Book, DependencyState, RankingRules, SearchResult, ServiceStatus } from './models'

// The only place that knows the API's spelling. Keeping it here means a renamed API field is a
// one-file change, and components stay idiomatic TypeScript.

export function toSearchResult(dto: SearchResponseDto): SearchResult {
  return {
    query: dto.query,
    aiAssisted: dto.ai_assisted,
    reranked: dto.reranked,
    bestMatch: dto.best_match,
    interpretation: dto.interpretation.map((h) => ({
      title: h.title,
      author: h.author,
      year: h.year,
      keywords: h.keywords,
      freeTerms: h.free_terms,
      inferred: h.source === 'inferred',
    })),
    books: dto.results.map(toBook),
  }
}

export function toBook(dto: BookResultDto): Book {
  return {
    workKey: dto.work_key,
    title: dto.title,
    subtitle: dto.subtitle,
    author: dto.author,
    firstPublishYear: dto.first_publish_year,
    explanation: dto.explanation,
    tier: dto.tier,
    tierKey: dto.match_tier,
    primaryAuthors: dto.primary_authors,
    contributors: dto.contributors,
    openLibraryUrl: safeHttpsUrl(dto.open_library_url),
    coverUrl: safeHttpsUrl(dto.cover_url),
  }
}

export function toRankingRules(dto: RankingRulesDto): RankingRules {
  return {
    tiers: dto.tiers.map((t) => ({
      tier: t.tier,
      key: t.key,
      label: t.label,
      description: t.description,
      exampleQuery: t.example_query,
      exampleOutcome: t.example_outcome,
    })),
    withinTierOrder: dto.within_tier_order,
  }
}

export function toAppInfo(dto: AboutDto): AppInfo {
  return {
    name: dto.name,
    version: dto.version,
    author: dto.author,
    repositoryUrl: dto.repository_url,
    ai: dto.ai,
    limits: {
      maxQueryLength: dto.limits.max_query_length,
      maxResults: dto.limits.max_results,
      searchBudgetSeconds: dto.limits.search_budget_seconds,
      rateLimit: {
        enabled: dto.limits.rate_limit.enabled,
        permitLimit: dto.limits.rate_limit.permit_limit,
        windowSeconds: dto.limits.rate_limit.window_seconds,
      },
    },
  }
}

export function toServiceStatus(dto: StatusDto): ServiceStatus {
  return {
    api: toState(dto.api),
    gemini: toState(dto.gemini),
    openLibrary: toState(dto.open_library),
    checkedAt: new Date(dto.checked_at),
  }
}

function toState(state: DependencyStateDto): DependencyState {
  switch (state) {
    case 'live':
      return 'live'
    case 'not_configured':
      return 'notConfigured'
    default:
      return 'noConnection'
  }
}

/**
 * Defence in depth: the API only builds links from valid Open Library keys, but the UI also refuses
 * anything that isn't https (e.g. a "javascript:" URL) before putting it in an href or src.
 */
export function safeHttpsUrl(url: string | null | undefined): string | null {
  if (!url) return null
  try {
    return new URL(url).protocol === 'https:' ? url : null
  } catch {
    return null
  }
}
