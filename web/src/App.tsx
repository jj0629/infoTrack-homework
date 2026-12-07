import { useBookSearch } from './hooks/useBookSearch'
import { useServiceStatus } from './hooks/useServiceStatus'
import { useUrlState } from './hooks/useUrlState'

/**
 * Phase 5 placeholder: proves the plumbing end to end (URL state → search → API, and the status
 * poll) with plain markup. Phase 6 replaces this with the real Glisse UI.
 */
export default function App() {
  const [{ query, rerank }, setSearch] = useUrlState()
  const search = useBookSearch(query, rerank)
  const status = useServiceStatus()

  return (
    <main style={{ maxWidth: 720, margin: '40px auto', fontFamily: 'system-ui' }}>
      <h1>Find That Book</h1>
      <p>
        API {status?.api ?? '…'} · Gemini {status?.gemini ?? '…'} · Open Library {status?.openLibrary ?? '…'}
      </p>
      <form
        onSubmit={(e) => {
          e.preventDefault()
          const value = new FormData(e.currentTarget).get('q')
          setSearch({ query: typeof value === 'string' ? value.trim() : '', rerank })
        }}
      >
        <input name="q" defaultValue={query} aria-label="Search for a book" />
        <button type="submit">Search</button>
      </form>
      {search.status === 'loading' && <p>Searching…</p>}
      {search.status === 'error' && <p role="alert">{search.error.message}</p>}
      {search.status === 'success' && (
        <ol>
          {search.result.books.map((b) => (
            <li key={b.workKey}>
              <strong>{b.title}</strong> ({b.firstPublishYear ?? 'year unknown'}), {b.author}. {b.explanation}
            </li>
          ))}
        </ol>
      )}
    </main>
  )
}
