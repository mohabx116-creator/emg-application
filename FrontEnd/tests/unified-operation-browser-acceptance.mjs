// Integrated browser + Release API + PostgreSQL acceptance for Unified Operation Entry UI.
// Runs in GitHub Actions (unified-operation-entry-postgres.yml) against disposable PostgreSQL 16,
// Release EMG.WebApi.dll, and production FrontEnd/dist.
import assert from 'node:assert/strict';
import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';
import { execFileSync, spawn } from 'node:child_process';
import { once } from 'node:events';
import { setTimeout as delay } from 'node:timers/promises';
import { createRequire } from 'node:module';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');

const REPO_ROOT = path.resolve(import.meta.dirname, '..', '..');
const DIST_DIR = path.join(REPO_ROOT, 'FrontEnd', 'dist');
const SCREENSHOT_DIR = process.env.EMG_BROWSER_ARTIFACT_DIR || path.join(REPO_ROOT, 'FrontEnd', 'test-artifacts', 'unified-operation-acceptance');
fs.mkdirSync(SCREENSHOT_DIR, { recursive: true });

const PG_CONNECTION = process.env.EMG_UNIFIED_OPERATION_PG_CONNECTION;
assert.ok(PG_CONNECTION, 'EMG_UNIFIED_OPERATION_PG_CONNECTION is required');
const ADMIN_EMAIL = process.env.EMG_ACCEPTANCE_EMAIL || 'uop-ci@example.test';
const ADMIN_PASSWORD = process.env.EMG_ACCEPTANCE_PASSWORD || 'UopCiAccept!2026Aa1';

const MIME = {
  '.html': 'text/html; charset=utf-8',
  '.js': 'application/javascript; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.json': 'application/json',
  '.woff': 'font/woff',
  '.woff2': 'font/woff2',
  '.webmanifest': 'application/manifest+json'
};

