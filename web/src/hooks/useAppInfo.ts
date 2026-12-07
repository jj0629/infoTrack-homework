import { useEffect, useState } from 'react'
import type { AppInfo, RankingRules } from '../api/models'
import { useApiClient } from './apiClientContext'

export interface AppInfoState {
  about: AppInfo | null
  rules: RankingRules | null
  failed: boolean
}

/** The About details, limits and ranking rules: loaded once when the app starts. */
export function useAppInfo(): AppInfoState {
  const client = useApiClient()
  const [state, setState] = useState<AppInfoState>({ about: null, rules: null, failed: false })

  useEffect(() => {
    const controller = new AbortController()
    Promise.all([client.about(controller.signal), client.rankingRules(controller.signal)])
      .then(([about, rules]) => setState({ about, rules, failed: false }))
      .catch(() => {
        if (!controller.signal.aborted) setState((s) => ({ ...s, failed: true }))
      })
    return () => controller.abort()
  }, [client])

  return state
}
