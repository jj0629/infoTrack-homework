import '@testing-library/jest-dom/vitest' // adds DOM matchers such as toBeInTheDocument()
import { cleanup } from '@testing-library/react'

afterEach(() => {
  cleanup()
  window.history.replaceState(null, '', '/') // every test starts at a clean URL
})
