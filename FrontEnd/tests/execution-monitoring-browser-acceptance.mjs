import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import fs from 'node:fs';
import http from 'node:http';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const ROOT = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const DIST_DIR = path.join(ROOT, 'FrontEnd', 'dist');
const API_DLL = path.join(ROOT, 'BackEnd', 'src', 'EMG.WebApi', 'bin', 'Release', 'net10.0', 'EMG.WebApi.dll');
const PG_CONN = process.env.EMG_EXECUTION_MONITORING_PG_CONNECTION;
const SCREENSHOT_DIR = process.env.EMG_SCREENSHOT_DIR || path.join(ROOT, 'FrontEnd', 'test-results', 'execution-monitoring');
const ADMIN_EMAIL = process.env.EMG_TEST_ADMIN_EMAIL || 'exec-ci-admin@emg.local';
const ADMIN_PASSWORD = process.env.EMG_TEST_ADMIN_PASSWORD || 'EmgExecCi!2026#9';

assert.ok(PG_CONN, 'EMG_EXECUTION_MONITORING_PG_CONNECTION is required');
assert.ok(fs.existsSync(API_DLL), `Release API DLL missing: ${API_DLL}`);
assert.ok(fs.existsSync(path.join(DIST_DIR, 'index.html')), `Production dist missing: ${DIST_DIR}`);
fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.ico': 'image/x-icon',
  '.json': 'application/json',
  '.webmanifest': 'application/manifest+json',
  '.woff2': 'font/woff2',
  '.woff': 'font/woff'
};

const ONE_PIXEL_PNG = Buffer.from(
  'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+X2dIAAAAASUVORK5CYII=',
  'base64'
);

function startProxy(apiBase) {
  return new Promise((resolve) => {
    const server = http.createServer((req, res) => {
      const urlPath = (req.url || '/').split('?')[0];
      if (urlPath.startsWith('/api/') || urlPath === '/health') {
        const target = new URL(req.url || '/', apiBase);
        const proxyReq = http.request(
          target,
          { method: req.method, headers: { ...req.headers, host: target.host } },
          (proxyRes) => {
            res.writeHead(proxyRes.statusCode || 502, proxyRes.headers);
            proxyRes.pipe(res);
          }
        );
        proxyReq.on('error', (err) => {
          res.writeHead(502);
          res.end(String(err));
        });
        req.pipe(proxyReq);
        return;
      }

      const rel = urlPath === '/' ? 'index.html' : urlPath.replace(/^\/+/, '');
      let filePath = path.join(DIST_DIR, rel);
      if (!filePath.startsWith(DIST_DIR) || !fs.existsSync(filePath) || fs.statSync(filePath).isDirectory()) {
        filePath = path.join(DIST_DIR, 'index.html');
      }
      const ext = path.extname(filePath).toLowerCase();
      res.writeHead(200, { 'Content-Type': MIME[ext] || 'application/octet-stream' });
      fs.createReadStream(filePath).pipe(res);
    });
    server.listen(0, '127.0.0.1', () => {
      const addr = server.address();
      resolve({ server, origin: `http://127.0.0.1:${addr.port}` });
    });
  });
}

async function delay(ms) {
  return new Promise((r) => setTimeout(r, ms));
}

