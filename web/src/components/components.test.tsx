import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { AppError } from '../api/errors'
import type { Book, RankingRules } from '../api/models'
import { hobbitDixon } from '../test/fakes'
import { InterpretationBar } from './InterpretationBar'
import { RankingRulesModal } from './RankingRulesModal'
import { ResultCard } from './ResultCard'
import { ErrorPanel, ResultsSection } from './ResultsSection'
import { SearchHero } from './SearchHero'
import { TopBar } from './TopBar'

const book: Book = hobbitDixon.books[0]

describe('SearchHero', () => {
  it('submits the cleaned query', async () => {
    const onSearch = vi.fn()
    render(<SearchHero query="" rerank={false} loading={false} onSearch={onSearch} />)

    await userEvent.type(screen.getByRole('searchbox', { name: 'Search for a book' }), '  austen   bennet ')
    await userEvent.click(screen.getByRole('button', { name: 'Search' }))

    expect(onSearch).toHaveBeenCalledWith('austen bennet', false)
  })

  it('explains an empty search instead of submitting it', async () => {
    const onSearch = vi.fn()
    render(<SearchHero query="" rerank={false} loading={false} onSearch={onSearch} />)

    await userEvent.click(screen.getByRole('button', { name: 'Search' }))

    expect(screen.getByRole('alert')).toHaveTextContent('Enter a title, an author or some keywords.')
    expect(screen.getByRole('searchbox')).toHaveAttribute('aria-invalid', 'true')
    expect(onSearch).not.toHaveBeenCalled()
  })

  it('shows a character count near the limit and rejects an over-long query', async () => {
    const onSearch = vi.fn()
    render(<SearchHero query="" rerank={false} loading={false} onSearch={onSearch} />)
    const field = screen.getByRole('searchbox')

    fireEvent.change(field, { target: { value: 'a'.repeat(170) } })
    expect(screen.getByText('170/200 characters')).toBeInTheDocument()

    fireEvent.change(field, { target: { value: 'a'.repeat(201) } })
    await userEvent.click(screen.getByRole('button', { name: 'Search' }))
    expect(screen.getByRole('alert')).toHaveTextContent('Queries can be at most 200 characters.')
    expect(onSearch).not.toHaveBeenCalled()
  })

  it('example chips search straight away, keeping the re-rank setting', async () => {
    const onSearch = vi.fn()
    render(<SearchHero query="" rerank={true} loading={false} onSearch={onSearch} />)

    await userEvent.click(screen.getByRole('button', { name: 'mark huckleberry' }))

    expect(onSearch).toHaveBeenCalledWith('mark huckleberry', true)
  })

  it('the re-rank switch re-runs the current search with the new setting', async () => {
    const onSearch = vi.fn()
    render(<SearchHero query="dickens" rerank={false} loading={false} onSearch={onSearch} />)

    await userEvent.click(screen.getByRole('switch', { name: 'Smarter ordering (AI re-rank)' }))

    expect(onSearch).toHaveBeenCalledWith('dickens', true)
  })
})

describe('ResultCard', () => {
  it('shows the book, its people with roles, and why it matched', () => {
    render(<ResultCard book={book} highlighted tierLabel="Exact title + contributor" onTierClick={() => {}} />)

    expect(screen.getByRole('heading', { name: /The Hobbit \(1990\)/ })).toBeInTheDocument()
    expect(screen.getByText('J.R.R. Tolkien')).toBeInTheDocument()
    expect(screen.getByText('With Charles Dixon (adaptor), David Wenzel (illustrator)')).toBeInTheDocument()
    expect(screen.getByText(book.explanation)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: /View on Open Library/ })).toHaveAttribute('href', 'https://openlibrary.org/works/OL219602W')
    expect(screen.getByText(/Tier 2 · Exact title \+ contributor/)).toBeInTheDocument()
  })

  it('the tier badge opens the rules for that tier', async () => {
    const onTierClick = vi.fn()
    render(<ResultCard book={book} highlighted={false} tierLabel={undefined} onTierClick={onTierClick} />)

    await userEvent.click(screen.getByRole('button', { name: /Tier 2/ }))

    expect(onTierClick).toHaveBeenCalledWith(2)
  })

  it('falls back to a placeholder when there is no cover, or it fails to load', () => {
    const { container, rerender } = render(<ResultCard book={{ ...book, coverUrl: null, firstPublishYear: null }} highlighted={false} tierLabel={undefined} onTierClick={() => {}} />)
    expect(container.querySelector('.cover-placeholder')).toHaveTextContent('The Hobbit')
    expect(screen.getByText('(year unknown)')).toBeInTheDocument()

    rerender(<ResultCard book={book} highlighted={false} tierLabel={undefined} onTierClick={() => {}} />)
    fireEvent.error(container.querySelector('.cover img')!)
    expect(container.querySelector('.cover-placeholder')).toBeInTheDocument()
  })
})

