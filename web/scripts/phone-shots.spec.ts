import { expect, test, type Page } from '@playwright/test';
import { appendFileSync, existsSync, mkdirSync, readFileSync } from 'node:fs';

// Phone-size pictures of the simple view in Arabic, on REAL data over a public centre pivot on the
// Cairo–Alexandria desert road. Nobody's private land. DEMO_REPLAY works as in demo-video.spec.ts.
const OUT = 'phone-shots-out';
const REPLAY = process.env.DEMO_REPLAY;

async function replay(page: Page) {
  if (!REPLAY) return;
  await page.route('https://tile.openstreetmap.org/**', (r) => {
    const m = /\/(\d+)\/(\d+)\/(\d+)\.png$/.exec(r.request().url());
    const file = m && `${REPLAY}/tiles/${m[1]}/${m[2]}/${m[3]}.png`;
    if (file && existsSync(file)) return r.fulfill({ contentType: 'image/png', body: readFileSync(file) });
    if (m) appendFileSync(`${OUT}/tiles-needed.txt`, `${m[1]}/${m[2]}/${m[3]}\n`);
    return r.fulfill({ status: 404, body: '' });
  });
  for (const name of ['radar', 'weather', 'places']) {
    const file = `${REPLAY}/api/${name}.json`;
    if (existsSync(file)) await page.route(`**/api/${name}**`, (r) => r.fulfill({ contentType: 'application/json', body: readFileSync(file, 'utf8') }));
  }
}

async function shot(page: Page, name: string, el?: string) {
  if (el) await page.getByTestId(el).evaluate((e) => e.scrollIntoView({ block: 'start' }));
  await page.waitForTimeout(800);
  await page.screenshot({ path: `${OUT}/${name}.png` });
}

test('phone pictures of the new features', async ({ page, context }) => {
  mkdirSync(OUT, { recursive: true });
  await page.addInitScript(() => {
    if (!sessionStorage.getItem('shots')) {
      localStorage.clear();
      localStorage.setItem('farmsat.view', 'simple');
      localStorage.setItem('farmsat.lang', 'ar');
      sessionStorage.setItem('shots', '1');
    }
  });
  await replay(page);
  await page.goto('/#6/27.5/30.8');

  await page.getByTestId('place-q').fill('وادي النطرون');
  await page.getByTestId('place-go').click();
  await expect(page.getByTestId('place-list')).toBeVisible();
  await shot(page, '1-place-search', 'place-search');
  await page.getByTestId('place-list').getByRole('button').first().click();
  await page.waitForTimeout(1500);

  await page.getByTestId('gps').click();
  await page.getByTestId('radius').fill('280');
  await page.getByTestId('analyze').click();
  await expect(page.getByTestId('verdict')).toBeVisible({ timeout: 300_000 });
  await expect(page.locator('img.farmsat-overlay')).toBeVisible();
  await page.waitForTimeout(1500);
  await shot(page, '2-verdict', 'verdict');

  const ov = (await page.locator('img.farmsat-overlay').boundingBox())!;
  await page.mouse.click(ov.x + ov.width * 0.25, ov.y + ov.height * 0.72);
  await expect(page.getByTestId('spot')).toBeVisible();
  await shot(page, '3-tap-a-spot');
  await page.keyboard.press('Escape');

  await expect(page.getByTestId('weather')).toBeVisible({ timeout: 60_000 });
  await shot(page, '4-weather', 'weather');

  await page.getByTestId('zones-toggle').click();
  await expect(page.getByTestId('zones')).toBeVisible();
  await page.waitForTimeout(1000);
  await shot(page, '5-zones', 'zones-toggle');
  await page.getByTestId('zones-toggle').click();

  await page.getByTestId('save-name').fill('الدايرة البحرية');
  await page.getByTestId('save-field').click();
  await page.getByTestId('my-fields').getByRole('button').first().click();
  await expect(page.getByTestId('since')).toBeVisible({ timeout: 300_000 });
  await page.locator('.panel').evaluate((el) => el.scrollTo(0, 0));
  await shot(page, '6-saved-fields');
  await shot(page, '6b-since-last-visit', 'verdict');

  await context.setOffline(true);
  await expect(page.getByTestId('offline')).toBeVisible();
  await page.locator('.panel').evaluate((el) => el.scrollTo(0, 0));
  await shot(page, '7-offline-app');
  await context.setOffline(false);
});
