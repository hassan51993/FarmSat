import { defineConfig } from '@playwright/test';

// Phone-size pictures of the simple view in Arabic, on REAL data over public fields (see scripts/phone-shots.spec.ts).
// Run: npm run build && npx playwright test -c playwright.phone.config.ts
export default defineConfig({
  testDir: './scripts',
  testMatch: 'phone-shots.spec.ts',
  timeout: 600_000,
  outputDir: './phone-shots-out/raw',
  use: {
    baseURL: 'http://127.0.0.1:5182',
    viewport: { width: 412, height: 900 },
    deviceScaleFactor: 2,
    isMobile: true,
    hasTouch: true,
    locale: 'ar-EG',
    geolocation: { latitude: 30.4071, longitude: 30.3908 },
    permissions: ['geolocation'],
  },
  webServer: {
    command: 'dotnet run --project ../src/FarmSat.Api --no-launch-profile',
    url: 'http://127.0.0.1:5182/api/health',
    env: { ASPNETCORE_URLS: 'http://127.0.0.1:5182', FARMSAT_SOURCE: process.env.FARMSAT_SOURCE ?? 'auto' },
    reuseExistingServer: !process.env.CI,
    timeout: 180_000,
  },
});
