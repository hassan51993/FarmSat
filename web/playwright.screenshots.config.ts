import { defineConfig } from '@playwright/test';

// Makes the README screenshots and GIF frames on REAL Sentinel-2 data over a public farming area
// (centre pivots on the Cairo–Alexandria desert road, Egypt). Needs internet. Not part of CI's tests:
// run it from the "screenshots" workflow, or locally with: npm run build && npm run screenshots
export default defineConfig({
  testDir: './scripts',
  testMatch: 'screenshots.spec.ts',
  timeout: 300_000,
  use: { baseURL: 'http://127.0.0.1:5181', viewport: { width: 1280, height: 760 }, locale: 'en-US', deviceScaleFactor: 1 },
  webServer: {
    command: 'dotnet run --project ../src/FarmSat.Api --no-launch-profile',
    url: 'http://127.0.0.1:5181/api/health',
    env: { ASPNETCORE_URLS: 'http://127.0.0.1:5181', FARMSAT_SOURCE: process.env.FARMSAT_SOURCE ?? 'auto' },
    reuseExistingServer: !process.env.CI,
    timeout: 180_000,
  },
});
