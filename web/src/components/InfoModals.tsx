import { Button, Modal } from 'glisse'
import type { AppInfo } from '../api/models'
import { MAX_QUERY_LENGTH } from '../api/sanitize'

interface InfoModalProps {
  open: boolean
  onClose: () => void
  about: AppInfo | null
}

const unknown = '…'

/** Limits and intended use. Numbers come from GET /api/about, so they match the server's real settings. */
export function UsageModal({ open, onClose, about }: InfoModalProps) {
  const limits = about?.limits
  const rate = limits?.rateLimit

  return (
    <Modal open={open} onOpenChange={(next) => !next && onClose()} title="Usage & limits" footer={<Button variant="filled" onClick={onClose}>Got it</Button>}>
      <div className="info">
        <h3>Searching</h3>
        <ul>
          <li>
            Queries can be up to <b>{limits?.maxQueryLength ?? MAX_QUERY_LENGTH} characters</b>. Titles, authors, characters and years all help.
          </li>
          <li>
            You get up to <b>{limits?.maxResults ?? unknown} results</b>, ordered by match strength.
          </li>
          <li>
            Each search has <b>{limits?.searchBudgetSeconds ?? unknown} seconds</b>. If the book catalogue is slow, try again: repeat searches are much faster.
          </li>
          <li>
            {rate && !rate.enabled ? (
              'There is no limit on how often you can search.'
            ) : (
              <>
                You can search up to <b>{rate?.permitLimit ?? unknown} times</b> every <b>{rate?.windowSeconds ?? unknown} seconds</b>, which protects the free AI
                quota.
              </>
            )}
          </li>
        </ul>
        <h3>What it matches</h3>
        <ul>
          <li>
            Results are <b>works</b>, not specific editions. Words like “illustrated” or “deluxe” are noted but don’t filter results.
          </li>
          <li>Book data comes from Open Library, so coverage depends on its catalogue.</li>
        </ul>
        <h3>AI</h3>
        <ul>
          <li>Gemini reads your query and writes the explanations. If it’s unavailable, the app still works with basic matching and says so.</li>
          <li>AI re-rank only reorders books within the same tier, and may vary between searches.</li>
        </ul>
      </div>
    </Modal>
  )
}

/** What the app is, how it works, what it's built with, and who built it. */
export function AboutModal({ open, onClose, about }: InfoModalProps) {
  return (
    <Modal open={open} onOpenChange={(next) => !next && onClose()} title="About Find That Book" footer={<Button variant="filled" onClick={onClose}>Close</Button>}>
      <div className="info">
        <p>Find That Book turns a messy description of a book into a short, ranked list of likely matches, each with a reason.</p>
        <ol className="howto">
          <li>
            <b>Understand</b>
            <span>Gemini reads your query</span>
          </li>
          <li>
            <b>Search</b>
            <span>Open Library finds candidates</span>
          </li>
          <li>
            <b>Rank &amp; explain</b>
            <span>Clear rules order them</span>
          </li>
        </ol>
        <h3>Built with</h3>
        <p>
          .NET 10 minimal API · React + TypeScript · Glisse (Liquid Glass components) · {about?.ai.provider ?? 'Gemini'}{' '}
          {about && (
            <>
              (<code>{about.ai.model}</code>, {about.ai.configured ? 'configured' : 'not configured on this server'})
            </>
          )}{' '}
          · Open Library
        </p>
        <h3>How AI was used</h3>
        <p>
          At run time, Gemini interprets queries and writes explanations; the ranking itself is plain, tested code. The app was built with Claude as a
          coding assistant, and every line was reviewed by the author.
        </p>
        <h3>Author</h3>
        <p>
          {about?.author ?? 'Justin Neft'} ·{' '}
          <a href={about?.repositoryUrl ?? 'https://github.com/jj0629/infoTrack-homework'} target="_blank" rel="noreferrer">
            Source on GitHub<span className="sr-only"> (opens in a new tab)</span>
          </a>
        </p>
        <p className="fine">
          Book data and covers from Open Library. Glisse is MIT licensed.{about && <> Version {about.version}.</>}
        </p>
      </div>
    </Modal>
  )
}
