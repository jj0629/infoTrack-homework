import { act, renderHook, waitFor } from '@testing-library/react'
import { AppError } from '../api/errors'
import { fakeClient, hobbitDixon, withClient } from '../test/fakes'
import { useBookSearch } from './useBookSearch'
import { API_UNREACHABLE, useServiceStatus } from './useServiceStatus'
import { useUrlState } from './useUrlState'

describe('useBookSearch', () => {
  it('is idle without a query and does not call the API', () => {
    const client = fakeClient()
    const { result } = renderHook(() => useBookSearch('', false), { wrapper: withClient(client) })

    expect(result.current.status).toBe('idle')
    expect(client.search).not.toHaveBeenCalled()
  })

  it('goes from loading to success', async () => {
    const { result } = renderHook(() => useBookSearch('hobbit dixon', false), { wrapper: withClient(fakeClient()) })

    expect(result.current.status).toBe('loading')
    await waitFor(() => expect(result.current).toMatchObject({ status: 'success', result: hobbitDixon }))
  })

  it('shows the error from the API', async () => {
    const client = fakeClient({ search: vi.fn(async () => Promise.reject(new AppError('unavailable', 'Down'))) })
    const { result } = renderHook(() => useBookSearch('x', false), { wrapper: withClient(client) })

    await waitFor(() => expect(result.current.status).toBe('error'))
    expect(result.current).toMatchObject({ error: { kind: 'unavailable', message: 'Down' } })
  })

  it('a new search cancels the one in flight, and its late answer is ignored', async () => {
    const signals: AbortSignal[] = []
    const client = fakeClient({
      search: vi.fn((query: string, _rerank: boolean, signal?: AbortSignal) => {
        signals.push(signal!)
        return query === 'first'
          ? new Promise<never>((_, reject) => signal!.addEventListener('abort', () => reject(new DOMException('Aborted', 'AbortError'))))
          : Promise.resolve(hobbitDixon)
      }),
    })
    const { result, rerender } = renderHook(({ q }) => useBookSearch(q, false), { wrapper: withClient(client), initialProps: { q: 'first' } })

    rerender({ q: 'second' })

    expect(signals[0].aborted).toBe(true)
    await waitFor(() => expect(result.current.status).toBe('success'))
  })

  it('retry runs the same search again', async () => {
    const client = fakeClient()
    const { result } = renderHook(() => useBookSearch('hobbit', false), { wrapper: withClient(client) })
    await waitFor(() => expect(result.current.status).toBe('success'))

    act(() => result.current.retry())

    await waitFor(() => expect(client.search).toHaveBeenCalledTimes(2))
  })
})

describe('useUrlState', () => {
  it('reads the search from the URL', () => {
    window.history.replaceState(null, '', '/?q=austen+bennet&rerank=true')
    const { result } = renderHook(() => useUrlState())

    expect(result.current[0]).toEqual({ query: 'austen bennet', rerank: true })
  })

  it('records a new search as a history entry, and back restores the previous one', async () => {
    const { result } = renderHook(() => useUrlState())

    act(() => result.current[1]({ query: 'tale two cities', rerank: false }))
    expect(window.location.search).toBe('?q=tale+two+cities')
    expect(result.current[0].query).toBe('tale two cities')

    act(() => result.current[1]({ query: 'dickens', rerank: true }))
    expect(window.location.search).toBe('?q=dickens&rerank=true')

    await act(async () => {
      window.history.back()
      await new Promise((resolve) => window.addEventListener('popstate', resolve, { once: true }))
    })
    expect(result.current[0]).toEqual({ query: 'tale two cities', rerank: false })
  })

  it('repeating the current search adds no history entry', () => {
    const { result } = renderHook(() => useUrlState())
    act(() => result.current[1]({ query: 'hobbit', rerank: false }))
    const length = window.history.length

    act(() => result.current[1]({ query: 'hobbit', rerank: false }))

    expect(window.history.length).toBe(length)
  })
})

describe('useServiceStatus', () => {
  it('checks on load and then every interval', async () => {
    vi.useFakeTimers()
    try {
      const client = fakeClient()
      const { result } = renderHook(() => useServiceStatus(1000), { wrapper: withClient(client) })

      await act(async () => {}) // let the first check resolve
      expect(result.current).toMatchObject({ api: 'live', gemini: 'live', openLibrary: 'live' })
      expect(client.status).toHaveBeenCalledTimes(1)

      await act(async () => vi.advanceTimersByTime(2000))
      expect(client.status).toHaveBeenCalledTimes(3)
    } finally {
      vi.useRealTimers()
    }
  })

  it('reports everything as unreachable when the API is', async () => {
    const client = fakeClient({ status: vi.fn(async () => Promise.reject(new AppError('network', 'offline'))) })
    const { result } = renderHook(() => useServiceStatus(), { wrapper: withClient(client) })

    await waitFor(() => expect(result.current).toEqual(API_UNREACHABLE))
  })
})
