import { defineConfig, devices } from '@playwright/test'
export default defineConfig({
  testDir: './e2e', testMatch: 'observability-proof.spec.ts', workers: 1, retries: 0,
  reporter: 'line', outputDir: '/tmp/observability-playwright-private',
  use: { ...devices['Desktop Chrome'], baseURL: 'http://localhost:5173', viewport: { width: 1440, height: 960 },
    trace: 'off', screenshot: 'off', video: 'off' },
})
