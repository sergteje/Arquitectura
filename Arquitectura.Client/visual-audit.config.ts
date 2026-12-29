import { defineConfig, devices } from '@playwright/test'
export default defineConfig({testDir:'./e2e',testMatch:['visual-audit.spec.ts','organizations.spec.ts'],workers:1,retries:0,reporter:'line',use:{...devices['Desktop Chrome'],baseURL:'http://localhost:5173',trace:'off',screenshot:'off',video:'off'}})
