import { useMemo, useState } from 'react'
import { Backdrop } from './components/Backdrop'
import { AboutModal, UsageModal } from './components/InfoModals'
import { RankingRulesModal } from './components/RankingRulesModal'
import { ResultsSection } from './components/ResultsSection'
import { SearchHero } from './components/SearchHero'
import { TopBar } from './components/TopBar'
import { useAppInfo } from './hooks/useAppInfo'
import { useBookSearch } from './hooks/useBookSearch'
import { useServiceStatus } from './hooks/useServiceStatus'
import { useUrlState } from './hooks/useUrlState'

type OpenModal = { kind: 'rules'; tier: number | null } | { kind: 'usage' } | { kind: 'about' } | null

/**
 * The whole page. State lives in three places: the search in the URL (useUrlState), its results
 * (useBookSearch), and which modal is open (here). Components below only receive props.
 */
export default function App() {
  const [{ query, rerank }, setSearch] = useUrlState()
  const search = useBookSearch(query, rerank)
  const status = useServiceStatus()
  const { about, rules, failed: infoFailed } = useAppInfo()
  const [modal, setModal] = useState<OpenModal>(null)

  // Tier labels come from the API (one source of truth with the server).
  const tierLabels = useMemo(() => new Map(rules?.tiers.map((t) => [t.tier, t.label])), [rules])
  const close = () => setModal(null)

  return (
    <>
      <Backdrop />
      <main className="page">
        <TopBar status={status} onUsage={() => setModal({ kind: 'usage' })} onAbout={() => setModal({ kind: 'about' })} />
        <SearchHero
          key={query} // a new form whenever the URL's query changes (see SearchHero)
          query={query}
          rerank={rerank}
          loading={search.status === 'loading'}
          onSearch={(q, r) => setSearch({ query: q, rerank: r })}
        />
        <ResultsSection
          search={search}
          gemini={status?.gemini}
          tierLabels={tierLabels}
          onTierClick={(tier) => setModal({ kind: 'rules', tier })}
          onShowRules={() => setModal({ kind: 'rules', tier: null })}
        />
      </main>

      <RankingRulesModal
        open={modal?.kind === 'rules'}
        onClose={close}
        rules={rules}
        rulesFailed={infoFailed}
        currentTier={modal?.kind === 'rules' ? modal.tier : null}
        onTryExample={(example) => {
          close()
          setSearch({ query: example, rerank })
        }}
      />
      <UsageModal open={modal?.kind === 'usage'} onClose={close} about={about} />
      <AboutModal open={modal?.kind === 'about'} onClose={close} about={about} />
    </>
  )
}
