import { defineConfig, devices } from '@playwright/test'
import { readFileSync } from 'node:fs'

const manifest = JSON.parse(readFileSync('e2e-visual/visual-manifest.json', 'utf8')) as {
  expectedTests: number; tests: { title: string }[]
}
if (manifest.tests.length !== manifest.expectedTests || new Set(manifest.tests.map(item => item.title)).size !== manifest.expectedTests)
  throw new Error('Invalid visual fixture manifest')
const escape = (title: string) => title.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

export default defineConfig({
  testDir: './e2e-visual', testMatch: '**/*.visual.ts', outputDir: 'visual-results',
  fullyParallel: false, workers: 1, retries: 0, forbidOnly: true, failOnFlakyTests: true,
  timeout: 180_000,
  reporter: [['line'], ['json', { outputFile: 'visual-results/report.json' }]],
  use: { baseURL: 'http://localhost:5173', trace: 'off', screenshot: 'off', video: 'off' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'], viewport: { width: 1440, height: 900 }, colorScheme: 'light' } }],
  webServer: { command: 'npm run dev', url: 'http://localhost:5173', reuseExistingServer: false },
  grep: new RegExp(manifest.tests.map(item => escape(item.title) + '$').join('|')),
})