describe('ResultsSection', () => {
  const props = { gemini: 'live' as const, tierLabels: new Map<number, string>(), onTierClick: () => {}, onShowRules: () => {} }
  const success = (overrides: Partial<typeof hobbitDixon> = {}) => ({ status: 'success' as const, result: { ...hobbitDixon, ...overrides }, retry: () => {} })

  it('shows a loading state', () => {
    render(<ResultsSection {...props} search={{ status: 'loading', retry: () => {} }} />)
    expect(screen.getByRole('status')).toHaveTextContent('Searching Open Library…')
  })

  it('calls a tier 1–2 winner "Best match", otherwise "Possible matches"', () => {
    const { rerender } = render(<ResultsSection {...props} search={success()} />)
    expect(screen.getByRole('heading', { name: 'Best match' })).toBeInTheDocument()

    rerender(<ResultsSection {...props} search={success({ bestMatch: false })} />)
    expect(screen.getByRole('heading', { name: 'Possible matches' })).toBeInTheDocument()
  })

  it('says when AI was unavailable, and why when it is not set up', () => {
    const { rerender } = render(<ResultsSection {...props} gemini="notConfigured" search={success()} />)
    expect(screen.getByRole('note')).toHaveTextContent('AI assistance isn’t set up on this server.')

    rerender(<ResultsSection {...props} gemini="noConnection" search={success()} />)
    expect(screen.getByRole('note')).toHaveTextContent('AI assistance unavailable.')

    rerender(<ResultsSection {...props} search={success({ aiAssisted: true })} />)
    expect(screen.queryByRole('note')).not.toBeInTheDocument()
  })

  it('says when AI re-ranked within tiers', () => {
    render(<ResultsSection {...props} search={success({ reranked: true, aiAssisted: true })} />)
    expect(screen.getByText('AI adjusted the order within tiers.')).toBeInTheDocument()
  })

  it('suggests what to try when nothing was found', () => {
    render(<ResultsSection {...props} search={success({ books: [], bestMatch: false })} />)
    expect(screen.getByText('No books found for “hobbit dixon”.')).toBeInTheDocument()
  })
})

describe('ErrorPanel', () => {
  it('shows the message, a retry and the reference to report', async () => {
    const onRetry = vi.fn()
    render(<ErrorPanel error={new AppError('unavailable', 'Book search is temporarily unavailable.', 'trace-42')} onRetry={onRetry} />)

    expect(screen.getByRole('alert')).toHaveTextContent('Book search is temporarily unavailable.')
    expect(screen.getByText('Reference: trace-42')).toBeInTheDocument()
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }))
    expect(onRetry).toHaveBeenCalled()
  })

  it('counts down a rate limit before allowing a retry', () => {
    vi.useFakeTimers()
    try {
      render(<ErrorPanel error={new AppError('rateLimited', 'Slow down.', undefined, 3)} onRetry={() => {}} />)
      expect(screen.getByRole('button', { name: 'Try again in 3s' })).toBeDisabled()

      act(() => vi.advanceTimersByTime(3000))
      expect(screen.getByRole('button', { name: 'Try again' })).toBeEnabled()
    } finally {
      vi.useRealTimers()
    }
  })
})

describe('TopBar', () => {
  it('labels every service, and shows "Checking…" before the first answer', () => {
    const { rerender } = render(<TopBar status={null} onUsage={() => {}} onAbout={() => {}} />)
    expect(within(screen.getByTestId('status-gemini')).getByText('Checking…')).toBeInTheDocument()

    rerender(<TopBar status={{ api: 'live', gemini: 'notConfigured', openLibrary: 'noConnection', checkedAt: null }} onUsage={() => {}} onAbout={() => {}} />)
    expect(screen.getByTestId('status-api')).toHaveTextContent('APILive')
    expect(screen.getByTestId('status-gemini')).toHaveTextContent('GeminiNot set up')
    expect(screen.getByTestId('status-openLibrary')).toHaveTextContent('Open LibraryNo connection')
  })
})

describe('InterpretationBar', () => {
  it('shows how the query was read, including an inferred book', () => {
    render(
      <InterpretationBar
        hypotheses={[
          { title: null, author: 'austen', year: null, keywords: [], freeTerms: ['bennet'], inferred: false },
          { title: 'Pride and Prejudice', author: 'Jane Austen', year: null, keywords: [], freeTerms: [], inferred: true },
        ]}
      />,
    )
    expect(screen.getByText(/We read this as/)).toHaveTextContent('Author austen · Words bennet · Inferred Pride and Prejudice by Jane Austen')
  })
})

describe('RankingRulesModal', () => {
  const rules: RankingRules = {
    tiers: [
      { tier: 1, key: 'exact_title_primary_author', label: 'Exact title + primary author', description: 'D1', exampleQuery: 'tolkien hobbit', exampleOutcome: 'The Hobbit' },
      { tier: 2, key: 'exact_title_contributor', label: 'Exact title + contributor', description: 'D2', exampleQuery: 'hobbit dixon', exampleOutcome: 'The graphic novel' },
    ],
    withinTierOrder: ['Literal first', 'Most editions first'],
  }
  const open = (tier: number | null, onTryExample = vi.fn()) =>
    render(<RankingRulesModal open onClose={() => {}} rules={rules} rulesFailed={false} currentTier={tier} onTryExample={onTryExample} />)

  it('opens at the tier of the clicked result, marked as this result', () => {
    open(2)

    expect(screen.getByRole('button', { name: /Exact title \+ contributor/ })).toHaveAttribute('aria-expanded', 'true')
    expect(screen.getByRole('button', { name: /Exact title \+ primary author/ })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByText('This result')).toBeInTheDocument()
  })

  it('steps expand and collapse', async () => {
    open(null)
    const step = screen.getByRole('button', { name: /Exact title \+ primary author/ })

    await userEvent.click(step)
    expect(step).toHaveAttribute('aria-expanded', 'true')
    await userEvent.click(step)
    expect(step).toHaveAttribute('aria-expanded', 'false')
  })

  it('an example can be tried directly', async () => {
    const onTryExample = vi.fn()
    open(1, onTryExample)

    await userEvent.click(screen.getByRole('button', { name: 'tolkien hobbit' }))

    expect(onTryExample).toHaveBeenCalledWith('tolkien hobbit')
  })
})
