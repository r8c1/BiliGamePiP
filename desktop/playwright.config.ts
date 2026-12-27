import { defineConfig } from '@playwright/test'

export default defineConfig({
  testDir: './tests',
  timeout: 25_000,
  expect: { timeout: 4000 },
  reporter: 'list',
  workers: 2,
  use: {
    baseURL: 'http://127.0.0.1:4173',
    colorScheme: 'dark',
    launchOptions: { executablePath: process.env.PLAYWRIGHT_CHROMIUM_EXECUTABLE_PATH },
  },
  webServer: {
    command: 'npx vite preview --host 127.0.0.1 --port 4173 --strictPort',
    url: 'http://127.0.0.1:4173',
    reuseExistingServer: false,
  }
})
