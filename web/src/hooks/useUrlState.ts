import { useCallback, useSyncExternalStore } from 'react'

export interface UrlSearch {
  query: string
  rerank: boolean
}

// The search lives in the URL (?q=…&rerank=true), so refresh, back/forward and shared links work.
// The URL is state React doesn't own, so it's read with useSyncExternalStore: React subscribes to
// changes and re-reads a snapshot. pushState doesn't fire an event, so we announce our own changes.

const CHANGE_EVENT = 'findthatbook:urlchange'

function subscribe(onChange: () => void): () => void {
  window.addEventListener('popstate', onChange) // back / forward buttons
  window.addEventListener(CHANGE_EVENT, onChange) // our own pushState calls
  return () => {
    window.removeEventListener('popstate', onChange)
    window.removeEventListener(CHANGE_EVENT, onChange)
  }
}

const snapshot = () => window.location.search

export function readSearch(search: string): UrlSearch {
  const params = new URLSearchParams(search)
  return { query: params.get('q') ?? '', rerank: params.get('rerank') === 'true' }
}

/** The current search from the URL, and a function that records a new one as a history entry. */
export function useUrlState(): [UrlSearch, (next: UrlSearch) => void] {
  const search = useSyncExternalStore(subscribe, snapshot)

  const setSearch = useCallback((next: UrlSearch) => {
    const params = new URLSearchParams()
    if (next.query) params.set('q', next.query)
    if (next.rerank) params.set('rerank', 'true')
    const url = `${window.location.pathname}${params.size ? `?${params}` : ''}`
    if (url !== `${window.location.pathname}${window.location.search}`) {
      window.history.pushState(null, '', url)
      window.dispatchEvent(new Event(CHANGE_EVENT))
    }
  }, [])

  return [readSearch(search), setSearch]
}
