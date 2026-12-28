import { defineConfig, devices } from '@playwright/test'
import { demoCases } from './e2e-demo/demo-manifest'

const escape = (title: string) => title.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

export default defineConfig({
  testDir: './e2e-demo', testMatch: '**/*.demo.ts', outputDir: 'demo-results', fullyParallel: false,
  timeout: 900000, retries: 0, workers: 1, forbidOnly: true,
  reporter: [['line'], ['json', { outputFile: 'demo-results/results.json' }]],
  // Native recording contexts are defined in demo-support; no traces or screenshots.
  use: { baseURL: 'http://localhost:5173', trace: 'off', screenshot: 'off', video: 'off', launchOptions: { slowMo: 600 } },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: { command: 'npm run dev', url: 'http://localhost:5173', reuseExistingServer: false },
  grep: new RegExp(demoCases.map(item => escape(item.title) + '$').join('|')),
})
