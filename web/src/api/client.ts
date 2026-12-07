import type { AboutDto, RankingRulesDto, SearchResponseDto, StatusDto } from './dto'
import { errorFromResponse, networkError } from './errors'
import { toAppInfo, toRankingRules, toSearchResult, toServiceStatus } from './mappers'
import type { AppInfo, RankingRules, SearchResult, ServiceStatus } from './models'

/** Everything the UI asks the API. An interface, so tests can hand components a fake. */
export interface ApiClient {
  search(query: string, rerank: boolean, signal?: AbortSignal): Promise<SearchResult>
  rankingRules(signal?: AbortSignal): Promise<RankingRules>
  about(signal?: AbortSignal): Promise<AppInfo>
  status(signal?: AbortSignal): Promise<ServiceStatus>
}

/**
 * The real client. Paths are relative ("/api/…"): in development Vite proxies them to the .NET app,
 * in Docker nginx does, so the browser always talks to one origin.
 * Failures reject with an AppError; a cancelled request rejects with the browser's AbortError.
 */
export function createApiClient(baseUrl = '', fetchImpl: typeof fetch = (...args) => fetch(...args)): ApiClient {
  async function get<T>(path: string, signal?: AbortSignal): Promise<T> {
    let response: Response
    try {
      response = await fetchImpl(baseUrl + path, { signal, headers: { Accept: 'application/json' } })
    } catch (error) {
      if (signal?.aborted) throw error // cancelled on purpose: not a failure to report
      throw networkError()
    }

    if (!response.ok) throw await errorFromResponse(response)
    return (await response.json()) as T
  }

  return {
    async search(query, rerank, signal) {
      const params = new URLSearchParams({ q: query })
      if (rerank) params.set('rerank', 'true')
      return toSearchResult(await get<SearchResponseDto>(`/api/books/search?${params}`, signal))
    },
    async rankingRules(signal) {
      return toRankingRules(await get<RankingRulesDto>('/api/ranking-rules', signal))
    },
    async about(signal) {
      return toAppInfo(await get<AboutDto>('/api/about', signal))
    },
    async status(signal) {
      return toServiceStatus(await get<StatusDto>('/api/status', signal))
    },
  }
}
