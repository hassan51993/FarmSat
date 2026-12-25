import { expect, test } from '@playwright/test';

test('coordinates in, health overlay on the map', async ({ page }) => {
  await page.goto('/');
  await expect(page.getByTestId('wip')).toContainText('Work in progress');
  await page.getByTestId('sample').click();
  await page.getByTestId('demo').check();
  await page.getByTestId('analyze').click();

  await expect(page.getByTestId('summary')).toHaveText(/حالة الزرع/);
  const overlay = page.locator('img.farmsat-overlay');
  await expect(overlay).toBeVisible();
  const box = await overlay.boundingBox();
  expect(box!.width).toBeGreaterThan(50);
  await expect(page.getByTestId('legend')).toBeVisible();

  await page.getByTestId('layer-savi').click();
  await expect(page.locator('img.farmsat-overlay')).toHaveCount(1);
});

test('draw a field on the map, then analyze it', async ({ page }) => {
  // Start zoomed in on the public sample field, so the drawn shape is field-sized (a few hectares).
  await page.goto('/#16/30.4071/30.3908');
  await page.getByRole('button', { name: 'ارسم على الخريطة' }).click();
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
