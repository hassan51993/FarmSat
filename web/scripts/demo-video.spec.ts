import { expect, test, type Locator, type Page } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';

// A full walk-through video of FarmSat on REAL, public data: centre pivots on the Cairo–Alexandria desert road, Egypt.
// Nobody's private land. Run from the "demo-video" workflow, or locally with: npm run build && npm run demo-video
// The waits for satellite data are written to demo-waits.json, so the video can be cut down to the parts that move.

const CLUSTER = { latlon: '30.4016, 30.3978', radius: '1300' };
const OUT = 'demo-video-out';
const WAITS: [number, number][] = [];
let t0 = 0;
const now = () => (Date.now() - t0) / 1000;

async function overlays(page: Page) {
  await page.evaluate(() => {
    if (!document.getElementById('demo-cursor')) {
      const c = document.createElement('div');
      c.id = 'demo-cursor';
      c.innerHTML = '<svg width="26" height="26" viewBox="0 0 24 24"><path d="M5 3L19 12L12 13L9 20L5 3Z" fill="white" stroke="black" stroke-width="1.5" stroke-linejoin="round"/></svg>';
      c.style.cssText = 'position:fixed;z-index:999999;pointer-events:none;left:640px;top:360px;filter:drop-shadow(1px 1px 2px rgba(0,0,0,.35))';
      document.body.appendChild(c);
      document.addEventListener('mousemove', (e) => { c.style.left = e.clientX + 'px'; c.style.top = e.clientY + 'px'; });
    }
    if (!document.getElementById('demo-caption')) {
      const b = document.createElement('div');
      b.id = 'demo-caption';
      b.style.cssText = 'position:fixed;left:50%;bottom:22px;transform:translateX(-50%);z-index:999998;pointer-events:none;'
        + 'max-width:1000px;padding:10px 22px;border-radius:10px;background:rgba(10,30,18,.86);color:#fff;text-align:center;'
        + 'font:600 19px/1.35 "Segoe UI",system-ui,sans-serif;opacity:0;transition:opacity .35s';
      document.body.appendChild(b);
    }
  });
}

async function caption(page: Page, en: string, ar = '') {
  await page.evaluate(([e, a]) => {
    const b = document.getElementById('demo-caption')!;
    if (!e) { b.style.opacity = '0'; return; }
    b.innerHTML = `<div dir="ltr">${e}</div>` + (a ? `<div dir="rtl" style="font-weight:500;font-size:17px;opacity:.9;font-family:'Noto Sans Arabic','Segoe UI',sans-serif">${a}</div>` : '');
    b.style.opacity = '1';
  }, [en, ar]);
  await page.waitForTimeout(700);
}

/** A full-screen card (title, PDF page) over the app. */
async function card(page: Page, html: string, ms: number) {
  await page.evaluate((h) => {
    const d = document.createElement('div');
    d.id = 'demo-card';
    d.style.cssText = 'position:fixed;inset:0;z-index:999990;display:flex;align-items:center;justify-content:center;'
      + 'background:rgba(8,24,14,.94);color:#fff;font-family:"Segoe UI",system-ui,sans-serif;opacity:0;transition:opacity .5s';
    d.innerHTML = h;
    document.body.appendChild(d);
    requestAnimationFrame(() => (d.style.opacity = '1'));
  }, html);
  await page.waitForTimeout(ms);
  await page.evaluate(() => {
    const d = document.getElementById('demo-card')!;
    d.style.opacity = '0';
    setTimeout(() => d.remove(), 500);
  });
  await page.waitForTimeout(600);
}

async function moveTo(page: Page, el: Locator) {
  await el.scrollIntoViewIfNeeded();
  await page.waitForTimeout(250);
  const b = await el.boundingBox();
  if (!b) throw new Error('not on screen');
  await page.mouse.move(b.x + b.width / 2, b.y + b.height / 2, { steps: 14 });
  await page.waitForTimeout(300);
}