function makeApiClient(origin) {
  const cookies = {};
  async function req(p, method = 'GET', body, expected = 200) {
    const res = await fetch(`${origin}/api/${p}`, {
      method,
      headers: {
        'Content-Type': 'application/json',
        Cookie: Object.entries(cookies).map(([k, v]) => `${k}=${v}`).join('; '),
        'X-CSRF-TOKEN': decodeURIComponent(cookies.emg_csrf ?? '')
      },
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    for (const c of res.headers.getSetCookie()) {
      const pair = c.split(';')[0];
      const idx = pair.indexOf('=');
      cookies[pair.slice(0, idx)] = pair.slice(idx + 1);
    }
    const text = await res.text();
    const ok = expected === 200 ? res.status === 200 || res.status === 201 || res.status === 204 : res.status === expected;
    assert.ok(ok, `${method} ${p} expected ${expected}, got ${res.status}: ${text.slice(0, 600)}`);
    return res.headers.get('content-type')?.includes('json') && text ? JSON.parse(text) : text;
  }
  async function rawStatus(p, method = 'GET', body) {
    const res = await fetch(`${origin}/api/${p}`, {
      method,
      headers: {
        ...(body !== undefined ? { 'Content-Type': 'application/json' } : {}),
        Cookie: Object.entries(cookies).map(([k, v]) => `${k}=${v}`).join('; '),
        'X-CSRF-TOKEN': decodeURIComponent(cookies.emg_csrf ?? '')
      },
      body: body === undefined ? undefined : JSON.stringify(body)
    });
    return res.status;
  }
  return { cookies, req, rawStatus };
}

const workDir = fs.mkdtempSync(path.join(os.tmpdir(), 'emg-exec-browser-'));
const storageRoot = path.join(workDir, 'storage');
fs.mkdirSync(storageRoot, { recursive: true });
const pngFile = path.join(workDir, 'site-progress-photo.png');
fs.copyFileSync(path.join(ROOT, 'FrontEnd', 'public', 'icon-192.png'), pngFile);

let apiProc;
let proxyServer;
let browser;

try {
  apiProc = spawn('dotnet', [API_DLL], {
    cwd: path.join(ROOT, 'BackEnd', 'src', 'EMG.WebApi'),
    env: {
      ...process.env,
      ASPNETCORE_ENVIRONMENT: 'Development',
      ASPNETCORE_URLS: 'http://127.0.0.1:0',
      ConnectionStrings__EmgDb: PG_CONN,
      Security__BootstrapAdmin__Enabled: 'true',
      Security__BootstrapAdmin__Email: ADMIN_EMAIL,
      Security__BootstrapAdmin__DisplayName: 'Execution CI Admin',
      Security__BootstrapAdmin__UserName: 'execciadmin',
      Security__BootstrapAdmin__Password: ADMIN_PASSWORD,
      EmgStorage__AttachmentsRoot: storageRoot,
      Logging__LogLevel__Default: 'Warning',
      'Logging__LogLevel__Microsoft.Hosting.Lifetime': 'Information'
    },
    stdio: ['ignore', 'pipe', 'pipe']
  });

  let apiLog = '';
  apiProc.stdout.on('data', (d) => (apiLog = (apiLog + d).slice(-25000)));
  apiProc.stderr.on('data', (d) => (apiLog = (apiLog + d).slice(-25000)));
  for (let i = 0; i < 200 && !apiLog.includes('Now listening on:') && apiProc.exitCode === null; i++) {
    await delay(200);
  }
  const apiBase = apiLog.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/)?.[1];
  assert.ok(apiBase, `API failed to start: ${apiLog}`);

  const proxy = await startProxy(apiBase);
  proxyServer = proxy.server;
  const origin = proxy.origin;

  const admin = makeApiClient(origin);
  await admin.req('account/csrf');
  await admin.req('account/login', 'POST', { email: ADMIN_EMAIL, password: ADMIN_PASSWORD });
  const rotatedPassword = ADMIN_PASSWORD + 'R1!';
  await admin.req('account/change-password', 'POST', { currentPassword: ADMIN_PASSWORD, newPassword: rotatedPassword });
  await admin.req('account/login', 'POST', { email: ADMIN_EMAIL, password: rotatedPassword });
  await admin.req('account/csrf');

  // Seed Structural, Finishing, and Custom-Section projects
  const structural = await admin.req('projects', 'POST', {
    name: 'برج هيكل خرساني PRO-09A',
    code: 'PRO09A-STR',
    clientName: 'CI Owner',
    projectType: 'Structural',
    officeSharePercentage: 0
  });
  const finishing = await admin.req('projects', 'POST', {
    name: 'فيلا تشطيبات PRO-09A',
    code: 'PRO09A-FIN',
    clientName: 'CI Owner',
    projectType: 'Finishing',
    officeSharePercentage: 0
  });
  const customProj = await admin.req('projects', 'POST', {
    name: 'مشروع أقسام مخصصة PRO-09A',
    code: 'PRO09A-CUST',
    clientName: 'CI Owner',
    projectType: 'Finishing',
    enabledSections: ['أعمال الموقع', 'الدهانات', 'أعمال لاندسكيب'],
    officeSharePercentage: 0
  });

  // Record accounting baseline before any execution monitoring actions
  const baselineFa = await admin.req(`final-accounts/projects/${structural.id}`);

  // Create an engineer assigned ONLY to Structural + Finishing (NOT Custom) to verify project-scoped auth & camera permissions
  const engPassword = 'EmgEng!2026#Pass';
  const engEmail = 'exec-ci-engineer@emg.local';
  const engUser = await admin.req('users', 'POST', {
    userName: 'exec-ci-eng',
    email: engEmail,
    displayName: 'مهندس متابعة التنفيذ',
    password: engPassword,
    roles: ['engineer']
  });
  await admin.req(`users/${engUser.id}/projects/${structural.id}`, 'POST');
  await admin.req(`users/${engUser.id}/projects/${finishing.id}`, 'POST');

  const engineer = makeApiClient(origin);
  await engineer.req('account/csrf');
  await engineer.req('account/login', 'POST', { email: engEmail, password: engPassword });
  const engRotated = engPassword + 'R2!';
  await engineer.req('account/change-password', 'POST', { currentPassword: engPassword, newPassword: engRotated });
  await engineer.req('account/login', 'POST', { email: engEmail, password: engRotated });
  await engineer.req('account/csrf');

  browser = await chromium.launch({ headless: true });

  // ======================== ADMIN BROWSER FLOW ========================
  const adminCtx = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 390, height: 844 } });
  const page = await adminCtx.newPage();
  const pageErrors = [];
  const apiErrors = [];
  page.on('pageerror', (e) => pageErrors.push(e.message));
  page.on('response', async (res) => {
    if (res.url().includes('/api/') && res.status() >= 400) {
      const body = await res.text().catch(() => '');
      apiErrors.push(`${res.request().method()} ${res.url()} -> ${res.status()} ${body.slice(0, 300)}`);
    }
  });
  await adminCtx.addCookies(Object.entries(admin.cookies).map(([name, value]) => ({ name, value, url: origin })));

  // 1. Open Structural Execution Monitoring page & verify incomplete coverage (never substituting missing measurements with zero)
  await page.goto(`${origin}/emg/projects/${structural.id}/execution`, { waitUntil: 'networkidle' });
  await page.getByText('مؤشر الإنجاز الموزون للمشروع').first().waitFor({ state: 'visible', timeout: 15000 });
  await page.getByText('قيد الاستكمال').first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByText('غير مقاس بعد').first().waitFor({ state: 'visible', timeout: 10000 });
  console.log('PASS 1: Incomplete assessment coverage displayed clearly (no zero substitution)');

  // 2. Create & publish an execution update with Concrete=60% + photo upload (gallery & camera capture inputs verified)
  await page.getByRole('button', { name: 'إضافة تحديث تنفيذي' }).first().click();
  const dialog = page.getByRole('dialog');
  await dialog.waitFor({ state: 'visible' });
  await dialog.getByText(/سيظهر التحديث لصاحب المشروع/).waitFor({ state: 'visible' });
  const captureAttr = await dialog.locator('input[type="file"][capture="environment"]').count();
  assert.equal(captureAttr, 1, 'Mobile direct camera capture input must exist');

  await dialog.getByLabel(/القسم التنفيذي/).click();
  await page.getByRole('option', { name: /الخرسانة/ }).first().click();
  await dialog.getByLabel(/عنوان التحديث/).fill('صب أعمدة الدور الأرضي');
  await dialog.getByLabel(/وصف الأعمال المنفّذة/).fill('تم صب جميع أعمدة الدور الأرضي بنجاح في الموقع');
  await dialog.getByLabel(/نسبة إنجاز القسم/).fill('60');
  await dialog.locator('input[type="file"][multiple]').setInputFiles(pngFile);
  await dialog.locator('img').first().waitFor({ state: 'visible', timeout: 10000 });
  await dialog.getByText('جاري تجهيز المرفق...').waitFor({ state: 'hidden', timeout: 10000 }).catch(() => {});
  await dialog.getByRole('button', { name: 'نشر التحديث الآن' }).click();
  try {
    await dialog.waitFor({ state: 'hidden', timeout: 15000 });
  } catch (err) {
    const dialogText = await dialog.innerText().catch(() => '');
    throw new Error(`Update dialog did not close. dialogText=${JSON.stringify(dialogText)} apiErrors=${JSON.stringify(apiErrors)}`, { cause: err });
  }

  await page.getByText('صب أعمدة الدور الأرضي').first().waitFor({ state: 'visible', timeout: 10000 });
  const updatesAfterCreate = await admin.req(`projects/${structural.id}/execution/updates`);
  assert.equal(updatesAfterCreate.length, 1);
  assert.equal(updatesAfterCreate[0].attachmentIds.length, 1);
  const createdUpdateId = updatesAfterCreate[0].id;
  const createdAttId = updatesAfterCreate[0].attachmentIds[0];

  // Verify attachment authorization: assigned engineer gets 200, unassigned project is denied (403/404)
  assert.equal(await engineer.rawStatus(`execution-updates/${createdUpdateId}/media/${createdAttId}/download`), 200);
  const unassignedStatus = await engineer.rawStatus(`projects/${customProj.id}/execution/summary`);
  assert.ok(unassignedStatus === 403 || unassignedStatus === 404, `Expected 403 or 404 for unassigned project, got ${unassignedStatus}`);
  console.log('PASS 2: Update published + photo uploaded + immediate refresh + attachment/project authorization verified');

  // 3. Structural 72% numerical reconciliation: Concrete 60% (w=50) + Steel 80% (w=40) + Excavation 100% (w=10) = 72%
  const strSummaryBefore = await admin.req(`projects/${structural.id}/execution/summary`);
  const steelSec = strSummaryBefore.sections.find((s) => s.name.includes('الحديد'));
  const excSec = strSummaryBefore.sections.find((s) => s.name.includes('الحفر'));
  assert.ok(steelSec && excSec, 'Structural sections must include Steel and Excavation');

  // Record Steel=80% via UI Progress dialog
  await page.locator('div.MuiCard-root.MuiPaper-outlined', { hasText: steelSec.name }).first().getByRole('button', { name: 'تحديث النسبة' }).click();
  const progDialog = page.getByRole('dialog');
  await progDialog.waitFor({ state: 'visible' });
  await progDialog.getByLabel(/نسبة الإنجاز الجديدة/).fill('80');
  await progDialog.getByRole('button', { name: 'حفظ النسبة' }).click();
  await progDialog.waitFor({ state: 'hidden', timeout: 15000 });

  // Record Excavation=100% via UI Progress dialog
  await page.locator('div.MuiCard-root.MuiPaper-outlined', { hasText: excSec.name }).first().getByRole('button', { name: 'تحديث النسبة' }).click();
  await progDialog.waitFor({ state: 'visible' });
  await progDialog.getByLabel(/نسبة الإنجاز الجديدة/).fill('100');
  await progDialog.getByRole('button', { name: 'حفظ النسبة' }).click();
  await progDialog.waitFor({ state: 'hidden', timeout: 15000 });

  const strSummary72 = await admin.req(`projects/${structural.id}/execution/summary`);
  assert.equal(strSummary72.isComplete, true);
  assert.equal(strSummary72.overallProgress, 72);
  assert.equal(strSummary72.assessmentCoverage, 100);
  await page.getByText('72%').first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByText('28%').first().waitFor({ state: 'visible', timeout: 10000 });
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'execution_390_light.png') });
  console.log('PASS 3: Structural weighted progress reconciled to 72% (remaining 28%, coverage 100%)');

  // 4. Audited downward correction (Concrete 60% -> 50% with required reason) -> 67%
  const concreteSec = strSummary72.sections.find((s) => s.name.includes('الخرسانة'));
  await page.locator('div.MuiCard-root.MuiPaper-outlined', { hasText: concreteSec.name }).first().getByRole('button', { name: 'تحديث النسبة' }).click();
  await progDialog.waitFor({ state: 'visible' });
  await progDialog.getByLabel(/نسبة الإنجاز الجديدة/).fill('50');
  await progDialog.getByLabel(/سبب التصحيح المدقق/).fill('إعادة قياس ميداني للخرسانة');
  await progDialog.getByRole('button', { name: 'حفظ النسبة' }).click();
  await progDialog.waitFor({ state: 'hidden', timeout: 15000 });

  const strSummary67 = await admin.req(`projects/${structural.id}/execution/summary`);
  assert.equal(strSummary67.overallProgress, 67);
  await page.getByRole('tab', { name: /سجل التقدم/ }).click();
  await page.getByText('إعادة قياس ميداني للخرسانة').first().waitFor({ state: 'visible', timeout: 10000 });
  console.log('PASS 4: Audited downward correction recorded (60% -> 50%, overall 67%) and visible in Progress History');

  // 5. Hide update with required reason -> content hidden while progress stays 67%
  await page.getByRole('tab', { name: /التحديثات التنفيذية/ }).click();
  await page.getByRole('button', { name: 'إخفاء التحديث' }).first().click();
  const hideDialog = page.getByRole('dialog');
  await hideDialog.waitFor({ state: 'visible' });
  await hideDialog.getByLabel(/سبب الإخفاء/).fill('إخفاء للاختبار المدقق');
  await hideDialog.getByRole('button', { name: 'تأكيد الإخفاء' }).click();
  await hideDialog.waitFor({ state: 'hidden', timeout: 15000 });
  const updatesAfterHide = await admin.req(`projects/${structural.id}/execution/updates`);
  assert.equal(updatesAfterHide.length, 0);
  const strSummaryAfterHide = await admin.req(`projects/${structural.id}/execution/summary`);
  assert.equal(strSummaryAfterHide.overallProgress, 67);
  console.log('PASS 5: Hidden update removed from feed while recorded progress remained 67%');

  // 6. Camera management (admin creates safe HTTPS camera; empty state verified first)
  await page.getByRole('tab', { name: /الكاميرات المباشرة/ }).click();
  await page.getByText(/لم يتم ربط أي كاميرات/).first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByRole('button', { name: 'إضافة كاميرا' }).click();
  const camDialog = page.getByRole('dialog');
  await camDialog.waitFor({ state: 'visible' });
  await camDialog.getByLabel(/اسم الكاميرا/).fill('كاميرا الواجهة الرئيسية');
  await camDialog.getByLabel(/رابط المشاهدة الآمن/).fill('https://cameras.emg-juzor.online/site-a');
  await camDialog.getByLabel(/الموقع بالموقع الإنشائي/).fill('المدخل الشمالي');
  await camDialog.getByRole('button', { name: 'إضافة الكاميرا' }).click();
  await camDialog.waitFor({ state: 'hidden', timeout: 15000 });
  await page.getByText('كاميرا الواجهة الرئيسية').first().waitFor({ state: 'visible', timeout: 10000 });
  console.log('PASS 6: Camera empty state + safe HTTPS camera creation verified');

  // 7. Finishing 61% numerical reconciliation + explicit 0% + custom section project
  const finSummaryInit = await admin.req(`projects/${finishing.id}/execution/summary`);
  const finWeighted = finSummaryInit.sections.filter((s) => s.normalizedWeight > 0);
  // Assign percentages by normalized weight to hit exact 61%:
  // Weights in Finishing catalog are: 25, 20, 20, 20, 15 (sum=100)
  // 25*0.40 (10) + 20*1.00 (20) + 20*0.80 (16) + 20*0.75 (15) + 15*0.00 (0) = 61%
  const w25 = finWeighted.find((s) => s.normalizedWeight === 25);
  const w15 = finWeighted.find((s) => s.normalizedWeight === 15);
  const w20s = finWeighted.filter((s) => s.normalizedWeight === 20);
  assert.ok(w25 && w15 && w20s.length === 3, `Unexpected finishing weights: ${JSON.stringify(finWeighted)}`);
  await admin.req(`projects/${finishing.id}/execution/progress/${w25.id}`, 'POST', { percentage: 40, isCorrection: false });
  await admin.req(`projects/${finishing.id}/execution/progress/${w20s[0].id}`, 'POST', { percentage: 100, isCorrection: false });
  await admin.req(`projects/${finishing.id}/execution/progress/${w20s[1].id}`, 'POST', { percentage: 80, isCorrection: false });
  await admin.req(`projects/${finishing.id}/execution/progress/${w20s[2].id}`, 'POST', { percentage: 75, isCorrection: false });
  const finSummary61 = await admin.req(`projects/${finishing.id}/execution/progress/${w15.id}`, 'POST', { percentage: 0, isCorrection: false });
  assert.equal(finSummary61.isComplete, true);
  assert.equal(finSummary61.overallProgress, 61);
  assert.ok(finSummary61.sections.some((s) => s.id === w15.id && s.completionPercentage === 0 && s.isExplicitZero));

  await page.goto(`${origin}/emg/projects/${finishing.id}/execution`, { waitUntil: 'networkidle' });
  await page.getByText('61%').first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByText('39%').first().waitFor({ state: 'visible', timeout: 10000 });

  // Verify custom section project includes "أعمال لاندسكيب"
  await page.goto(`${origin}/emg/projects/${customProj.id}/execution`, { waitUntil: 'networkidle' });
  await page.getByText('أعمال لاندسكيب').first().waitFor({ state: 'visible', timeout: 10000 });
  console.log('PASS 7: Finishing 61% reconciliation (with explicit 0%) + custom section "أعمال لاندسكيب" verified');

  // 8. Engineer workspace: dashboard quick action + project switching + camera permission restriction
  const engCtx = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 390, height: 844 } });
  const engPage = await engCtx.newPage();
  engPage.on('pageerror', (e) => pageErrors.push(e.message));
  await engCtx.addCookies(Object.entries(engineer.cookies).map(([name, value]) => ({ name, value, url: origin })));
  await engPage.goto(`${origin}/emg/dashboard`, { waitUntil: 'networkidle' });
  const execQuickAction = engPage.locator('a[href*="/execution"]', { hasText: 'متابعة التنفيذ' }).first();
  await execQuickAction.waitFor({ state: 'visible', timeout: 15000 });
  await execQuickAction.click();
  await engPage.waitForURL(/\/emg\/projects\/\d+\/execution/, { timeout: 15000 });
  await engPage.getByText('مؤشر الإنجاز الموزون للمشروع').first().waitFor({ state: 'visible', timeout: 15000 });
  // Engineer must NOT be able to manage cameras
  assert.equal(await engineer.rawStatus(`projects/${structural.id}/execution/cameras`, 'POST', {
    displayName: 'Unauthorized Cam',
    viewingUrl: 'https://cameras.emg-juzor.online/unauth'
  }), 403);
  await engCtx.close();
  console.log('PASS 8: Engineer dashboard quick action + project scope + camera permission enforcement verified');

  // 9. Zero accounting changes assertion
  const finalFa = await admin.req(`final-accounts/projects/${structural.id}`);
  assert.deepEqual(
    [finalFa.totalWorks, finalFa.recognizedOwnerFunding, finalFa.clientBalance],
    [baselineFa.totalWorks, baselineFa.recognizedOwnerFunding, baselineFa.clientBalance]
  );
  console.log('PASS 9: Zero accounting changes confirmed on final-accounts');

  // 10. Capture 320px Light, Desktop 1440 Light & Dark, and Mobile 390 Dark screenshots
  await page.goto(`${origin}/emg/projects/${finishing.id}/execution`, { waitUntil: 'networkidle' });
  await page.setViewportSize({ width: 320, height: 568 });
  await page.waitForTimeout(250);
  const overflow320 = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
  assert.ok(overflow320 <= 1, `320px horizontal overflow detected: ${overflow320}px`);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'execution_320_light.png') });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.waitForTimeout(250);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'execution_1440_light.png') });

  await page.evaluate(() => {
    const raw = localStorage.getItem('berry-config-vite-ts');
    const cfg = raw ? JSON.parse(raw) : {};
    cfg.mode = 'dark';
    localStorage.setItem('berry-config-vite-ts', JSON.stringify(cfg));
  });
  await page.reload({ waitUntil: 'networkidle' });
  await page.waitForTimeout(250);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'execution_1440_dark.png') });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(250);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'execution_390_dark.png') });

  assert.equal(pageErrors.length, 0, `Browser page errors: ${pageErrors.join('; ')}`);
  console.log('ALL_EXECUTION_MONITORING_POSTGRES_BROWSER_ACCEPTANCE_PASSED');
} finally {
  if (browser) await browser.close().catch(() => {});
  if (proxyServer) proxyServer.close();
  if (apiProc && apiProc.exitCode === null) {
    const stopped = once(apiProc, 'exit');
    apiProc.kill();
    await stopped.catch(() => {});
  }
  fs.rmSync(workDir, { recursive: true, force: true });
}