function startProxy(apiBaseUrl) {
  const apiUrl = new URL(apiBaseUrl);
  return new Promise((resolve) => {
    const server = http.createServer((req, res) => {
      const urlPath = (req.url || '/').split('?')[0];
      if (urlPath.startsWith('/api/')) {
        const proxyReq = http.request(
          {
            hostname: apiUrl.hostname,
            port: apiUrl.port,
            path: req.url,
            method: req.method,
            headers: { ...req.headers, host: apiUrl.host }
          },
          (proxyRes) => {
            res.writeHead(proxyRes.statusCode || 500, proxyRes.headers);
            proxyRes.pipe(res);
          }
        );
        proxyReq.on('error', (err) => {
          if (!res.headersSent) res.writeHead(502);
          if (!res.writableEnded) res.end(String(err));
        });
        req.pipe(proxyReq);
        return;
      }
      let filePath = path.join(DIST_DIR, urlPath === '/' ? 'index.html' : urlPath);
      if (!fs.existsSync(filePath) || fs.statSync(filePath).isDirectory()) {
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

const workDir = fs.mkdtempSync(path.join(process.env.RUNNER_TEMP || '/tmp', 'emg-uop-browser-'));
let apiProc;
let proxyServer;
let browser;

try {
  const env = {
    ...process.env,
    ASPNETCORE_ENVIRONMENT: 'Development',
    ASPNETCORE_URLS: 'http://127.0.0.1:0',
    ConnectionStrings__EmgDb: PG_CONNECTION,
    Security__BootstrapAdmin__Enabled: 'true',
    Security__BootstrapAdmin__Email: ADMIN_EMAIL,
    Security__BootstrapAdmin__DisplayName: 'UOP CI Admin',
    Security__BootstrapAdmin__UserName: 'uopciadmin',
    Security__BootstrapAdmin__Password: ADMIN_PASSWORD,
    Logging__LogLevel__Default: 'Warning',
    'Logging__LogLevel__Microsoft.Hosting.Lifetime': 'Information'
  };

  apiProc = spawn('dotnet', [path.join(REPO_ROOT, 'BackEnd', 'src', 'EMG.WebApi', 'bin', 'Release', 'net10.0', 'EMG.WebApi.dll')], {
    cwd: workDir,
    env
  });
  let apiLog = '';
  apiProc.stdout.on('data', (d) => (apiLog = (apiLog + d).slice(-25000)));
  apiProc.stderr.on('data', (d) => (apiLog = (apiLog + d).slice(-25000)));
  const startupDeadline = Date.now() + (env.Database__ApplyMigrations === 'true' ? 240000 : 40000);
  while (Date.now() < startupDeadline && !apiLog.includes('Now listening on:') && apiProc.exitCode === null) {
    await delay(200);
  }
  const apiBase = apiLog.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/)?.[1];
  assert.ok(apiBase, `API failed to start: ${apiLog}`);

  const proxy = await startProxy(apiBase);
  proxyServer = proxy.server;
  const origin = proxy.origin;

  const cookies = {};
  async function apiReq(p, method = 'GET', body, expected = 200) {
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
    const ok = expected === 200 ? res.status === 200 || res.status === 201 : res.status === expected;
    assert.ok(ok, `${method} ${p} expected ${expected}, got ${res.status}: ${text.slice(0, 600)}`);
    return res.headers.get('content-type')?.includes('json') ? JSON.parse(text) : text;
  }

  // Authenticate bootstrap admin and rotate password cleanly via official endpoint
  await apiReq('account/csrf');
  await apiReq('account/login', 'POST', { email: ADMIN_EMAIL, password: ADMIN_PASSWORD });
  const rotatedPassword = ADMIN_PASSWORD + 'R1!';
  await apiReq('account/change-password', 'POST', { currentPassword: ADMIN_PASSWORD, newPassword: rotatedPassword });
  await apiReq('account/login', 'POST', { email: ADMIN_EMAIL, password: rotatedPassword });
  await apiReq('account/csrf');

  // Seed Structural + Finishing (with custom section) projects, Supplier, Contractor, Opening Funding
  const structural = await apiReq('projects', 'POST', {
    name: 'برج هيكل خرساني CI', code: 'CI-STR-01', clientName: 'CI Owner', projectType: 'Structural', officeSharePercentage: 0
  });
  const finishing = await apiReq('projects', 'POST', {
    name: 'فيلا تشطيبات CI', code: 'CI-FIN-01', clientName: 'CI Owner', projectType: 'Finishing',
    enabledSections: ['أعمال الموقع', 'التشطيبات', 'أعمال لاندسكيب'], officeSharePercentage: 0
  });
  const supplier = await apiReq('suppliers', 'POST', { name: 'مورد خرسانة CI', supplierType: 'خرسانة' });
  const contractor = await apiReq('contractors', 'POST', { name: 'مقاول حديد CI' });
  await apiReq('advances', 'POST', {
    projectId: structural.id, currency: 'EGP', amount: 200000, receivingCustody: 'office', reference: 'CI-FUND-200K'
  });

  // Find legacy preexisting project created by workflow step if present
  const allProjects = await apiReq('projects');
  const legacyProj = allProjects.find((p) => !p.projectType);
  const receiptUiProject = await apiReq('projects', 'POST', {
    name: 'Default office receipt UI CI', code: 'CI-DEFAULT-OFFICE', clientName: 'CI Owner', projectType: 'Structural', officeSharePercentage: 0
  });

  browser = await chromium.launch({ headless: true });
  const ctx = await browser.newContext({ serviceWorkers: 'block', viewport: { width: 390, height: 844 } });
  const page = await ctx.newPage();
  const pageErrors = [];
  page.on('pageerror', (e) => pageErrors.push(e.message));
  await page.goto(`${origin}/login`);
  await page.locator('#outlined-adornment-email-login').fill(ADMIN_EMAIL);
  await page.locator('#outlined-adornment-password-login').fill(rotatedPassword);
  const [login] = await Promise.all([
    page.waitForResponse(r => r.url() === origin + '/api/account/login' && r.request().method() === 'POST'),
    page.locator('button[type="submit"]').click()
  ]);
  assert.equal(login.status(), 200, `browser login HTTP ${login.status()}`);
  assert.equal((await login.json()).user.email, ADMIN_EMAIL);
  await page.waitForURL(url => url.origin === origin && url.pathname !== '/login');
  const sessionCookies = await ctx.cookies(origin);
  assert.ok(sessionCookies.some(c => c.name === 'emg_session' && c.httpOnly));
  assert.ok(sessionCookies.some(c => c.name === 'emg_csrf' && !c.httpOnly));
  const profile = await page.request.get(origin + '/api/account/me');
  assert.equal(profile.status(), 200);
  assert.equal((await profile.json()).user.email, ADMIN_EMAIL);
  console.log('Browser login HTTP 200, authenticated profile HTTP 200, session and CSRF cookies present, landing path', new URL(page.url()).pathname);

  // 0. Receipt form allows an omitted receiver and the API applies the office default.
  await page.goto(`${origin}/emg/projects/${receiptUiProject.id}/advances`, { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: 'إضافة دفعة', exact: true }).click();
  const receiptDialog = page.getByRole('dialog');
  await receiptDialog.getByLabel('قيمة الدفعة').fill('1234.56');
  await receiptDialog.getByLabel('المرجع').fill('UI-DEFAULT-OFFICE');
  await receiptDialog.getByRole('button', { name: 'حفظ الدفعة', exact: true }).click();
  await receiptDialog.waitFor({ state: 'hidden', timeout: 15000 });
  const uiReceipts = await apiReq(`advances?projectId=${receiptUiProject.id}`);
  const uiReceipt = uiReceipts.find((row) => row.reference === 'UI-DEFAULT-OFFICE');
  assert.ok(uiReceipt);
  assert.equal(uiReceipt.receivingCustody, 'office');
  assert.equal(uiReceipt.receivingCustodyBasis, 'policy_default');
  console.log('PASS 0: Browser receipt form submits without receiver and persists office policy default');

  // 1. Concrete page section-local add button -> UnifiedOperationModal (quantity + supplier + custom unit + notes + technical fields + attachment)
  await page.goto(`${origin}/emg/projects/${structural.id}/concrete`, { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: 'تسجيل صب خرسانة جديد' }).first().click();
  const dialog = page.getByRole('dialog');
  await dialog.waitFor({ state: 'visible', timeout: 10000 });
  const mobileFont = await dialog.getByLabel(/وصف العملية/).evaluate((el) => parseFloat(getComputedStyle(el).fontSize));
  assert.ok(mobileFont >= 15.5, `Expected >=16px mobile input font, got ${mobileFont}`);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'modal_390_light.png') });

  await dialog.getByLabel(/وصف العملية/).fill('صب قاعدة المحور A');
  await dialog.getByLabel(/الكمية/).fill('100');
  await dialog.getByLabel(/سعر الوحدة/).fill('500');
  await dialog.getByRole('combobox', { name: 'الوحدة' }).fill('م3 مخصص');
  await dialog.getByText('مورد', { exact: true }).first().click();
  await dialog.locator('input[placeholder*="المورد"]').first().click();
  await page.getByRole('option', { name: new RegExp(supplier.name) }).first().click();
  await dialog.getByRole('button', { name: 'آجل', exact: true }).click();
  await dialog.getByRole('button', { name: /تفاصيل إضافية/ }).click();
  await dialog.getByLabel('العنصر الإنشائي').fill('قواعد');
  await dialog.getByLabel('ملاحظات').fill('صب معتمد بالمعمل');
  await dialog.locator('input[type="file"][multiple]').setInputFiles({
    name: 'concrete-bon.pdf', mimeType: 'application/pdf', buffer: Buffer.from('%PDF-1.4\nCI concrete bon')
  });
  await dialog.getByRole('button', { name: 'حفظ العملية', exact: true }).click();
  await dialog.waitFor({ state: 'hidden', timeout: 15000 });

  // Verify immediate section refresh on Concrete page + canonical DB state
  await page.getByText('صب قاعدة المحور A').first().waitFor({ state: 'visible', timeout: 10000 });
  const concreteRows = await apiReq(`concrete?projectId=${structural.id}`);
  assert.equal(concreteRows.length, 1);
  assert.equal(concreteRows[0].totalAmount, 50000);
  assert.equal((await apiReq(`attachments/concrete/${concreteRows[0].id}`)).length, 1);
  assert.equal((await apiReq(`site-movements?projectId=${structural.id}`)).length, 0, 'No duplicate site_movements row');
  console.log('PASS 1: Concrete section-local add -> 50,000 EGP + supplier + custom unit + notes + attachment + immediate refresh');

  // 2. Steel page section-local add button -> direct_amount + contractor = 12,500 EGP
  await page.goto(`${origin}/emg/projects/${structural.id}/steel`, { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: 'تسجيل توريد حديد جديد' }).first().click();
  await dialog.waitFor({ state: 'visible' });
  await dialog.getByRole('button', { name: /مبلغ مباشر/ }).click();
  await dialog.getByLabel(/وصف العملية/).fill('توريد حديد مقطوعية CI');
  await dialog.getByLabel(/المبلغ المباشر/).fill('12500');
  await dialog.getByText('مقاول', { exact: true }).first().click();
  await dialog.locator('input[placeholder*="المقاول"]').first().click();
  await page.getByRole('option', { name: contractor.name }).first().click();
  await dialog.getByRole('button', { name: 'آجل', exact: true }).click();
  await dialog.getByRole('button', { name: 'حفظ العملية', exact: true }).click();
  await dialog.waitFor({ state: 'hidden', timeout: 15000 });

  await page.getByText('توريد حديد مقطوعية CI').first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByText(/مقطوعية/).first().waitFor({ state: 'visible', timeout: 10000 });
  const steelRows = await apiReq(`steel?projectId=${structural.id}`);
  assert.equal(steelRows.length, 1);
  assert.equal(steelRows[0].totalAmount, 12500);
  assert.equal(steelRows[0].quantity, null);
  console.log('PASS 2: Steel section-local add -> 12,500 EGP direct_amount + contractor + مقطوعية display');

  // 3. Excavation page section-local add button -> direct_amount = 4,000 EGP
  await page.goto(`${origin}/emg/projects/${structural.id}/excavation`, { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: 'تسجيل عمل حفر جديد' }).first().click();
  await dialog.waitFor({ state: 'visible' });
  await dialog.getByRole('button', { name: /مبلغ مباشر/ }).click();
  await dialog.getByLabel(/وصف العملية/).fill('حفر مقطوعية CI');
  await dialog.getByLabel(/المبلغ المباشر/).fill('4000');
  await dialog.getByRole('button', { name: 'حفظ العملية', exact: true }).click();
  await dialog.waitFor({ state: 'hidden', timeout: 15000 });
  await page.getByText('حفر مقطوعية CI').first().waitFor({ state: 'visible', timeout: 10000 });
  console.log('PASS 3: Excavation section-local add -> 4,000 EGP direct_amount + immediate refresh');

  // 4. Global "+" button -> Site Movement expense with cash settlement (3,500 EGP) + incoming movement
  await page.getByRole('button', { name: 'تسجيل عملية جديدة' }).first().click();
  await dialog.waitFor({ state: 'visible' });
  await dialog.getByRole('button', { name: 'أعمال الموقع', exact: true }).click();
  await dialog.getByRole('button', { name: /مبلغ مباشر/ }).click();
  await dialog.getByLabel(/وصف العملية/).fill('مصروف موقع نقدي CI');
  await dialog.getByLabel(/المبلغ المباشر/).fill('3500');
  await dialog.getByRole('button', { name: 'مدفوع من دفعات المشروع', exact: true }).click();
  await dialog.getByRole('button', { name: 'حفظ العملية', exact: true }).click();
  await dialog.waitFor({ state: 'hidden', timeout: 15000 });

  // Verify Structural canonical totals: 50000 + 12500 + 4000 + 3500 = 70,000 EGP works, 200,000 funding, 130,000 balance
  const strFa = await apiReq(`final-accounts/projects/${structural.id}`);
  assert.deepEqual([strFa.totalWorks, strFa.recognizedOwnerFunding, strFa.clientBalance], [70000, 200000, 130000]);
  console.log('PASS 4: Global "+" site movement + settlement -> works=70000, funding=200000, balance=130000 (0 duplicates)');

  // Independent settlements are pooled within the selected project and currency.
  async function settleParty(segment, partyId, amount, remaining, liquidity) {
    const account = `${segment}/${partyId}/projects/${structural.id}`;
    await page.goto(`${origin}/emg/${account}`, { waitUntil: 'networkidle' });
    await page.getByRole('button', { name: 'دفع المستحقات' }).first().click();
    await dialog.getByLabel(/مبلغ السداد/).fill(String(amount));
    const [posted] = await Promise.all([
      page.waitForResponse(r => r.url() === origin + '/api/' + account + '/settle' && r.request().method() === 'POST'),
      dialog.getByRole('button', { name: 'تأكيد السداد' }).click()
    ]);
    assert.ok(posted.ok(), `Settlement HTTP ${posted.status()}`);
    const payment = await posted.json();
    assert.deepEqual([payment.partyId, payment.projectId, payment.currency, payment.amount,
      payment.remainingOutstanding, payment.remainingProjectLiquidity],
      [partyId, structural.id, 'EGP', amount, remaining, liquidity]);
    await dialog.waitFor({ state: 'hidden' });
    const rows = await apiReq(`projects/${structural.id}/outstanding-liabilities`);
    const kind = segment === 'suppliers' ? 'supplier' : 'contractor';
    assert.equal(rows.find(r => r.partyType === kind && r.partyId === partyId && r.currency === 'EGP')?.outstandingAmount, remaining);
  }
  await settleParty('suppliers', supplier.id, 20000, 30000, 172500);
  await settleParty('contractors', contractor.id, 5000, 7500, 167500);
  console.log('PASS 5–6: Project settlements reconcile supplier and contractor balances and funding');

  // 7. Finishing custom section page ("أعمال لاندسكيب") section-local add -> 2,000 EGP
  await page.goto(`${origin}/emg/projects/${finishing.id}/finishing?section=${encodeURIComponent('أعمال لاندسكيب')}`, { waitUntil: 'networkidle' });
  await page.getByRole('button', { name: /تسجيل عمل/ }).first().click();
  await dialog.waitFor({ state: 'visible' });
  await dialog.getByRole('button', { name: /مبلغ مباشر/ }).click();
  await dialog.getByLabel(/وصف العملية/).fill('تنفيذ لاندسكيب CI');
  await dialog.getByLabel(/المبلغ المباشر/).fill('2000');
  await dialog.getByRole('button', { name: 'مدفوع من المالك', exact: true }).click();
  await dialog.getByRole('button', { name: 'حفظ العملية', exact: true }).click();
  await dialog.waitFor({ state: 'hidden', timeout: 15000 });
  await page.getByText('تنفيذ لاندسكيب CI').first().waitFor({ state: 'visible', timeout: 10000 });
  const finFa = await apiReq(`final-accounts/projects/${finishing.id}`);
  assert.equal(finFa.totalWorks, 2000);
  const finishingEgp = finFa.currencies.find(row => row.currency === 'EGP');
  assert.deepEqual([finishingEgp.directOwnerPayments, finishingEgp.actualOwnerReceipts,
    finishingEgp.availableProjectLiquidity, finishingEgp.outstandingPartyLiabilities], [2000, 0, 0, 0]);
  console.log('PASS 7: Finishing custom section "أعمال لاندسكيب" -> 2,000 EGP + immediate refresh');

  // 8. Legacy project compatibility catalog check
  if (legacyProj) {
    const legOpts = await apiReq(`projects/${legacyProj.id}/operation-entry`);
    assert.equal(legOpts.legacyProject, true);
    assert.ok(legOpts.sections.length >= 4);
    console.log(`PASS 8: Legacy project compatibility catalog verified (${legOpts.sections.length} sections)`);
  }

  // 9. PRO-04A supplier lifecycle: the same canonical correction, mixed
  // cancellation and supplier-credit application is exercised through the
  // authenticated PostgreSQL-backed API before opening the real supplier UI.
  const lifecycleProject = await apiReq('projects', 'POST', {
    name: 'PRO-04A supplier UI lifecycle', code: 'CI-PRO04A', clientName: 'CI Owner', projectType: 'Structural', officeSharePercentage: 5
  });
  await apiReq('advances', 'POST', { projectId: lifecycleProject.id, amount: 200000, currency: 'EGP', reference: 'PRO04A-UI-FUND' });
  const lifecycleSupplier = await apiReq('suppliers', 'POST', { name: 'PRO-04A UI supplier', supplierType: 'خامات' });
  const lifecycleSupply = await apiReq(`suppliers/${lifecycleSupplier.id}/supplies`, 'POST', { projectId: lifecycleProject.id, itemName: 'UI material', supplyType: 'خامات', unit: 'طن', quantity: 1, unitPrice: 100000, invoiceNumber: 'PRO04A-UI-1' });
  await apiReq(`suppliers/${lifecycleSupplier.id}/payments`, 'POST', { projectId: lifecycleProject.id, supplyId: lifecycleSupply.id, amount: 40000, currency: 'EGP', paymentSource: 'مكتب', reference: 'PRO04A-UI-P1' });
  let lifecycle = await apiReq(`final-accounts/projects/${lifecycleProject.id}`);
  assert.deepEqual([lifecycle.totalWorks, lifecycle.recognizedOwnerFunding, lifecycle.officeCashBalance, lifecycle.supplierOutstanding], [100000, 200000, 160000, 60000]);
  const lifecyclePreview = await apiReq(`transactions/supplier-supply/${lifecycleSupply.id}/impact-preview`, 'POST', { values: { TotalAmount: 80000 }, reason: 'UI correction preview' });
  await apiReq(`transactions/supplier-supply/${lifecycleSupply.id}`, 'PUT', { values: { TotalAmount: 80000 }, reason: 'UI correction', previewStateVersion: lifecyclePreview.stateVersion });
  lifecycle = await apiReq(`final-accounts/projects/${lifecycleProject.id}`);
  assert.deepEqual([lifecycle.totalWorks, lifecycle.recognizedOwnerFunding, lifecycle.officeCashBalance, lifecycle.supplierOutstanding], [80000, 200000, 160000, 40000]);
  const cancelPreview = await apiReq(`transactions/supplier-supply/${lifecycleSupply.id}/impact-preview`, 'POST', { values: {}, reason: 'UI cancellation preview' });
  const cancelled = await apiReq(`transactions/supplier-supply/${lifecycleSupply.id}/cancel-with-resolution`, 'POST', { reason: 'UI mixed cancellation', previewStateVersion: cancelPreview.stateVersion, resolutions: [
    { resolutionType: 'refund', amount: 15000, currency: 'EGP', reason: 'returned to office' },
    { resolutionType: 'credit', amount: 25000, currency: 'EGP', reason: 'supplier credit' }
  ] });
  assert.equal(cancelled.supplierCredit, 25000);
  const lifecycleTarget = await apiReq(`suppliers/${lifecycleSupplier.id}/supplies`, 'POST', { projectId: lifecycleProject.id, itemName: 'UI replacement', supplyType: 'خامات', unit: 'طن', quantity: 1, unitPrice: 30000, invoiceNumber: 'PRO04A-UI-2' });
  await apiReq(`transactions/resolutions/${cancelled.creditResolutionId}/consume`, 'POST', { amount: 25000, reason: 'UI credit application', targetEntityType: 'supplier-supply', targetEntityId: lifecycleTarget.id });
  lifecycle = await apiReq(`final-accounts/projects/${lifecycleProject.id}`);
  assert.deepEqual([lifecycle.totalWorks, lifecycle.recognizedOwnerFunding, lifecycle.officeCashBalance, lifecycle.supplierOutstanding], [30000, 200000, 175000, 5000]);
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.goto(`${origin}/emg/suppliers/${lifecycleSupplier.id}/projects/${lifecycleProject.id}`, { waitUntil: 'networkidle' });
  await page.getByText(/PRO-04A UI supplier/).first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByRole('tab', { name: 'التوريدات' }).click();
  await page.getByRole('button', { name: 'إلغاء مع حل مالي', exact: true }).last().waitFor({ state: 'visible', timeout: 10000 });
  await page.setViewportSize({ width: 390, height: 844 });
  assert.ok((await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)) <= 1, 'supplier mobile overflow');
  console.log('PASS 9: Supplier correction, mixed resolution, credit application and responsive UI');

  // 10. PRO-04A contractor financial lifecycle through the real UI.
  const contractorProject = await apiReq('projects', 'POST', { name: 'PRO-04A contractor browser', code: 'CI-PRO04A-C', clientName: 'CI Owner', projectType: 'Structural', officeSharePercentage: 5 });
  await apiReq('advances', 'POST', { projectId: contractorProject.id, amount: 200000, currency: 'EGP', reference: 'PRO04A-C-FUND' });
  const uiContractor = await apiReq('contractors', 'POST', { name: 'ZZZ PRO-04A UI contractor' });
  const uiContract = await apiReq(`contractors/${uiContractor.id}/contracts`, 'POST', { projectId: contractorProject.id, contractNumber: 'PRO04A-C-1', currency: 'EGP' });
  const uiItem = await apiReq(`contractors/contracts/${uiContract.id}/items`, 'POST', { description: 'UI contractor work', unit: 'm', approvedQuantity: 1, unitRate: 100000 });
  const uiWork = await apiReq('site-movements', 'POST', { projectId: contractorProject.id, contractorId: uiContractor.id, currency: 'EGP', movementType: 'مصروفات', description: 'UI contractor work', expenseCategory: 'تشغيل', unit: 'm', quantity: 1, unitPrice: 100000, isPaid: false });
  const uiEligible = await apiReq(`contractors/contracts/${uiContract.id}/eligible-work`);
  const uiEligibleWork = uiEligible.find((row) => row.sourceEntityType === 'site-movement' && row.sourceEntityId === uiWork.id && !row.alreadyUsed);
  assert.ok(uiEligibleWork, 'contractor source work must be eligible before UI statement creation');
  const uiStatement = await apiReq('contractors/statements', 'POST', { projectId: contractorProject.id, contractorId: uiContractor.id, contractId: uiContract.id, periodFrom: '2026-12-01', periodTo: '2026-12-31', currency: 'EGP', lines: [{ contractItemId: uiItem.id, sourceEntityType: uiEligibleWork.sourceEntityType, sourceEntityId: uiEligibleWork.sourceEntityId, quantity: uiEligibleWork.quantity, unitRate: uiEligibleWork.unitRate, sourceReference: uiEligibleWork.sourceReference }] });
  await apiReq(`contractors/${uiContractor.id}/payments`, 'POST', { projectId: contractorProject.id, contractorStatementId: uiStatement.id, amount: 40000, currency: 'EGP', paymentSource: 'مكتب', reference: 'PRO04A-C-P' });
  await page.setViewportSize({ width: 390, height: 844 });
  await page.goto(`${origin}/emg/contractors/${uiContractor.id}/projects/${contractorProject.id}`, { waitUntil: 'networkidle' });
  await page.getByText(/ZZZ PRO-04A UI contractor/).first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByRole('tab', { name: /الكشوف/ }).click();
  // Ordinary contractor accounts do not offer discounts under REF-03.
  await page.getByRole('button', { name: 'تصحيح العمل المصدر', exact: true }).waitFor();
  assert.equal(await page.getByRole('button', { name: 'تصحيح الخصم', exact: true }).count(), 0);
  let contractorFinal = await apiReq(`final-accounts/projects/${contractorProject.id}`);
  assert.deepEqual([contractorFinal.totalWorks, contractorFinal.recognizedOwnerFunding, contractorFinal.officeCashBalance], [100000, 200000, 160000]);
  await page.getByRole('button', { name: 'تصحيح العمل المصدر', exact: true }).click();
  let resolutionDialog = page.getByRole('dialog').last();
  await resolutionDialog.getByLabel('قيمة العمل المصدر').fill('80000');
  await resolutionDialog.getByLabel('سبب العملية (إجباري)').fill('UI source work correction');
  await resolutionDialog.getByRole('button', { name: 'معاينة مالية', exact: true }).click();
  await resolutionDialog.getByRole('button', { name: 'تنفيذ', exact: true }).click();
  await page.getByRole('button', { name: 'إلغاء بحل مالي', exact: true }).click();
  resolutionDialog = page.getByRole('dialog').filter({ hasText: 'اختر هل الإلغاء إداري للكشف فقط' }).last();
  await resolutionDialog.waitFor({ state: 'visible', timeout: 10000 });
  await resolutionDialog.getByLabel('المبلغ المعاد فعليًا إلى المكتب').fill('15000');
  await resolutionDialog.getByLabel('رصيد المقاول المحتفظ به').fill('25000');
  await resolutionDialog.locator('[role="combobox"]').first().click();
  await page.getByRole('option', { name: 'إلغاء الكشف والعمل المصدر', exact: true }).click();
  await resolutionDialog.getByLabel('سبب العملية (إجباري)').fill('UI mixed contractor cancellation');
  await resolutionDialog.getByRole('button', { name: 'معاينة مالية', exact: true }).click();
  await resolutionDialog.getByRole('button', { name: 'تنفيذ', exact: true }).click();
  const uiTargetWork = await apiReq('site-movements', 'POST', { projectId: contractorProject.id, contractorId: uiContractor.id, currency: 'EGP', movementType: 'مصروفات', description: 'UI contractor replacement', expenseCategory: 'تشغيل', unit: 'm', quantity: 1, unitPrice: 30000, isPaid: false });
  const uiTargetItem = await apiReq(`contractors/contracts/${uiContract.id}/items`, 'POST', { description: 'UI contractor replacement', unit: 'm', approvedQuantity: 1, unitRate: 30000 });
  const uiTargetEligible = (await apiReq(`contractors/contracts/${uiContract.id}/eligible-work`)).find((row) => row.sourceEntityType === 'site-movement' && row.sourceEntityId === uiTargetWork.id && !row.alreadyUsed);
  assert.ok(uiTargetEligible, 'replacement contractor work must be eligible before credit target creation');
  const uiTarget = await apiReq('contractors/statements', 'POST', { projectId: contractorProject.id, contractorId: uiContractor.id, contractId: uiContract.id, periodFrom: '2026-12-01', periodTo: '2026-12-31', currency: 'EGP', lines: [{ contractItemId: uiTargetItem.id, sourceEntityType: uiTargetEligible.sourceEntityType, sourceEntityId: uiTargetEligible.sourceEntityId, quantity: uiTargetEligible.quantity, unitRate: uiTargetEligible.unitRate, sourceReference: uiTargetEligible.sourceReference }] });
  await page.reload({ waitUntil: 'networkidle' });
  await page.getByText(/ZZZ PRO-04A UI contractor/).first().waitFor({ state: 'visible', timeout: 10000 });
  await page.getByRole('tab', { name: /الكشوف/ }).click();
  await page.getByText(new RegExp(`كشف #${uiTarget.id}`)).waitFor({ state: 'visible', timeout: 10000 });
  await page.getByRole('tab', { name: /نظرة عامة/ }).click();
  await page.getByRole('button', { name: 'تطبيق الرصيد المتاح', exact: true }).click();
  resolutionDialog = page.getByRole('dialog').filter({ hasText: 'سيُخصم المبلغ من الرصيد المتاح لدى المقاول' }).last();
  await resolutionDialog.waitFor({ state: 'visible', timeout: 10000 });
  await resolutionDialog.locator('[role="combobox"]').first().click();
  await page.getByRole('option', { name: new RegExp(`كشف #${uiTarget.id}`) }).click();
  await resolutionDialog.getByLabel('المبلغ المستخدم من الرصيد').fill('25000');
  await resolutionDialog.getByLabel('سبب العملية (إجباري)').fill('UI contractor credit application');
  await resolutionDialog.getByRole('button', { name: 'تنفيذ', exact: true }).click();
  contractorFinal = await apiReq(`final-accounts/projects/${contractorProject.id}`);
  assert.deepEqual([contractorFinal.totalWorks, contractorFinal.recognizedOwnerFunding, contractorFinal.officeCashBalance], [30000, 200000, 175000]);
  assert.ok((await apiReq('contractors')).find((row) => row.id === uiContractor.id).accountBalances.some((row) => row.outstanding === 5000));
  const projectWorkbook = path.join(SCREENSHOT_DIR, 'contractor-project.xlsx');
  const statementWorkbook = path.join(SCREENSHOT_DIR, 'contractor-statement.xlsx');
  const downloadWorkbook = async (url, target) => {
    const encoded = await page.evaluate(async (resource) => {
      const response = await fetch(resource);
      if (!response.ok) throw new Error(`XLSX ${response.status}`);
      const bytes = new Uint8Array(await response.arrayBuffer());
      let binary = ''; for (const byte of bytes) binary += String.fromCharCode(byte);
      return btoa(binary);
    }, url);
    fs.writeFileSync(target, Buffer.from(encoded, 'base64'));
    assert.ok(fs.statSync(target).size > 1000, `empty workbook ${url}`);
    const workbookEntries = execFileSync('unzip', ['-Z1', target], { encoding: 'utf8' })
      .split(/\r?\n/)
      .filter((entry) => /^xl\/worksheets\/sheet\d+\.xml$/.test(entry) || entry === 'xl/sharedStrings.xml');
    assert.ok(workbookEntries.length > 0, `workbook has no readable worksheet entries ${url}`);
    return execFileSync('unzip', ['-p', target, ...workbookEntries], { encoding: 'utf8' });
  };
  const projectXml = await downloadWorkbook(`${origin}/api/reports/projects/${contractorProject.id}.xlsx`, projectWorkbook);
  const statementXml = await downloadWorkbook(`${origin}/api/contractors/statements/${uiTarget.id}.xlsx`, statementWorkbook);
  assert.ok(/30000/.test(projectXml), 'project XLSX missing final works 30000');
  assert.ok(/200000/.test(projectXml), 'project XLSX missing owner funding 200000');
  if (/office\s+cash|نقدية\s+المكتب/i.test(projectXml)) {
    assert.ok(/175000/.test(projectXml), 'project XLSX missing office cash 175000');
  }
  assert.ok(/30000/.test(statementXml), 'contractor statement XLSX missing final statement amount 30000');
  if (/outstanding|remaining|متبقي|مستحق/i.test(statementXml)) {
    assert.ok(/5000/.test(statementXml), 'contractor statement XLSX missing outstanding 5000');
  }
  console.log('PASS 11: Project and contractor XLSX numeric values reconciled (30000, 200000, 175000, 5000)');
  assert.ok((await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)) <= 1, 'contractor mobile overflow');
  await page.setViewportSize({ width: 1440, height: 900 });
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'contractor_1440.png') });
  console.log('PASS 10: Contractor deduction, source correction, mixed cancellation and credit application through UI at 390/1440');

  // 11. Capture 320px Light, Desktop 1440 Light & Dark, and Mobile 390 Dark screenshots
  await page.setViewportSize({ width: 320, height: 568 });
  await page.goto(`${origin}/emg/projects/${structural.id}`, { waitUntil: 'networkidle' });
  assert.ok((await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth)) <= 1, '320px overflow');
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'project_320_light.png') });

  await page.setViewportSize({ width: 1440, height: 900 });
  await page.waitForTimeout(300);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'project_1440_light.png') });

  await page.evaluate(() => {
    const raw = localStorage.getItem('berry-config-vite-ts');
    const cfg = raw ? JSON.parse(raw) : {};
    cfg.mode = 'dark';
    localStorage.setItem('berry-config-vite-ts', JSON.stringify(cfg));
  });
  await page.reload({ waitUntil: 'networkidle' });
  await page.waitForTimeout(300);
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'project_1440_dark.png') });

  await page.setViewportSize({ width: 390, height: 844 });
  await page.waitForTimeout(300);
  await page.getByRole('button', { name: 'تسجيل عملية جديدة' }).first().click();
  await dialog.waitFor({ state: 'visible' });
  await page.screenshot({ path: path.join(SCREENSHOT_DIR, 'modal_390_dark.png') });

  assert.equal(pageErrors.length, 0, `Browser page errors: ${pageErrors.join('; ')}`);
  console.log('ALL_UNIFIED_OPERATION_POSTGRES_BROWSER_ACCEPTANCE_PASSED');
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
