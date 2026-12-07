import { useEffect, useState } from 'react'
import type { AppError } from '../api/errors'
import type { SearchResult } from '../api/models'
import { useApiClient } from './apiClientContext'

export type SearchState =
  | { status: 'idle' }
  | { status: 'loading' }
  | { status: 'success'; result: SearchResult }
  | { status: 'error'; error: AppError }

type Settled = { key: string; state: SearchState }

/**
 * Runs a search whenever `query` or `rerank` change, and cancels the previous one.
 *
 * For an Angular reader: `useState` is like a signal (set it and the component re-renders);
 * `useEffect` runs after render when its dependencies change, like an `effect()` with a cleanup
 * step. The cleanup below runs before the next search starts (and on unmount): that's where the
 * in-flight request is aborted, the job `switchMap` does in RxJS.
 *
 * Only finished searches are stored, tagged with the search they answer. "idle" and "loading" are
 * derived during render, not stored: if the stored answer isn't for the current search, it's loading.
 */
export function useBookSearch(query: string, rerank: boolean): SearchState & { retry: () => void } {
  const client = useApiClient()
  const [settled, setSettled] = useState<Settled | null>(null)
  const [attempt, setAttempt] = useState(0) // bumping this re-runs the search: "try again"
  const key = JSON.stringify([query, rerank, attempt])

  useEffect(() => {
    if (!query) return

    const controller = new AbortController()
    client
      .search(query, rerank, controller.signal)
      .then((result) => setSettled({ key, state: { status: 'success', result } }))
      .catch((error: unknown) => {
        if (controller.signal.aborted) return // replaced by a newer search: ignore
        setSettled({ key, state: { status: 'error', error: error as AppError } })
      })

    return () => controller.abort()
  }, [client, query, rerank, key])

  const state: SearchState = !query ? { status: 'idle' } : settled?.key === key ? settled.state : { status: 'loading' }
  return { ...state, retry: () => setAttempt((n) => n + 1) }
}
