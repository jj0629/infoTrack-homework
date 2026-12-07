import { useEffect, useState } from 'react'
import type { ServiceStatus } from '../api/models'
import { useApiClient } from './apiClientContext'

export const STATUS_POLL_MS = 60_000

/** When the API itself can't be reached, nothing behind it can be known either. */
export const API_UNREACHABLE: ServiceStatus = { api: 'noConnection', gemini: 'noConnection', openLibrary: 'noConnection', checkedAt: null }

/**
 * Service status for the status pills: checked on load, every minute, and whenever the user comes
 * back to the tab. Returns null until the first answer. The API caches its probes for 60 s, so
 * polling is cheap.
 */
export function useServiceStatus(pollMs = STATUS_POLL_MS): ServiceStatus | null {
  const client = useApiClient()
  const [status, setStatus] = useState<ServiceStatus | null>(null)

  useEffect(() => {
    let controller = new AbortController()

    const check = () => {
      controller.abort() // drop a check that's still running
      controller = new AbortController()
      const { signal } = controller
      client
        .status(signal)
        .then((next) => setStatus(next))
        .catch(() => {
          if (!signal.aborted) setStatus(API_UNREACHABLE)
        })
    }

    const onVisible = () => {
      if (document.visibilityState === 'visible') check()
    }

    check()
    const timer = window.setInterval(check, pollMs)
    document.addEventListener('visibilitychange', onVisible)
    return () => {
      controller.abort()
      window.clearInterval(timer)
      document.removeEventListener('visibilitychange', onVisible)
    }
  }, [client, pollMs])

  return status
}
