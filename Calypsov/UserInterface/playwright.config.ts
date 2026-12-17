import { defineConfig } from '@playwright/test'

// No webServer block on purpose: the dev server and the backend are started separately
// (see the project readme), the backend with a throwaway HOME so settings.json is disposable.
export default defineConfig({
  testDir: './e2e',
  use: { baseURL: 'http://localhost:5173' },
})
