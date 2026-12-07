import { defineConfig, devices } from '@playwright/test'

/**
 * End-to-end tests: the real UI in real browsers (Chromium and Firefox), with the API mocked per
 * test through request interception (e2e/support/mockApi.ts). No .NET API, Gemini or Open Library
 * needed, so the tests are fast and repeatable. Playwright starts the Vite dev server itself.
 *
 *   npm run e2e:install   # once: download the browsers
 *   npm run e2e           # run everything
 *   npm run e2e -- --project=firefox --headed
 */
export default defineConfig({
  testDir: './e2e',
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: [['list'], ['html', { open: 'never' }]],
  use: {
    baseURL: 'http://localhost:4173',
    trace: 'retain-on-failure',
  },
  projects: [
    { name: 'chromium', use: { ...devices['Desktop Chrome'] } },
    { name: 'firefox', use: { ...devices['Desktop Firefox'] } },
  ],
  webServer: {
    command: 'npm run dev -- --port 4173 --strictPort',
    url: 'http://localhost:4173',
    reuseExistingServer: !process.env.CI,
  },
})