async function click(page: Page, el: Locator, after = 900) {
  await moveTo(page, el);
  await el.click();
  await page.waitForTimeout(after);
}

async function type(page: Page, el: Locator, text: string) {
  await click(page, el, 200);
  await el.fill('');
  await el.pressSequentially(text, { delay: 45 });
  await page.waitForTimeout(500);
}

/** Waits for satellite data, and notes the wait so it can be cut from the video. */
async function waitFor(el: Locator, timeout = 300_000) {
  const a = now();
  await expect(el).toBeVisible({ timeout });
  WAITS.push([a, now()]);
}

async function scrollPanel(page: Page, el: Locator) {
  await el.evaluate((e) => e.scrollIntoView({ behavior: 'smooth', block: 'start' }));
  await page.waitForTimeout(1200);
}

test.beforeEach(async ({ page }) => page.addInitScript(() => localStorage.setItem('farmsat.view', 'expert')));

test('FarmSat full demo video', async ({ page }) => {
  t0 = Date.now();
  mkdirSync(OUT, { recursive: true });
  // Locally the radar host may be out of reach: REPLAY_RADAR replays a saved, real response.
  if (process.env.REPLAY_RADAR) {
    const body = readFileSync(process.env.REPLAY_RADAR, 'utf8');
    await page.route('**/api/radar', (r) => r.fulfill({ contentType: 'application/json', body }));
  }

  // Start zoomed in on one public pivot, so a drawn shape is field-sized.
  await page.goto('/?lang=en#16/30.4071/30.3908');
  await overlays(page);
  await page.waitForTimeout(1500);
  await card(page,
    `<div style="text-align:center">
       <div style="font-size:64px;font-weight:700;letter-spacing:1px">FarmSat</div>
       <div style="font-size:26px;margin-top:10px">Free satellite crop health for any field</div>
       <div style="font-size:24px;margin-top:8px;font-family:'Noto Sans Arabic',sans-serif" dir="rtl">صحة الزرع من القمر الصناعي ببلاش لأي أرض</div>
       <div style="font-size:18px;margin-top:26px;opacity:.8">Real Sentinel-2 and Sentinel-1 data · public fields on the Cairo–Alexandria desert road</div>
     </div>`, 4500);

  // 1. Draw a field and see NDVI.
  await caption(page, '1 · Draw your field on the map', 'ارسم أرضك على الخريطة');
  await click(page, page.getByRole('button', { name: 'Draw on the map' }));
  await click(page, page.getByTestId('draw'), 600);
  const map = page.getByTestId('map');
  const mb = (await map.boundingBox())!;
  const cx = mb.x + mb.width / 2, cy = mb.y + mb.height / 2, R = 122;
  const pts: [number, number][] = [];
  for (let i = 0; i < 10; i++) pts.push([cx + R * Math.cos((i * Math.PI) / 5), cy + R * Math.sin((i * Math.PI) / 5)]);
  for (const [x, y] of [...pts, pts[0]]) {
    await page.mouse.move(x, y, { steps: 8 });
    await page.mouse.click(x, y);
    await page.waitForTimeout(180);
  }
  await page.waitForTimeout(800);
  await caption(page, 'Analyze: the latest clear Sentinel-2 image, free from ESA', 'تحليل: أحدث صورة صافية من Sentinel-2');
  await click(page, page.getByTestId('analyze'), 200);
  await waitFor(page.locator('img.farmsat-overlay'));
  await page.waitForTimeout(1500);
  await caption(page, 'NDVI: green is healthy crop, red is weak or bare', 'NDVI: الأخضر زرع سليم، والأحمر ضعيف أو أرض فاضية');
  await moveTo(page, page.getByTestId('summary'));
  await page.waitForTimeout(2500);

  // 2. The layers.
  await caption(page, '2 · Five layers from the same image', '٥ طبقات من نفس الصورة');
  for (const [key, en, ar] of [
    ['trueColor', 'True colour, as the satellite sees it', 'الصورة الطبيعية'],
    ['savi', 'SAVI: NDVI corrected for bright sandy soil', 'SAVI: مناسب للأرض الرملية'],
    ['ndmi', 'NDMI: moisture in the leaves', 'NDMI: رطوبة الورق'],
    ['ndwi', 'NDWI: open water', 'NDWI: المية المكشوفة'],
    ['ndvi', 'Back to NDVI, with the opacity slider', 'نرجع لـ NDVI، ونغيّر الشفافية'],
  ] as const) {
    await caption(page, en, ar);
    await click(page, page.getByTestId(`layer-${key}`), 1800);
  }
  const slider = page.getByTestId('opacity');
  await moveTo(page, slider);
  for (const o of ['0.4', '0.2', '0.6', '0.9']) {
    await slider.fill(o);
    await page.waitForTimeout(450);
  }
  await page.waitForTimeout(800);

  // 3. Coordinates instead: a whole cluster of pivots.
  await caption(page, '3 · Or type coordinates and a radius', 'أو اكتب الإحداثيات ونص القطر');
  await click(page, page.getByRole('button', { name: 'Coordinates' }));
  await type(page, page.getByTestId('latlon'), CLUSTER.latlon);
  await type(page, page.getByTestId('radius'), CLUSTER.radius);
  await click(page, page.getByTestId('analyze'), 200);
  await waitFor(page.locator('img.farmsat-overlay'));
  await caption(page, 'A whole cluster of centre pivots at once', 'مجموعة دواير ري محوري مرة واحدة');
  await page.waitForTimeout(3500);

  // 4. Six months on one pivot: trend and alerts.
  await caption(page, '4 · Six months of one pivot: trend and alerts', '٤ · ست شهور على دايرة واحدة: المنحنى والتنبيهات');
  await click(page, page.getByTestId('sample'));
  await click(page, page.getByTestId('analyze'), 200);
  await waitFor(page.locator('img.farmsat-overlay'));
  await page.waitForTimeout(1200);
  await click(page, page.getByTestId('trend'), 200);
  await waitFor(page.getByTestId('trend-chart-ndvi'), 400_000);
  await scrollPanel(page, page.getByTestId('trend-result'));
  await caption(page, 'NDVI over time: bare in autumn, planted in December', 'NDVI مع الوقت: فاضية في الخريف واتزرعت في ديسمبر');
  await page.waitForTimeout(3500);
  if (await page.locator('[data-testid^="alert-"]').count()) {
    await caption(page, 'Alerts flag sudden drops, dry spells and new water', 'التنبيهات بتنبّه لأي نزول مفاجئ أو عطش أو مية جديدة');
  } else {
    await caption(page, 'No alerts here. They would flag sudden drops, dry spells or new water',
      'مفيش تنبيهات هنا. لو فيه نزول مفاجئ أو عطش أو مية جديدة هيظهر تنبيه');
  }
  await page.waitForTimeout(3000);
  await caption(page, 'Leaf moisture over the same months', 'رطوبة الورق في نفس الشهور');
  await click(page, page.getByTestId('metric-ndmi'), 2500);
  if (await page.getByTestId('metric-water').isVisible()) {
    await caption(page, 'And open water', 'والمية المكشوفة');
    await click(page, page.getByTestId('metric-water'), 2200);
  }
  await click(page, page.getByTestId('metric-ndvi'), 600);

  // 5. Two dates side by side.
  await caption(page, '5 · Compare two dates', '٥ · قارن بين تاريخين');
  await scrollPanel(page, page.getByTestId('compare-before-date'));
  await click(page, page.getByTestId('compare'), 200);
  await waitFor(page.getByTestId('compare-result'));
  await scrollPanel(page, page.getByTestId('compare-result'));
  await caption(page, 'Blue got greener, red got weaker, between the two images', 'الأزرق بقى أخضر أكتر، والأحمر ضعف، بين الصورتين');
  await page.waitForTimeout(4000);

  // 6. Experimental radar.
  await caption(page, '6 · Experimental: Sentinel-1 radar sees through cloud', '٦ · تجريبي: رادار Sentinel-1 بيشوف من خلال السحاب');
  await scrollPanel(page, page.getByTestId('radar-section'));
  await click(page, page.getByTestId('radar'), 200);
  await waitFor(page.getByTestId('radar-result'));
  await scrollPanel(page, page.getByTestId('radar-section'));
  await caption(page, 'Radar VH over 90 days, free from Planetary Computer, no account', 'قراءة VH في ٩٠ يوم، ببلاش ومن غير حساب');
  await page.waitForTimeout(4500);

  // 7. Arabic, and the Arabic PDF report.
  await caption(page, '7 · One click to Arabic', '٧ · بضغطة واحدة يبقى عربي');
  await click(page, page.getByTestId('lang'), 1200);
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await page.waitForTimeout(2500);
  await caption(page, 'A PDF report in Arabic, ready to print or send', 'تقرير PDF بالعربي، جاهز للطباعة أو الإرسال');
  const pdfButton = page.getByTestId('pdf');
  await moveTo(page, pdfButton);
  const a = now();
  const [download] = await Promise.all([page.waitForEvent('download', { timeout: 300_000 }), pdfButton.click()]);
  const pdfPath = `${OUT}/report-ar.pdf`;
  await download.saveAs(pdfPath);
  WAITS.push([a, now()]);
  try {
    execFileSync('pdftoppm', ['-png', '-r', '70', '-f', '1', '-l', '2', pdfPath, `${OUT}/report-ar`]);
  } catch (e) {
    console.warn('WARNING: pdftoppm missing, the PDF pages are left out of this run:', (e as Error).message);
  }
  const pages = readdirSync(OUT).filter((f) => /^report-ar.*\.png$/.test(f)).sort();
  await caption(page, '');
  for (const p of pages) {
    const src = 'data:image/png;base64,' + readFileSync(`${OUT}/${p}`).toString('base64');
    await card(page, `<img src="${src}" style="height:94vh;box-shadow:0 6px 30px rgba(0,0,0,.6);background:#fff">`, 4200);
  }
  await click(page, page.getByTestId('lang'), 800);

  // 8. Several fields from one file.
  await caption(page, '8 · Many fields from one GeoJSON or KML file', '٨ · أراضي كتير من ملف واحد');
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await click(page, page.getByTestId('tab-fields'));
  await click(page, page.getByTestId('fields-sample'));
  await click(page, page.getByTestId('fields-analyze'), 200);
  await waitFor(page.getByTestId('fields-result'), 400_000);
  await expect(page.locator('img.farmsat-overlay')).toHaveCount(7);
  await scrollPanel(page, page.getByTestId('fields-result'));
  await caption(page, 'Ranked: the weakest field comes first', 'مترتبة: الأضعف الأول');
  await page.waitForTimeout(3000);
  await click(page, page.getByTestId('fields-row-1'), 2500);
  await click(page, page.getByTestId('fields-row-4'), 2500);

  await caption(page, '');
  await card(page,
    `<div style="text-align:center">
       <div style="font-size:56px;font-weight:700">FarmSat</div>
       <div style="font-size:24px;margin-top:12px">Open source · .NET + React · free data, no account</div>
       <div style="font-size:26px;margin-top:22px" dir="ltr">github.com/hassan51993/FarmSat</div>
       <div style="font-size:16px;margin-top:22px;opacity:.75">Work in progress. NDVI is an indicator, not a diagnosis.</div>
     </div>`, 4500);

  writeFileSync(`${OUT}/demo-waits.json`, JSON.stringify(WAITS));
});
