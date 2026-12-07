import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { createApiClient } from './api/client'
import App from './App'
import { ApiClientProvider } from './hooks/ApiClientProvider'
import './index.css'

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ApiClientProvider client={createApiClient()}>
      <App />
    </ApiClientProvider>
  </StrictMode>,
)
