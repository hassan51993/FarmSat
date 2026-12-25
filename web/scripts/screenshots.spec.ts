import { expect, test, type Page } from '@playwright/test';
import { mkdirSync } from 'node:fs';

// A cluster of centre pivots on the Cairo–Alexandria desert road, Egypt: public imagery, nobody's private data.
const FIELD = { latlon: '30.4016, 30.3978', radius: '1300' };
const OUT = '../docs/img';
const FRAMES = `${OUT}/frames`;

async function settle(page: Page, ms = 1500) {
  await page.waitForLoadState('networkidle').catch(() => {});
  await page.waitForTimeout(ms);
}

test.beforeEach(async ({ page }) => page.addInitScript(() => localStorage.setItem('farmsat.view', 'expert')));

test('README screenshots and GIF frames', async ({ page }) => {
  mkdirSync(FRAMES, { recursive: true });
  let frame = 0;
  const shot = async (name?: string) => {
    if (name) await page.screenshot({ path: `${OUT}/${name}.png` });
    await page.screenshot({ path: `${FRAMES}/${String(frame++).padStart(2, '0')}.png` });
  };

  await page.goto('/?lang=en');
  await page.getByTestId('latlon').fill(FIELD.latlon);
  await page.getByTestId('radius').fill(FIELD.radius);
  await settle(page);
  await shot();

  await page.getByTestId('analyze').click();
  await expect(page.locator('img.farmsat-overlay')).toBeVisible({ timeout: 180_000 });

  // Fade the NDVI layer in over the true colour image.
  await page.getByTestId('layer-trueColor').click();
  await settle(page);
  await shot('map-truecolor');
  await page.getByTestId('layer-ndvi').click();
  for (const o of ['0.25', '0.5', '0.75']) {
    await page.getByTestId('opacity').fill(o);
    await page.waitForTimeout(300);
    await shot();
  }
  await page.getByTestId('opacity').fill('0.9');
  await settle(page, 500);
  await shot('map-ndvi');

  await page.getByTestId('layer-savi').click();
  await settle(page, 500);
  await shot('map-savi');
  await page.getByTestId('layer-ndmi').click();
  await settle(page, 500);
  await shot('map-ndmi');
  await page.getByTestId('layer-ndvi').click();

  // The trend reads best for one pivot: the sample field, bare in autumn and planted in December.
  await page.getByTestId('sample').click();
  await page.getByTestId('analyze').click();
  await expect(page.locator('img.farmsat-overlay')).toBeVisible({ timeout: 180_000 });
  await page.getByTestId('trend').click();
  await expect(page.getByTestId('trend-chart-ndvi')).toBeVisible({ timeout: 240_000 });
  await page.getByTestId('trend-chart-ndvi').scrollIntoViewIfNeeded();
  await settle(page, 500);
  await shot('map-trend');
  await page.getByTestId('trend-chart-ndvi').screenshot({ path: `${OUT}/trend-chart.png` });
  await page.getByTestId('metric-ndmi').click();
  await settle(page, 300);
  await page.getByTestId('trend-chart-ndmi').screenshot({ path: `${OUT}/trend-moisture.png` });
  await page.getByTestId('metric-ndvi').click();

  // Two dates side by side: the default is three months before the image, when the pivot was still bare.
  await page.getByTestId('compare').click();
  await expect(page.getByTestId('compare-result')).toBeVisible({ timeout: 180_000 });
  await page.getByTestId('compare-result').scrollIntoViewIfNeeded();
  await settle(page, 800);
  await shot('map-compare');
  await page.getByTestId('compare-result').screenshot({ path: `${OUT}/compare.png` });
  await page.getByTestId('layer-ndvi').click();

  // Several fields from one file: the seven public sample pivots, ranked.
  await page.getByTestId('tab-fields').click();
  await page.getByTestId('fields-sample').click();
  await page.getByTestId('fields-analyze').click();
  await expect(page.getByTestId('fields-result')).toBeVisible({ timeout: 300_000 });
  await expect(page.locator('img.farmsat-overlay')).toHaveCount(7);
  await page.getByTestId('fields-row-1').click();
  await settle(page, 1500);
  await shot('map-fields');
  await page.getByRole('button', { name: 'Coordinates' }).click();
  await page.getByTestId('sample').click();
  await page.getByTestId('analyze').click();
  await expect(page.locator('img.farmsat-overlay')).toBeVisible({ timeout: 180_000 });

  await page.getByTestId('lang').click();
  await page.locator('.panel').evaluate((el) => el.scrollTo(0, 0));
  await settle(page, 500);
  await shot('map-arabic');
});
