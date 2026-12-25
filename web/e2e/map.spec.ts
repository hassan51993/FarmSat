import { expect, test } from '@playwright/test';

// These tests walk the expert view; the simple view for land owners has its own test at the end.
test.beforeEach(async ({ page }, info) => {
  if (!info.title.startsWith('simple view')) await page.addInitScript(() => localStorage.setItem('farmsat.view', 'expert'));
});

test('coordinates in, health overlay on the map', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('wip')).toContainText('Work in progress');
  await page.getByTestId('sample').click();
  await page.getByTestId('demo').check();
  await page.getByTestId('analyze').click();

  await expect(page.getByTestId('summary')).toHaveText(/Vegetation/);
  const overlay = page.locator('img.farmsat-overlay');
  await expect(overlay).toBeVisible();
  const box = await overlay.boundingBox();
  expect(box!.width).toBeGreaterThan(50);
  await expect(page.getByTestId('legend')).toBeVisible();

  await page.getByTestId('layer-savi').click();
  await expect(page.locator('img.farmsat-overlay')).toHaveCount(1);
  await page.getByTestId('layer-ndwi').click();
  await expect(page.getByTestId('water')).toHaveText('0%');

  // The printable report downloads as a PDF.
  const download = page.waitForEvent('download');
  await page.getByTestId('pdf').click();
  expect((await download).suggestedFilename()).toBe('farmsat-report-en.pdf');

  // Health over time: the demo crop grows, and a weak patch in the newest image raises an alert.
  await page.getByTestId('trend').click();
  await expect(page.getByTestId('trend-chart-ndvi')).toBeVisible();
  await expect(page.getByTestId('alert-low-area-up')).toBeVisible();
  await page.getByTestId('metric-ndmi').click();
  await expect(page.getByTestId('trend-chart-ndmi')).toBeVisible();
  await page.getByTestId('metric-water').click();
  await expect(page.getByTestId('trend-chart-water')).toBeVisible();
  await page.getByTestId('metric-ndvi').click();

  // Experimental radar (demo passes here): a chart and a map layer.
  await page.getByTestId('radar').click();
  await expect(page.getByTestId('radar-chart')).toBeVisible();
  await expect(page.getByTestId('layer-radar')).toHaveClass('on');

  // Two dates side by side: three months ago the demo crop was young, so most of the field is greener now.
  await page.getByTestId('compare').click();
  await expect(page.getByTestId('compare-result')).toBeVisible();
  await expect(page.getByTestId('compare-headline')).toHaveText(/Vegetation grew/);
  await expect(page.getByTestId('layer-change')).toHaveClass('on');
  await expect(page.locator('img.farmsat-overlay')).toHaveCount(1);

  // Arabic, right to left, with one click.
  await page.getByTestId('lang').click();
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
  await expect(page.getByTestId('summary')).toHaveText(/حالة الزرع/);
});

test('draw a field on the map, then analyze it', async ({ page }) => {
  // Start zoomed in on the public sample field, so the drawn shape is field-sized (a few hectares).
  await page.goto('/#16/30.4071/30.3908');
  await page.getByRole('button', { name: 'Draw on the map' }).click();
  await page.getByTestId('draw').click();

  const map = page.getByTestId('map');
  const b = (await map.boundingBox())!;
  const cx = b.x + b.width / 2, cy = b.y + b.height / 2;
  for (const [dx, dy] of [[-60, -40], [60, -40], [60, 40], [-60, 40]]) await page.mouse.click(cx + dx, cy + dy);
  await page.mouse.click(cx - 60, cy - 40); // close the polygon on the first point

  await page.getByTestId('demo').check();
  await page.getByTestId('analyze').click();
  await expect(page.getByTestId('result')).toBeVisible();
  await expect(page.locator('img.farmsat-overlay')).toBeVisible();
});

