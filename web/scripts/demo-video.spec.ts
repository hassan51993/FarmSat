import { expect, test, type Locator, type Page } from '@playwright/test';
import { execFileSync } from 'node:child_process';
import { appendFileSync, existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';

// A full walk-through video of FarmSat on REAL, public data: centre pivots on the Cairo–Alexandria desert road, Egypt.
// Nobody's private land. Run from the "demo-video" workflow, or locally with: npm run build && npm run demo-video
// The waits for satellite data go to demo-waits.json, so the video can be cut down to the parts that move, and the
// time of every caption goes to demo-captions.json, so a narration can be laid on it.
//
// DEMO_REPLAY=<folder> serves map tiles (tiles/z/x/y.png) and the radar, weather and place answers (api/*.json)
// recorded earlier from the real services, for a machine that cannot reach them. Missing tiles are listed in
// tiles-needed.txt.

const PIVOT = { latitude: 30.4071, longitude: 30.3908 };
const OUT = 'demo-video-out';
const REPLAY = process.env.DEMO_REPLAY;
const WAITS: [number, number][] = [];
const CAPTIONS: { id: string; t: number }[] = [];
let t0 = 0;
const now = () => (Date.now() - t0) / 1000;

test.use({ geolocation: PIVOT, permissions: ['geolocation'], acceptDownloads: true });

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

/** Shows a caption and notes when it came, by id, for the narration. */
async function caption(page: Page, id: string, en: string, ar = '') {
  if (id) CAPTIONS.push({ id, t: now() });
  await page.evaluate(([e, a]) => {
    const b = document.getElementById('demo-caption')!;
    if (!e) { b.style.opacity = '0'; return; }
    b.innerHTML = `<div dir="ltr">${e}</div>` + (a ? `<div dir="rtl" style="font-weight:500;font-size:17px;opacity:.9;font-family:'Noto Sans Arabic','Segoe UI',sans-serif">${a}</div>` : '');
    b.style.opacity = '1';
  }, [en, ar]);
  await page.waitForTimeout(700);
}

/** A full-screen card (title, PDF page) over the app. */
async function card(page: Page, id: string, html: string, ms: number) {
  if (id) CAPTIONS.push({ id, t: now() });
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

async function download(page: Page, button: Locator, path: string) {
  await moveTo(page, button);
  const a = now();
  const [d] = await Promise.all([page.waitForEvent('download', { timeout: 300_000 }), button.click()]);
  await d.saveAs(path);
  WAITS.push([a, now()]);
}

async function replay(page: Page) {
  if (!REPLAY) return;
  const api = (name: string) => `${REPLAY}/api/${name}.json`;
  await page.route('https://tile.openstreetmap.org/**', (r) => {
    const m = /\/(\d+)\/(\d+)\/(\d+)\.png$/.exec(r.request().url());
    const file = m && `${REPLAY}/tiles/${m[1]}/${m[2]}/${m[3]}.png`;
    if (file && existsSync(file)) return r.fulfill({ contentType: 'image/png', body: readFileSync(file) });
    if (m) appendFileSync(`${OUT}/tiles-needed.txt`, `${m[1]}/${m[2]}/${m[3]}\n`);
    return r.fulfill({ status: 404, body: '' });
  });
  for (const name of ['radar', 'weather', 'places']) {
    if (!existsSync(api(name))) continue;
    await page.route(`**/api/${name}**`, (r) => r.fulfill({ contentType: 'application/json', body: readFileSync(api(name), 'utf8') }));
  }
}

test('FarmSat full demo video', async ({ page, context }) => {
  t0 = Date.now();
  mkdirSync(OUT, { recursive: true });
  await page.addInitScript(() => {
    if (!sessionStorage.getItem('demo-started')) {
      localStorage.clear();
      localStorage.setItem('farmsat.view', 'simple');
      localStorage.setItem('farmsat.lang', 'ar');
      sessionStorage.setItem('demo-started', '1');
    }
  });
  await replay(page);

  await page.goto('/#6/27.5/30.8');
  await overlays(page);
  await page.waitForTimeout(1500);
  await card(page, 'intro',
    `<div style="text-align:center">
       <div style="font-size:64px;font-weight:700;letter-spacing:1px">FarmSat</div>
       <div style="font-size:26px;margin-top:10px">Free satellite crop health for any field</div>
       <div style="font-size:24px;margin-top:8px;font-family:'Noto Sans Arabic',sans-serif" dir="rtl">صحة المحصول من الأقمار الصناعية مجانًا لأي أرض</div>
       <div style="font-size:18px;margin-top:26px;opacity:.8">Real Sentinel-2 and Sentinel-1 data · public fields on the Cairo–Alexandria desert road</div>
     </div>`, 5000);

  // ---- The simple view, for land owners, in Arabic ----
  await caption(page, 'place', '1 · Find the nearest town by name', 'دوّر على أقرب بلد بالاسم');
  await type(page, page.getByTestId('place-q'), 'الخطاطبة');
  await click(page, page.getByTestId('place-go'), 1200);
  await click(page, page.getByTestId('place-list').getByRole('button').first(), 2500);

  await caption(page, 'gps', '2 · Standing in the field? One tap finds it', 'واقف في الأرض؟ بضغطة نعرف مكانك');
  await click(page, page.getByTestId('gps'), 1500);
  await type(page, page.getByTestId('radius'), '280');
  await caption(page, 'analyze', 'Analyze: the latest clear image from Sentinel-2', 'تحليل: أحدث صورة صافية من القمر الصناعي');
  await click(page, page.getByTestId('analyze'), 200);
  await waitFor(page.getByTestId('verdict'));
  await page.waitForTimeout(1200);

  await caption(page, 'verdict', '3 · A clear light, and what to do this week', 'إشارة واضحة، وتعمل إيه الأسبوع ده');
  await moveTo(page, page.getByTestId('verdict-title'));
  await page.waitForTimeout(2000);
  await moveTo(page, page.getByTestId('todo'));
  await page.waitForTimeout(2500);

  await caption(page, 'tap', '4 · Tap any spot to hear what it is', 'دوس على أي حتة تعرف حالها');
  const ov = (await page.locator('img.farmsat-overlay').boundingBox())!;
  for (const [fx, fy] of [[0.25, 0.72], [0.68, 0.32]]) {
    await page.mouse.move(ov.x + ov.width * fx, ov.y + ov.height * fy, { steps: 14 });
    await page.mouse.click(ov.x + ov.width * fx, ov.y + ov.height * fy);
    await page.waitForTimeout(2600);
  }
  await page.keyboard.press('Escape');

  await caption(page, 'weather', '5 · The weather this week, and the water it draws', 'الجو الأسبوع ده، وكمية المية اللي بيسحبها');
  await waitFor(page.getByTestId('weather'), 60_000);
  await scrollPanel(page, page.getByTestId('weather'));
  await page.waitForTimeout(3500);

  await caption(page, 'zones', '6 · The weak, middle and strong parts', 'الحتت الضعيفة والمتوسطة والقوية');
  await click(page, page.getByTestId('zones-toggle'), 1200);
  await scrollPanel(page, page.getByTestId('zones'));
  await page.waitForTimeout(3500);
  await click(page, page.getByTestId('zones-toggle'), 800);

  await caption(page, 'save', '7 · Save the field; next time see what changed', 'احفظ أرضك، والمرة الجاية تعرف إيه اللي اتغيّر');
  await type(page, page.getByTestId('save-name'), 'الدايرة البحرية');
  await click(page, page.getByTestId('save-field'), 1500);
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await page.waitForTimeout(1200);
  await click(page, page.getByTestId('my-fields').getByRole('button').first(), 200);
  await waitFor(page.getByTestId('since'));
  await scrollPanel(page, page.getByTestId('verdict'));
  await page.waitForTimeout(3000);

  await caption(page, 'pdf', '8 · A report in Arabic, ready to print', 'تقرير بالعربي جاهز للطباعة');
  const pdfPath = `${OUT}/report-ar.pdf`;
  await download(page, page.getByTestId('pdf'), pdfPath);
  try {
    execFileSync('pdftoppm', ['-png', '-r', '70', '-f', '1', '-l', '2', pdfPath, `${OUT}/report-ar`]);
  } catch (e) {
    console.warn('WARNING: pdftoppm missing, the PDF pages are left out of this run:', (e as Error).message);
  }
  await caption(page, '', '');
  readdirSync(OUT).filter((f) => /^report-ar.*\.png$/.test(f)).sort().forEach((p, i) => CAPTIONS.push({ id: `pdf-page-${i + 1}`, t: -1 }));
  let pageNo = 0;
  for (const p of readdirSync(OUT).filter((f) => /^report-ar.*\.png$/.test(f)).sort()) {
    const src = 'data:image/png;base64,' + readFileSync(`${OUT}/${p}`).toString('base64');
    CAPTIONS.find((c) => c.id === `pdf-page-${++pageNo}`)!.t = now();
    await card(page, '', `<img src="${src}" style="height:94vh;box-shadow:0 6px 30px rgba(0,0,0,.6);background:#fff">`, 4500);
  }

  // ---- The expert view, in English ----
  await caption(page, 'expert', '9 · Expert view: every index, in English or Arabic', 'وضع الخبراء: كل المؤشرات');
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await click(page, page.getByTestId('lang'), 900);
  await click(page, page.getByTestId('view'), 1500);
  await scrollPanel(page, page.getByTestId('summary'));
  for (const [key, id, en, ar] of [
    ['trueColor', 'l-tc', 'True colour, as the satellite sees it', 'الصورة الطبيعية'],
    ['savi', 'l-savi', 'SAVI: NDVI corrected for bright sandy soil', 'SAVI: للأرض الرملية'],
    ['ndmi', 'l-ndmi', 'NDMI: moisture in the leaves', 'NDMI: رطوبة الأوراق'],
    ['ndwi', 'l-ndwi', 'NDWI: open water', 'NDWI: المياه المكشوفة'],
    ['ndvi', 'l-ndvi', 'NDVI, with the opacity slider', 'NDVI مع الشفافية'],
  ] as const) {
    await caption(page, id, en, ar);
    await click(page, page.getByTestId(`layer-${key}`), 1800);
  }
  const slider = page.getByTestId('opacity');
  await moveTo(page, slider);
  for (const o of ['0.4', '0.2', '0.6', '0.9']) {
    await slider.fill(o);
    await page.waitForTimeout(400);
  }

  await caption(page, 'trend', '10 · Six months: trend and alerts', 'ستة أشهر: المنحنى والتنبيهات');
  await click(page, page.getByTestId('trend'), 200);
  await waitFor(page.getByTestId('trend-chart-ndvi'), 400_000);
  await scrollPanel(page, page.getByTestId('trend-result'));
  await caption(page, 'trend-ndvi', 'Bare in autumn, planted in December', 'خالية في الخريف، وزُرعت في ديسمبر');
  await page.waitForTimeout(3000);
  await caption(page, 'trend-ndmi', 'Leaf moisture over the same months', 'رطوبة الأوراق في الأشهر نفسها');
  await click(page, page.getByTestId('metric-ndmi'), 2500);
  await click(page, page.getByTestId('metric-ndvi'), 600);

  await caption(page, 'compare', '11 · Compare two dates', 'قارن بين تاريخين');
  await scrollPanel(page, page.getByTestId('compare-before-date'));
  await click(page, page.getByTestId('compare'), 200);
  await waitFor(page.getByTestId('compare-result'));
  await scrollPanel(page, page.getByTestId('compare-result'));
  await caption(page, 'compare-result', 'Blue got greener, red got weaker', 'الأزرق ازداد خضرة، والأحمر ضعف');
  await page.waitForTimeout(3500);

  await caption(page, 'radar', '12 · Experimental: Sentinel-1 radar sees through cloud', 'تجريبي: رادار يرى عبر السحب');
  await scrollPanel(page, page.getByTestId('radar-section'));
  await click(page, page.getByTestId('radar'), 200);
  await waitFor(page.getByTestId('radar-result'));
  await scrollPanel(page, page.getByTestId('radar-section'));
  await page.waitForTimeout(4000);

  await caption(page, 'draw', '13 · Or draw the field by hand', 'أو ارسم الأرض بيدك');
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await click(page, page.getByRole('button', { name: 'Draw on the map' }));
  await click(page, page.getByTestId('draw'), 600);
  const mb = (await page.getByTestId('map').boundingBox())!;
  const cx = mb.x + mb.width / 2, cy = mb.y + mb.height / 2, R = 110;
  const pts: [number, number][] = [];
  for (let i = 0; i < 10; i++) pts.push([cx + R * Math.cos((i * Math.PI) / 5), cy + R * Math.sin((i * Math.PI) / 5)]);
  for (const [x, y] of [...pts, pts[0]]) {
    await page.mouse.move(x, y, { steps: 8 });
    await page.mouse.click(x, y);
    await page.waitForTimeout(160);
  }
  await click(page, page.getByTestId('analyze'), 200);
  await waitFor(page.locator('img.farmsat-overlay'));
  await page.waitForTimeout(2000);

  await caption(page, 'fields', '14 · Many fields from one GeoJSON or KML file', 'حقول كثيرة من ملف واحد');
  await click(page, page.getByTestId('tab-fields'));
  await click(page, page.getByTestId('fields-sample'));
  await click(page, page.getByTestId('fields-analyze'), 200);
  await waitFor(page.getByTestId('fields-result'), 400_000);
  await scrollPanel(page, page.getByTestId('fields-result'));
  await caption(page, 'fields-ranked', 'Ranked: the weakest field comes first', 'مرتبة: الأضعف أولًا');
  await page.waitForTimeout(2500);
  await click(page, page.getByTestId('fields-row-1'), 2500);

  await caption(page, 'export', '15 · One zip with every file: GeoTIFF, CSV, pictures', 'ملف واحد فيه كل شيء');
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await click(page, page.getByRole('button', { name: 'Coordinates' }));
  await click(page, page.getByTestId('sample'), 300);
  await click(page, page.getByTestId('analyze'), 200);
  await waitFor(page.getByTestId('export'));
  await download(page, page.getByTestId('export'), `${OUT}/export.zip`);
  await page.waitForTimeout(1500);

  await caption(page, 'phone', '16 · On the phone like an app, and it opens without internet', 'على الهاتف كتطبيق، ويفتح بلا إنترنت');
  await page.locator('.panel').evaluate((el) => el.scrollTo({ top: 0, behavior: 'smooth' }));
  await context.setOffline(true);
  await page.waitForTimeout(3500);
  await context.setOffline(false);
  await page.waitForTimeout(800);

  await caption(page, '', '');
  await card(page, 'outro',
    `<div style="text-align:center">
       <div style="font-size:56px;font-weight:700">FarmSat</div>
       <div style="font-size:24px;margin-top:12px">Open source · .NET + React · free data, no account</div>
       <div style="font-size:26px;margin-top:22px" dir="ltr">github.com/hassan51993/FarmSat</div>
       <div style="font-size:16px;margin-top:22px;opacity:.75">Work in progress. A hint from satellite images, not an agronomist's advice.</div>
     </div>`, 5000);

  writeFileSync(`${OUT}/demo-waits.json`, JSON.stringify(WAITS));
  writeFileSync(`${OUT}/demo-captions.json`, JSON.stringify(CAPTIONS));
});
