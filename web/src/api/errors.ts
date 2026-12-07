import type { ProblemDto } from './dto'

/** Every way a request can fail, as the UI needs to tell them apart. */
export type AppErrorKind =
  | 'validation' // 400: the query was rejected (empty, too long)
  | 'rateLimited' // 429: too many searches
  | 'unavailable' // 503: Open Library is down
  | 'timeout' // 504: the search ran over its time budget
  | 'network' // the API itself couldn't be reached
  | 'unknown' // anything else (500…)

/**
 * One error shape for the whole UI: a kind to branch on, a message that's safe to show as-is, and
 * the server's trace id (when there is one) so a user can report exactly which request failed.
 */
export class AppError extends Error {
  readonly kind: AppErrorKind
  readonly traceId: string | undefined
  readonly retryAfterSeconds: number | undefined

  constructor(kind: AppErrorKind, message: string, traceId?: string, retryAfterSeconds?: number) {
    super(message)
    this.name = 'AppError'
    this.kind = kind
    this.traceId = traceId
    this.retryAfterSeconds = retryAfterSeconds
  }
}

/** Turns a failed response (normally ProblemDetails JSON) into an AppError. */
export async function errorFromResponse(response: Response): Promise<AppError> {
  const problem = await readProblem(response)
  const traceId = problem.trace_id

  // Our API answers every error with ProblemDetails (with a trace id). A 5xx without one came from a
  // proxy in front of it (Vite in development, nginx in Docker) that couldn't reach the API.
  if (response.status >= 500 && !traceId && !problem.title) return networkError()

  switch (response.status) {
    case 400:
      return new AppError(
        'validation',
        Object.values(problem.errors ?? {})[0]?.[0] ?? problem.detail ?? 'That search wasn’t accepted.',
        traceId,
      )
    case 429: {
      const seconds = Number.parseInt(response.headers.get('Retry-After') ?? '', 10)
      const wait = Number.isFinite(seconds) && seconds > 0 ? seconds : undefined
      return new AppError(
        'rateLimited',
        wait ? `You’re searching quickly. Please wait ${wait} seconds and try again.` : 'You’re searching quickly. Please wait a moment and try again.',
        traceId,
        wait,
      )
    }
    case 503:
      return new AppError('unavailable', withDetail(problem, 'Book search is temporarily unavailable.'), traceId)
    case 504:
      return new AppError('timeout', withDetail(problem, 'The search took too long. Please try again.'), traceId)
    default:
      return new AppError('unknown', 'Something went wrong on our side. Please try again.', traceId)
  }
}

/** For when fetch itself throws: the API couldn't be reached at all. */
export function networkError(): AppError {
  return new AppError('network', 'Can’t reach the Find That Book server. Check your connection, or that the API is running.')
}

function withDetail(problem: ProblemDto, fallback: string): string {
  if (problem.title && problem.detail) return `${problem.title}. ${problem.detail}`
  return problem.title ?? fallback
}

async function readProblem(response: Response): Promise<ProblemDto> {
  try {
    const body: unknown = await response.json()
    return typeof body === 'object' && body !== null ? (body as ProblemDto) : {}
  } catch {
    return {} // not JSON (e.g. a proxy's HTML error page)
  }
}
