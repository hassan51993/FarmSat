import { defineConfig } from '@playwright/test';

// Records the full demo video on REAL, public data (see scripts/demo-video.spec.ts). Needs internet.
// Run from the "demo-video" workflow, or locally with: npm run build && npm run demo-video
export default defineConfig({
  testDir: './scripts',
  testMatch: 'demo-video.spec.ts',
  timeout: 1_500_000,
  outputDir: './demo-video-out/raw',
  use: {
    baseURL: 'http://127.0.0.1:5182',
    viewport: { width: 1280, height: 720 },
    locale: 'en-US',
    deviceScaleFactor: 1,
    video: { mode: 'on', size: { width: 1280, height: 720 } },
  },
  webServer: {
    command: 'dotnet run --project ../src/FarmSat.Api --no-launch-profile',
    url: 'http://127.0.0.1:5182/api/health',
    env: { ASPNETCORE_URLS: 'http://127.0.0.1:5182', FARMSAT_SOURCE: process.env.FARMSAT_SOURCE ?? 'auto' },
    reuseExistingServer: !process.env.CI,
    timeout: 180_000,
  },
});
