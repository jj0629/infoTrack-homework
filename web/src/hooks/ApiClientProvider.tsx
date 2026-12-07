import type { ReactNode } from 'react'
import type { ApiClient } from '../api/client'
import { ApiClientContext } from './apiClientContext'

/** Makes `client` the ApiClient for everything inside. */
export function ApiClientProvider({ client, children }: { client: ApiClient; children: ReactNode }) {
  return <ApiClientContext.Provider value={client}>{children}</ApiClientContext.Provider>
}
