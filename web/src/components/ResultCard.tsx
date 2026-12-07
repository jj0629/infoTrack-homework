import { Glass } from 'glisse'
import { useState } from 'react'
import type { Book } from '../api/models'

interface ResultCardProps {
  book: Book
  highlighted: boolean
  /** From GET /api/ranking-rules, so labels can't drift from the server's tiers. */
  tierLabel: string | undefined
  onTierClick: (tier: number) => void
}

/** Shown when there's no cover, or it fails to load: a colour picked from the title, plus the title. */
function CoverPlaceholder({ title }: { title: string }) {
  const hue = [...title].reduce((sum, c) => sum + c.charCodeAt(0), 0) % 360
  return (
    <div className="cover-placeholder" style={{ background: `linear-gradient(160deg, hsl(${hue} 60% 50%), hsl(${hue + 40} 55% 28%))` }}>
      {title}
    </div>
  )
}

/** One result: cover, title, authors, contributors with roles, tier badge, explanation, link. */
export function ResultCard({ book, highlighted, tierLabel, onTierClick }: ResultCardProps) {
  const [coverFailed, setCoverFailed] = useState(false)
  const contributors = book.contributors.map((c) => (c.role ? `${c.name} (${c.role})` : c.name)).join(', ')

  return (
    <Glass className="card" style={{ borderRadius: 24 }} data-top={highlighted ? '' : undefined}>
      <div className="cover">
        {book.coverUrl && !coverFailed ? (
          // No crossOrigin: covers aren't glass backdrops (Glisse never reads their pixels), and the
          // archive.org redirect behind covers.openlibrary.org sends no CORS headers.
          <img src={book.coverUrl} alt="" loading="lazy" onError={() => setCoverFailed(true)} />
        ) : (
          <CoverPlaceholder title={book.title} />
        )}
      </div>
      <div className="card-body">
        <button type="button" className="tier" onClick={() => onTierClick(book.tier)} aria-label={`Tier ${book.tier}: how this tier is ranked`}>
          Tier {book.tier}
          {tierLabel && <> · {tierLabel}</>}
        </button>
        <h3>
          {book.title}
          {book.subtitle && <>: {book.subtitle}</>} <span className="year">({book.firstPublishYear ?? 'year unknown'})</span>
        </h3>
        <p className="author">{book.author || 'Unknown author'}</p>
        {contributors && <p className="contrib">With {contributors}</p>}
        <p className="why">{book.explanation}</p>
        {book.openLibraryUrl && (
          <a href={book.openLibraryUrl} target="_blank" rel="noreferrer">
            View on Open Library <span aria-hidden="true">↗</span>
            <span className="sr-only"> (opens in a new tab)</span>
          </a>
        )}
      </div>
    </Glass>
  )
}
