import { Button, Glass, SearchField, Switch } from 'glisse'
import { useId, useState } from 'react'
import { checkQuery, MAX_QUERY_LENGTH } from '../api/sanitize'
import { EXAMPLE_QUERIES } from '../lib/content'

interface SearchHeroProps {
  /** The search currently in the URL (the form starts from it). */
  query: string
  rerank: boolean
  loading: boolean
  onSearch: (query: string, rerank: boolean) => void
}

/**
 * The search form. What's typed is local state (a draft) until submitted; only submitted searches
 * reach the URL. The parent gives this component key={query}, so when the URL's query changes (the
 * back button, an example chip) React replaces it with a fresh form showing that query.
 */
export function SearchHero({ query, rerank, loading, onSearch }: SearchHeroProps) {
  const [draft, setDraft] = useState(query)
  const [error, setError] = useState<string | null>(null)
  const noteId = useId()

  const submit = (text: string) => {
    const check = checkQuery(text)
    if (!check.ok) {
      setError(check.message)
      return
    }

    setError(null)
    onSearch(check.query, rerank)
  }

  const nearLimit = draft.length > MAX_QUERY_LENGTH - 40

  return (
    <Glass className="hero" style={{ borderRadius: 28 }}>
      <h1>Find That Book</h1>
      <p className="sub">Type anything you remember: a title, an author, a character.</p>

      <form
        className="search-row"
        role="search"
        onSubmit={(event) => {
          event.preventDefault()
          submit(draft)
        }}
      >
        <SearchField
          aria-label="Search for a book"
          placeholder="e.g. tolkien hobbit illustrated deluxe 1937"
          value={draft}
          onValueChange={(value) => {
            setDraft(value)
            if (error) setError(null)
          }}
          size="lg"
          aria-invalid={error ? true : undefined}
          aria-describedby={error || nearLimit ? noteId : undefined}
        />
        <Button type="submit" variant="filled" size="lg" loading={loading}>
          Search
        </Button>
      </form>
      {(error || nearLimit) && (
        <p id={noteId} className="field-note" data-error={error ? '' : undefined} role={error ? 'alert' : undefined}>
          {error ?? `${draft.length}/${MAX_QUERY_LENGTH} characters`}
        </p>
      )}

      <div className="chips" aria-label="Example searches" role="group">
        {EXAMPLE_QUERIES.map((example) => (
          <Button key={example} size="sm" onClick={() => onSearch(example, rerank)}>
            {example}
          </Button>
        ))}
      </div>

      <div className="toggle">
        <Switch aria-label="Smarter ordering (AI re-rank)" aria-describedby={`${noteId}-rerank`} checked={rerank} onCheckedChange={(on) => onSearch(query, on)} />
        <span className="toggle-text">
          <strong>Smarter ordering (AI re-rank)</strong>
          <small id={`${noteId}-rerank`}>
            Lets AI reorder books within the same match tier; it never moves a book to a different tier. Ordering may vary
            between searches, and each search uses a little more AI quota.
          </small>
        </span>
      </div>
    </Glass>
  )
}
