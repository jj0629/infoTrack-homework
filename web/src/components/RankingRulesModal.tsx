import { Button, Modal, Spinner } from 'glisse'
import { Fragment, useState } from 'react'
import type { RankingRules } from '../api/models'
import { TIER_REQUIREMENTS } from '../lib/content'

interface RankingRulesModalProps {
  open: boolean
  onClose: () => void
  rules: RankingRules | null
  rulesFailed: boolean
  /** The tier of the result whose badge was clicked: that step starts open and is marked. */
  currentTier: number | null
  onTryExample: (query: string) => void
}

/** "How results are ranked": the tiers as a ladder; each step expands to show its rule and an example. */
export function RankingRulesModal({ open, onClose, rules, rulesFailed, currentTier, onTryExample }: RankingRulesModalProps) {
  return (
    <Modal open={open} onOpenChange={(next) => !next && onClose()} title="How results are ranked" footer={<Button variant="filled" onClick={onClose}>Got it</Button>}>
      {rules ? (
        // key: a fresh ladder (with the right step open) each time it's opened for a different tier.
        <Ladder key={`${open}-${currentTier}`} rules={rules} currentTier={currentTier} onTryExample={onTryExample} />
      ) : rulesFailed ? (
        <p className="rules-intro">The ranking rules couldn’t be loaded. Please try again later.</p>
      ) : (
        <Spinner aria-label="Loading the ranking rules" />
      )}
    </Modal>
  )
}

function Ladder({ rules, currentTier, onTryExample }: { rules: RankingRules; currentTier: number | null; onTryExample: (query: string) => void }) {
  const [openTier, setOpenTier] = useState<number | null>(currentTier)

  return (
    <div>
      <p className="rules-intro">Every result lands on one step. Higher steps are stronger matches. Select a step for details.</p>
      <ol className="ladder">
        {rules.tiers.map((tier) => {
          const expanded = openTier === tier.tier
          const requirement = TIER_REQUIREMENTS[tier.key]
          const detailsId = `tier-details-${tier.tier}`
          return (
            <li
              key={tier.tier}
              data-open={expanded ? '' : undefined}
              data-current={currentTier === tier.tier ? '' : undefined}
              style={{ marginLeft: `${(tier.tier - 1) * 14}px` }}
            >
              <button type="button" className="ladder-head" aria-expanded={expanded} aria-controls={detailsId} onClick={() => setOpenTier(expanded ? null : tier.tier)}>
                <span className="step" aria-hidden="true">
                  {tier.tier}
                </span>
                <span className="ladder-label">
                  <b>
                    <span className="sr-only">Tier {tier.tier}: </span>
                    {tier.label}
                  </b>
                  <small>
                    e.g. <code>{tier.exampleQuery}</code>
                  </small>
                </span>
                {currentTier === tier.tier && <span className="yours">This result</span>}
                <span className="chev" aria-hidden="true" />
              </button>
              <div className="ladder-more" id={detailsId} role="region" aria-label={`Tier ${tier.tier} details`}>
                <div>
                  <p>{tier.description}</p>
                  <dl>
                    <dt>Title</dt>
                    <dd>
                      <span className="pill" data-tone={requirement.title[1]}>
                        {requirement.title[0]}
                      </span>
                    </dd>
                    <dt>Author</dt>
                    <dd>
                      <span className="pill" data-tone={requirement.author[1]}>
                        {requirement.author[0]}
                      </span>
                    </dd>
                    <dt>Example</dt>
                    <dd>
                      <button type="button" className="try" onClick={() => onTryExample(tier.exampleQuery)} tabIndex={expanded ? 0 : -1}>
                        <code>{tier.exampleQuery}</code>
                      </button>{' '}
                      → {tier.exampleOutcome}
                    </dd>
                  </dl>
                </div>
              </div>
            </li>
          )
        })}
      </ol>
      <div className="within">
        <b>Within a tier</b>
        {rules.withinTierOrder.map((rule, i) => (
          <Fragment key={rule}>
            {i > 0 && <i aria-hidden="true">→</i>}
            <span>{rule}</span>
          </Fragment>
        ))}
      </div>
    </div>
  )
}