test('several fields from a file, ranked, with one PDF for all', async ({ page }) => {
  await page.goto('/?lang=en');
  await page.getByTestId('tab-fields').click();
  await page.getByTestId('fields-sample').click();
  await expect(page.getByTestId('fields-count')).toHaveText(/7 fields/);
  await page.getByTestId('demo').check();
  await page.getByTestId('fields-analyze').click();

  await expect(page.getByTestId('fields-result')).toBeVisible();
  await expect(page.locator('table.fields tbody tr')).toHaveCount(7);
  await expect(page.locator('img.farmsat-overlay')).toHaveCount(7);
  await page.getByTestId('fields-row-1').click();
  await expect(page.getByTestId('fields-detail')).toBeVisible();

  const download = page.waitForEvent('download');
  await page.getByTestId('fields-pdf').click();
  expect((await download).suggestedFilename()).toBe('farmsat-fields-en.pdf');
});

test('simple view: a traffic light, what to do, and a tap on the field explains the spot', async ({ page }) => {
  await page.goto('/?lang=en');
  await expect(page.getByTestId('tab-fields')).toHaveCount(0);
  await page.getByTestId('sample').click();
  await page.getByTestId('analyze').click();
  await expect(page.getByTestId('verdict')).toBeVisible();
  await expect(page.getByTestId('verdict')).toHaveAttribute('data-light', /green|yellow|red|grey/);
  await expect(page.getByTestId('todo')).not.toBeEmpty();
  await expect(page.locator('img.farmsat-overlay')).toBeVisible();
  await expect(page.getByTestId('weather-lines')).toContainText('mm');
  await page.getByTestId('zones-toggle').click();
  await expect(page.getByTestId('zone-weak')).toBeVisible();
  await page.getByTestId('zones-toggle').click();

  const box = (await page.locator('img.farmsat-overlay').boundingBox())!;
  await page.mouse.click(box.x + box.width / 2, box.y + box.height / 2);
  await expect(page.getByTestId('spot')).toHaveText(/crop|soil|tell/);

  await page.getByTestId('save-name').fill('Test pivot');
  await page.getByTestId('save-field').click();
  await expect(page.getByTestId('my-fields')).toContainText('Test pivot');
  await page.reload();
  await expect(page.getByTestId('my-fields')).toContainText('Test pivot');
  await page.getByText('Test pivot').click();
  await expect(page.getByTestId('since')).toBeVisible();
});

test('the page can be installed on a phone and opens without internet', async ({ page, context }) => {
  await page.goto('/?lang=en');
  const manifest = await page.request.get('/manifest.webmanifest');
  expect(manifest.ok()).toBe(true);
  expect(manifest.headers()['content-type']).toContain('application/manifest+json');
  expect((await manifest.json()).icons.length).toBeGreaterThanOrEqual(2);
  await page.evaluate(() => navigator.serviceWorker.ready);
  await page.reload(); // now the page is controlled by the service worker and saved
  await context.setOffline(true);
  await page.reload();
  await expect(page.getByTestId('wip')).toBeVisible();
  await expect(page.getByTestId('offline')).toBeVisible();
  await context.setOffline(false);
});

test('find a town by name and the map moves there', async ({ page }) => {
  await page.goto('/?lang=en');
  await page.getByTestId('place-q').fill('Sadat');
  await page.getByTestId('place-go').click();
  await page.getByText('Sadat City, Monufia, Egypt').click();
  await expect(page.getByTestId('place-hint')).toBeVisible();
});

test('simple view with a crop: the verdict and the weather go by the crop and its age', async ({ page }) => {
  await page.goto('/?lang=ar');
  await page.getByTestId('sample').click();
  await page.getByTestId('crop').selectOption('wheat');
  await expect(page.getByTestId('analyze')).toBeDisabled();
  const planted = new Date(Date.now() - 100 * 86_400_000).toISOString().slice(0, 10);
  await page.getByTestId('planted').fill(planted);
  await page.getByTestId('analyze').click();
  await expect(page.getByTestId('todo')).toContainText('القمح');
  await expect(page.getByTestId('weather-lines')).toContainText('القمح');
  await page.getByTestId('trend').click();
  await expect(page.getByTestId('trend-expected')).toBeVisible({ timeout: 60_000 });
});
