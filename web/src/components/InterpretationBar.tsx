import { Glass } from 'glisse'
import type { Interpretation } from '../api/models'

/** "We read this as: Title The Hobbit · Author Tolkien · Year 1937", plus any inferred book. */
export function InterpretationBar({ hypotheses }: { hypotheses: Interpretation[] }) {
  const literal = hypotheses.find((h) => !h.inferred)
  const inferred = hypotheses.find((h) => h.inferred)
  const parts: [string, string][] = []

  if (literal?.title) parts.push(['Title', literal.title])
  if (literal?.author) parts.push(['Author', literal.author])
  if (literal?.year) parts.push(['Year', String(literal.year)])
  if (literal?.keywords.length) parts.push(['Edition words', literal.keywords.join(', ')])
  if (literal?.freeTerms.length) parts.push(['Words', literal.freeTerms.join(', ')])
  if (parts.length === 0 && !inferred) return null

  return (
    <Glass className="interp" style={{ borderRadius: 18 }}>
      We read this as:{' '}
      {parts.map(([label, value], i) => (
        <span key={label}>
          {i > 0 && ' · '}
          <b>{label}</b> {value}
        </span>
      ))}
      {inferred?.title && (
        <>
          {parts.length > 0 && ' · '}
          <span className="inferred">Inferred</span> {inferred.title}
          {inferred.author && <> by {inferred.author}</>}
        </>
      )}
    </Glass>
  )
}
