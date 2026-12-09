import { defineConfig, devices } from '@playwright/test'

const baseURL = process.env.BASE_URL ?? 'http://localhost:5173'

// Guests use a phone: every project runs at the 390 × 844 of an iPhone 13 / 14.
const phone = { viewport: { width: 390, height: 844 }, deviceScaleFactor: 3, isMobile: true, hasTouch: true }

export default defineConfig({
  testDir: './tests',
  outputDir: 'test-results/',
  timeout: 60_000,
  expect: { timeout: 10_000 },
  fullyParallel: true,
  retries: process.env.CI ? 1 : 0,
  forbidOnly: !!process.env.CI,
  workers: process.env.CI ? 2 : undefined,

  reporter: process.env.CI
    ? [['html', { open: 'never', outputFolder: 'playwright-report' }], ['github']]
    : [['html', { outputFolder: 'playwright-report', open: 'never' }], ['line']],

  use: {
    baseURL,
    screenshot: 'only-on-failure',
    video: 'retain-on-failure',
    trace: process.env.CI ? 'on-first-retry' : 'off',
    locale: 'es-ES',
    timezoneId: 'Europe/Madrid',
  },

  projects: [
    {
      name: 'chromium',
      use: { ...devices['Pixel 5'], ...phone, browserName: 'chromium' },
      testIgnore: /screenshots/,
    },
    {
      name: 'webkit',
      // Playwright's WebKit on Linux checks TLS against its own certificate store, which refuses
      // api.stripe.com ("Unacceptable TLS certificate") and leaves Stripe's card form empty.
      // Safari on a phone uses the system's store; this only concerns the test browser.
      use: { ...devices['iPhone 13'], ...phone, browserName: 'webkit', ignoreHTTPSErrors: true },
      testIgnore: /screenshots/,
    },
    // Not a test: regenerates the README captures on demand (npm run screenshots).
    {
      name: 'screenshots',
      use: { ...devices['iPhone 13'], ...phone, browserName: 'chromium' },
      testMatch: /screenshots/,
    },
  ],
})
