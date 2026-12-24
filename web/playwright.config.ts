import { defineConfig, devices } from '@playwright/test';

// End-to-end test of the map flow against the real API, using the offline demo scene,
// so it needs no internet and no account. Run: npm run build && npx playwright install chromium && npm run e2e
export default defineConfig({
  testDir: './e2e',
  timeout: 60_000,
  use: { baseURL: 'http://127.0.0.1:5180', trace: 'retain-on-failure' },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: 'dotnet run --project ../src/FarmSat.Api --no-launch-profile',
    url: 'http://127.0.0.1:5180/api/health',
    env: { ASPNETCORE_URLS: 'http://127.0.0.1:5180', FARMSAT_SOURCE: 'demo' },
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
  },
});
