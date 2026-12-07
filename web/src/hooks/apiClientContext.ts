import { createContext, useContext } from 'react'
import { createApiClient, type ApiClient } from '../api/client'

// React's version of dependency injection. Angular would provide an ApiService at the root and
// inject() it; here a Context makes one ApiClient available to every component below the provider
// (ApiClientProvider.tsx). The app gets the real client; tests give components a fake.

export const ApiClientContext = createContext<ApiClient>(createApiClient())

/** The ApiClient from the nearest provider (the real one if there is none). */
export function useApiClient(): ApiClient {
  return useContext(ApiClientContext)
}
