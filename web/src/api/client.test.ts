import { hobbitDixonDto, jsonResponse } from '../test/fakes'
import { createApiClient } from './client'
import { AppError } from './errors'

function clientReturning(response: Response | Promise<Response>) {
  const fetchMock = vi.fn(async () => response)
  return { client: createApiClient('', fetchMock as unknown as typeof fetch), fetchMock }
}

describe('ApiClient.search', () => {
  it('requests the search with an encoded query and maps the answer', async () => {
    const { client, fetchMock } = clientReturning(jsonResponse(hobbitDixonDto))

    const result = await client.search('hobbit & dixon', true)

    expect(fetchMock).toHaveBeenCalledWith('/api/books/search?q=hobbit+%26+dixon&rerank=true', expect.anything())
    expect(result.books[0].workKey).toBe('OL219602W')
  })

  it('leaves rerank out of the URL when it is off', async () => {
    const { client, fetchMock } = clientReturning(jsonResponse(hobbitDixonDto))

    await client.search('hobbit', false)

    expect(fetchMock).toHaveBeenCalledWith('/api/books/search?q=hobbit', expect.anything())
  })
})

describe('errors become AppError with a message to show', () => {
  const problem = (status: number, extra: object = {}) => ({ status, title: 'T', trace_id: 'abc123', ...extra })

  it.each([
    [400, problem(400, { errors: { q: ['Enter a title, an author or some keywords.'] } }), {}, 'validation', 'Enter a title, an author or some keywords.'],
    [429, problem(429), { 'Retry-After': '12' }, 'rateLimited', 'You’re searching quickly. Please wait 12 seconds and try again.'],
    [503, problem(503, { title: 'Book search is temporarily unavailable', detail: 'Try again soon.' }), {}, 'unavailable', 'Book search is temporarily unavailable. Try again soon.'],
    [504, problem(504, { title: 'The search took too long', detail: 'Please try again.' }), {}, 'timeout', 'The search took too long. Please try again.'],
    [500, problem(500), {}, 'unknown', 'Something went wrong on our side. Please try again.'],
  ])('%i', async (status, body, headers, kind, message) => {
    const { client } = clientReturning(jsonResponse(body, status, headers as Record<string, string>))

    const error = await client.search('x', false).catch((e: unknown) => e)

    expect(error).toBeInstanceOf(AppError)
    expect(error).toMatchObject({ kind, message, traceId: 'abc123' })
  })

  it('a proxy error page (API not reachable behind Vite or nginx) is a network error', async () => {
    const { client } = clientReturning(new Response('<html>502 Bad Gateway</html>', { status: 502 }))

    await expect(client.search('x', false)).rejects.toMatchObject({ kind: 'network' })
  })

  it('an empty 500 from a proxy is a network error too, but our own 500 is not', async () => {
    const proxy = clientReturning(new Response('', { status: 500 }))
    const ours = clientReturning(jsonResponse({ status: 500, title: 'An error occurred', trace_id: 't1' }, 500))

    await expect(proxy.client.search('x', false)).rejects.toMatchObject({ kind: 'network' })
    await expect(ours.client.search('x', false)).rejects.toMatchObject({ kind: 'unknown', traceId: 't1' })
  })

  it('an unreachable API is a network error', async () => {
    const { client } = clientReturning(Promise.reject(new TypeError('Failed to fetch')))

    await expect(client.search('x', false)).rejects.toMatchObject({ kind: 'network' })
  })

  it('a cancelled request rejects with the abort, not an AppError', async () => {
    const controller = new AbortController()
    controller.abort()
    const { client } = clientReturning(Promise.reject(new DOMException('Aborted', 'AbortError')))

    const error = await client.search('x', false, controller.signal).catch((e: unknown) => e)

    expect(error).not.toBeInstanceOf(AppError)
    expect((error as DOMException).name).toBe('AbortError')
  })
})
