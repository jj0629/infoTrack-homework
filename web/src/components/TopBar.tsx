import { Button, Glass } from 'glisse'
import type { DependencyState, ServiceStatus } from '../api/models'

const LABELS: Record<DependencyState | 'checking', string> = {
  live: 'Live',
  noConnection: 'No connection',
  notConfigured: 'Not set up',
  checking: 'Checking…',
}

const SERVICES = [
  ['api', 'API'],
  ['gemini', 'Gemini'],
  ['openLibrary', 'Open Library'],
] as const

interface TopBarProps {
  status: ServiceStatus | null
  onUsage: () => void
  onAbout: () => void
}

/** Live status of each service, plus the Usage & limits and About buttons. */
export function TopBar({ status, onUsage, onAbout }: TopBarProps) {
  return (
    <div className="topbar">
      <Glass className="statusbar" style={{ borderRadius: 999 }} role="status" aria-label="Service status">
        {SERVICES.map(([key, name]) => {
          const state = status?.[key] ?? 'checking'
          return (
            <span key={key} className="svc" data-state={state} data-testid={`status-${key}`}>
              <span className="dot" aria-hidden="true" />
              {name}
              <span className="state">{LABELS[state]}</span>
            </span>
          )
        })}
      </Glass>
      <div className="topbar-actions">
        <Button size="sm" onClick={onUsage}>
          Usage &amp; limits
        </Button>
        <Button size="sm" onClick={onAbout}>
          About
        </Button>
      </div>
    </div>
  )
}
