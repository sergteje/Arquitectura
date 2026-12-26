import { defineConfig, devices } from '@playwright/test'

export default defineConfig({
  testDir: './e2e-demo', testMatch:'**/*.demo.ts', outputDir:'demo-results', fullyParallel:false,
  timeout:900000, retries:0, workers:1, forbidOnly:true,
  reporter:[['line'],['json',{outputFile:'demo-results/results.json'}]],
  // Native recording contexts are defined in demo-support; no traces or screenshots.
  use:{baseURL:'http://localhost:5173',trace:'off',screenshot:'off',video:'off',launchOptions:{slowMo:450}},
  projects:[{name:'chromium',use:{...devices['Desktop Chrome']}}],
  webServer:{command:'npm run dev',url:'http://localhost:5173',reuseExistingServer:false},
  grep:/^(?!.*Weather App).*|should (search, filter|hide, reorder|create a shared view|group filtered rows|expand a leaf group|navigate real filtered rows|edit active filter chips|create new forecast|edit existing forecast|delete forecast)|dirty Weather editor|remote Weather lookup/,
})
