/// <reference types="vitest/config" />
import react from '@vitejs/plugin-react'
import { defineConfig } from 'vite'

// The .NET API's address during development (see launchSettings.json). In Docker, nginx does this job.
const apiUrl = process.env.API_URL ?? 'http://localhost:5190'

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    // The browser only talks to Vite; Vite forwards /api to the .NET app. Same origin, so no CORS.
    proxy: { '/api': apiUrl },
  },
  test: {
    environment: 'jsdom',
    include: ['src/**/*.test.{ts,tsx}'], // e2e/ belongs to Playwright
    globals: true,
    setupFiles: ['./src/test/setup.ts'],
    restoreMocks: true,
  },
})
