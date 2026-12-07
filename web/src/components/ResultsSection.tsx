import { Button, Glass, Spinner } from 'glisse'
import { useEffect, useState } from 'react'
import type { AppError } from '../api/errors'
import type { DependencyState } from '../api/models'
import type { SearchState } from '../hooks/useBookSearch'
import { InterpretationBar } from './InterpretationBar'
import { ResultCard } from './ResultCard'

interface ResultsSectionProps {
  search: SearchState & { retry: () => void }
  gemini: DependencyState | undefined
  tierLabels: Map<number, string>
  onTierClick: (tier: number) => void
  onShowRules: () => void
}

/** Everything below the search box, for every state: idle, loading, error, empty and results. */
export function ResultsSection({ search, gemini, tierLabels, onTierClick, onShowRules }: ResultsSectionProps) {
  switch (search.status) {
    case 'idle':
      return null
    case 'loading':
      return (
        <div className="loading" role="status">
          <Spinner size="lg" /> Searching Open Library…
        </div>
      )
    case 'error':
      return <ErrorPanel error={search.error} onRetry={search.retry} />
  }

  const { result } = search
  return (
    <section aria-label="Search results">
      {!result.aiAssisted && (
        <Glass className="panel" tint="rgb(255 159 10 / .35)" style={{ borderRadius: 16 }} role="note">
          <p>
            <b>AI assistance {gemini === 'notConfigured' ? 'isn’t set up on this server' : 'unavailable'}.</b> Results use basic
            matching, so the reading of your query and the explanations are simpler than usual.
          </p>
        </Glass>
      )}
      <InterpretationBar hypotheses={result.interpretation} />

      {result.books.length === 0 ? (
        <Glass className="panel empty" style={{ borderRadius: 16 }}>
          <p>
            <b>No books found for “{result.query}”.</b>
          </p>
          <ul>
            <li>Check the spelling, or try fewer words.</li>
            <li>Add the author’s surname, or a word from the title.</li>
            <li>Try an example search above.</li>
          </ul>
        </Glass>
      ) : (
        <>
          <div className="results-head">
            <h2>{result.bestMatch ? 'Best match' : 'Possible matches'}</h2>
            <Button size="sm" onClick={onShowRules}>
              How results are ranked
            </Button>
          </div>
          {result.reranked && <p className="results-note">AI adjusted the order within tiers.</p>}
          <p className="sr-only" role="status">
            {result.books.length} {result.books.length === 1 ? 'result' : 'results'} for {result.query}
          </p>
          <ol className="results">
            {result.books.map((book, i) => (
              <li key={book.workKey}>
                <ResultCard book={book} highlighted={i === 0 && result.bestMatch} tierLabel={tierLabels.get(book.tier)} onTierClick={onTierClick} />
              </li>
            ))}
          </ol>
        </>
      )}
    </section>
  )
}

/** A failed search: what happened, a way to retry, and the trace id to report. */
export function ErrorPanel({ error, onRetry }: { error: AppError; onRetry: () => void }) {
  const wait = useCountdown(error.retryAfterSeconds ?? 0)
  const canRetry = error.kind !== 'validation'

  return (
    <Glass className="panel" tint="rgb(255 59 48 / .22)" style={{ borderRadius: 16 }} role="alert">
      <p>
        <b>{error.message}</b>
      </p>
      <div className="actions">
        {canRetry && (
          <Button size="sm" onClick={onRetry} disabled={wait > 0}>
            {wait > 0 ? `Try again in ${wait}s` : 'Try again'}
          </Button>
        )}
        {error.traceId && <span className="trace">Reference: {error.traceId}</span>}
      </div>
    </Glass>
  )
}

/** Seconds left, counting down once a second to zero. */
function useCountdown(from: number): number {
  const [left, setLeft] = useState(from)

  useEffect(() => {
    if (from <= 0) return
    const timer = window.setInterval(() => setLeft((s) => Math.max(0, s - 1)), 1000)
    return () => window.clearInterval(timer)
  }, [from])

  return left
}
