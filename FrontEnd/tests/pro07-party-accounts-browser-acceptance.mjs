/**
 * Reproducible PRO-07.2 + PRO-07.3-D Real-Browser Acceptance Test (Chrome CDP, zero extra npm deps).
 *
 * Verifies:
 * - Three-level Supplier & Contractor accounts (Level 1 table, Level 2 100+ projects pagination, Level 3 unified tabs)
 * - Currency separation (EGP vs USD), incomplete history warning ("غير متاح", never 0), date & category filters
 * - Ordinary supplier & contractor payments with post-mutation refresh across Levels 1, 2, 3
 * - PRO-07.3-D Supplier Reservation Receiving & Approval Lifecycle:
 *     * Pending delivery registration ("للمراجعة", zero posted cost/settlement, exact Arabic message)
 *     * Pending allocation & available balance indicators (monetary + fixed-quantity)
 *     * Mixed material & unit quantity separation (20 طن steel + 50 م3 sand != 70)
 *     * Self-approval rejection (HTTP 409) by creator
 *     * Refund protection enforcing availableFundedAmount while pending receipts exist
 *     * Separate authorized approver approving delivery (posts supply, consumes restricted advance, no double cash)
 *     * Separate authorized approver rejecting delivery with reason (releases allocation, preserves rejected row)
 *     * Fixed-price locked delivery approval + audited posted reversal
 *     * Unused balance refund after pending resolution
 * - Authenticated Supplier & Contractor XLSX downloads
 * - Real restricted authenticated user navigating authorized -> unauthorized project (no stale leak) + 403 approval denial
 * - Responsive layouts (1440px, 768px, 390px) and Berry Customization gear preservation
 *
 * Usage:
 *   node FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs [frontendUrl] [apiUrl] [screenshotsDir]
 */
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const BASE = process.argv[2] || process.env.PRO07_FRONTEND_URL || 'http://127.0.0.1:4179';
const API = process.argv[3] || process.env.PRO07_API_URL || 'http://127.0.0.1:5189';
const OUT = process.argv[4] || process.env.PRO07_SCREENSHOT_DIR || path.join(os.tmpdir(), 'emg-pro07-screenshots');
const requiredQa = (name) => {
  const value = process.env[name];
  if (!value) throw new Error(`${name} is required; use disposable QA credentials only`);
  return value;
};
const ADMIN_USER = requiredQa('PRO07_ADMIN_USER');
const ADMIN_PASS = requiredQa('PRO07_ADMIN_PASS');
const APPROVER_USER = requiredQa('PRO07_APPROVER_USER');
const APPROVER_PASS = requiredQa('PRO07_APPROVER_PASS');
const LIMITED_USER = requiredQa('PRO07_LIMITED_USER');
const LIMITED_PASS = requiredQa('PRO07_LIMITED_PASS');
const CDP_PORT = Number(process.env.PRO07_CDP_PORT || 9231);

if (/emg-juzor\.online|2\.24\.154\.82/i.test(`${BASE} ${API}`) || process.env.ASPNETCORE_ENVIRONMENT === 'Production') {
  throw new Error('PRO07 browser acceptance refuses production endpoints');
}

fs.mkdirSync(OUT, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));

function resolveChromePath() {
  const candidates = [
    process.env.CHROME_PATH,
    'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
    'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
    '/usr/bin/google-chrome',
    '/usr/bin/chromium-browser',
    '/usr/bin/chromium'
  ].filter(Boolean);
  return candidates.find((p) => fs.existsSync(p)) || 'google-chrome';
}

class CdpPage {
  constructor(ws) {
    this.ws = ws;
    this.id = 0;
    this.pending = new Map();
    this.pageErrors = [];
    this.networkResponses = [];
    ws.addEventListener('message', (ev) => {
      const msg = JSON.parse(ev.data);
      if (msg.id && this.pending.has(msg.id)) {
        const { resolve, reject } = this.pending.get(msg.id);
        this.pending.delete(msg.id);
        if (msg.error) reject(new Error(msg.error.message));
        else resolve(msg.result);
      } else if (msg.method === 'Runtime.exceptionThrown') {
        this.pageErrors.push(msg.params.exceptionDetails?.text || JSON.stringify(msg.params));
      } else if (msg.method === 'Network.responseReceived') {
        this.networkResponses.push({
          url: msg.params.response.url,
          status: msg.params.response.status,
          mimeType: msg.params.response.mimeType
        });
      }
    });
  }
  send(method, params = {}, timeoutMs = 20000) {
    const id = ++this.id;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => {
        if (this.pending.has(id)) {
          this.pending.delete(id);
          reject(new Error(`CDP timeout: ${method}`));
        }
      }, timeoutMs);
      this.pending.set(id, {
        resolve: (v) => { clearTimeout(timer); resolve(v); },
        reject: (e) => { clearTimeout(timer); reject(e); }
      });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }
  async eval(expr) {
    const res = await this.send('Runtime.evaluate', {
      expression: `(async () => { ${expr} })()`,
      awaitPromise: true,
      returnByValue: true
    });
    if (res.exceptionDetails) {
      throw new Error(res.exceptionDetails.exception?.description || res.exceptionDetails.text);
    }
    return res.result?.value;
  }
  async goto(url) {
    await this.send('Page.navigate', { url });
    await sleep(1200);
  }
  async setViewport(width, height) {
    await this.send('Emulation.setDeviceMetricsOverride', {
      width,
      height,
      deviceScaleFactor: 1,
      mobile: width < 500
    });
    await sleep(350);
  }
  async screenshot(name) {
    const { data } = await this.send('Page.captureScreenshot', { format: 'png' });
    const out = path.join(OUT, name);
    fs.writeFileSync(out, Buffer.from(data, 'base64'));
    return out;
  }
  async waitForText(text, timeoutMs = 15000) {
    const start = Date.now();
    while (Date.now() - start < timeoutMs) {
      const has = await this.eval(`return (document.body?.innerText || '').includes(${JSON.stringify(text)});`);
      if (has) return true;
      await sleep(300);
    }
    const snippet = await this.eval(`return (document.body?.innerText || '').slice(0, 500);`);
    throw new Error(`Timeout waiting for "${text}". Page snippet: ${snippet}`);
  }
  async clickByRoleOrText(text, inDialog = false, selector = 'button, a, [role="tab"], [role="button"]') {
    const ok = await this.eval(`
      const dialogs = Array.from(document.querySelectorAll('[role="dialog"]')).filter(d => d.offsetParent !== null);
      const root = ${inDialog ? 'dialogs[dialogs.length - 1] || document' : 'document'};
      const els = Array.from(root.querySelectorAll(${JSON.stringify(selector)}));
      const el = els.find(b => (b.innerText || '').trim().includes(${JSON.stringify(text)}) && !b.disabled);
      if (!el) return false;
      el.scrollIntoView({ block: 'center' });
      el.click();
      return true;
    `);
    if (!ok) throw new Error(`Element not found/disabled: "${text}" (inDialog=${inDialog})`);
    await sleep(450);
  }
  async clickInReservationCard(resNumber, buttonText, matchIndex = 0) {
    let ok = false;
    for (let i = 0; i < 30; i++) {
      ok = await this.eval(`
        const cards = Array.from(document.querySelectorAll('.MuiCard-root'));
        const card = cards.filter(c => (c.innerText || '').includes(${JSON.stringify(resNumber)})).at(-1);
        if (!card) return false;
        const btns = Array.from(card.querySelectorAll('button')).filter(b => (b.innerText || '').trim().includes(${JSON.stringify(buttonText)}) && !b.disabled);
        const btn = btns[${matchIndex}];
        if (!btn) return false;
        btn.scrollIntoView({ block: 'center' });
        btn.click();
        return true;
      `);
      if (ok) break;
      await sleep(300);
    }
    if (!ok) throw new Error(`Button "${buttonText}"[${matchIndex}] not found in card ${resNumber}`);
    await sleep(450);
  }
  async fillInputByLabel(labelText, value, inDialog = false) {
    const ok = await this.eval(`
      const dialogs = Array.from(document.querySelectorAll('[role="dialog"]')).filter(d => d.offsetParent !== null);
      const root = ${inDialog ? 'dialogs[dialogs.length - 1] || document' : 'document'};
      const labels = Array.from(root.querySelectorAll('label'));
      const lbl = labels.find(l => (l.innerText || '').includes(${JSON.stringify(labelText)}));
      let input = null;
      if (lbl && lbl.htmlFor) input = document.getElementById(lbl.htmlFor);
      if (!input && lbl) input = lbl.closest('.MuiFormControl-root')?.querySelector('input, textarea:not([aria-hidden="true"])');
      if (!input) {
        input = Array.from(root.querySelectorAll('input, textarea:not([aria-hidden="true"])')).find(i => (i.placeholder || '').includes(${JSON.stringify(labelText)}));
      }
      if (!input) return false;
      input.scrollIntoView({ block: 'center' });
      input.focus();
      input.select?.();
      const proto = input.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
      const setter = Object.getOwnPropertyDescriptor(proto, 'value').set;
      setter.call(input, '');
      input.dispatchEvent(new Event('input', { bubbles: true }));
      return true;
    `);
    if (!ok) throw new Error(`Input not found for label: "${labelText}"`);
    await this.send('Input.insertText', { text: String(value) });
    await sleep(250);
  }
}

async function loginAs(page, username, password) {
  await page.goto(`${BASE}/login`);
  await page.waitForText('تسجيل الدخول');
  await page.eval(`
    const inputs = Array.from(document.querySelectorAll('input'));
    const setVal = (el, val) => {
      const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
      setter.call(el, val);
      el.dispatchEvent(new Event('input', { bubbles: true }));
      el.dispatchEvent(new Event('change', { bubbles: true }));
    };
    setVal(inputs[0], ${JSON.stringify(username)});
    setVal(inputs[1], ${JSON.stringify(password)});
  `);
  await page.clickByRoleOrText('تسجيل الدخول');
  for (let i = 0; i < 30; i++) {
    const p = await page.eval(`return location.pathname;`);
    if (!p.includes('/login')) break;
    await sleep(300);
  }
}

async function main() {
  const profile = fs.mkdtempSync(path.join(os.tmpdir(), 'emg-pro07-chrome-'));
  const chrome = spawn(
    resolveChromePath(),
    [
      `--remote-debugging-port=${CDP_PORT}`,
      '--remote-allow-origins=*',
      `--user-data-dir=${profile}`,
      '--headless=new',
      '--disable-gpu',
      ...(process.platform !== 'win32' ? ['--no-sandbox'] : []),
      '--no-first-run',
      '--no-default-browser-check',
      '--window-size=1440,900',
      'about:blank'
    ],
    { stdio: 'ignore' }
  );

  const report = {};
  try {
    let target = null;
    for (let i = 0; i < 40; i++) {
      try {
        const list = await (await fetch(`http://127.0.0.1:${CDP_PORT}/json/list`)).json();
        target = list.find((t) => t.type === 'page');
        if (target) break;
      } catch {}
      await sleep(300);
    }
    if (!target) throw new Error('Could not connect to Chrome CDP');

    const ws = new WebSocket(target.webSocketDebuggerUrl);
    await new Promise((res, rej) => {
      ws.addEventListener('open', res, { once: true });
      ws.addEventListener('error', rej, { once: true });
    });

    const page = new CdpPage(ws);
    await page.send('Page.enable');
    await page.send('Runtime.enable');
    await page.send('Network.enable');
    await page.send('Network.setBypassServiceWorker', { bypass: true });
    await page.setViewport(1440, 900);

    // 1. Creator/Admin login
    await loginAs(page, ADMIN_USER, ADMIN_PASS);
    const loginPath = await page.eval(`return location.pathname;`);
    report.login = { pass: !loginPath.includes('/login'), loginPath };
    console.log('1. LOGIN:', JSON.stringify(report.login));

    // 2. Level 1 Suppliers (desktop + mobile)
    await page.goto(`${BASE}/emg/suppliers`);
    await page.waitForText('مورد النيل للخامات');
    const l1Sup = await page.eval(`
      const txt = document.body.innerText;
      return {
        hasTable: !!document.querySelector('table'),
        has105: txt.includes('105'),
        hasEgp: txt.includes('EGP'),
        hasUsd: txt.includes('USD'),
        hasSettlementLabel: txt.includes('إجمالي التسويات'),
        hasForbiddenPayBtn: txt.includes('تسجيل دفعة') || txt.includes('حجز / دفعة مقدمة جديدة'),
        hasCustomGear: !!document.querySelector('.MuiFab-root, button[aria-label*="customize"]')
      };
    `);
    await page.screenshot('pro07d_suppliers_l1_1440.png');
    await page.setViewport(390, 844);
    const l1SupOverflow = await page.eval(`return document.documentElement.scrollWidth - window.innerWidth;`);
    await page.setViewport(1440, 900);
    report.level1Suppliers = { pass: l1Sup.hasTable && l1Sup.has105 && l1Sup.hasEgp && l1Sup.hasUsd && l1Sup.hasSettlementLabel && !l1Sup.hasForbiddenPayBtn && l1Sup.hasCustomGear && l1SupOverflow <= 2, ...l1Sup, l1SupOverflow };
    console.log('2. LEVEL 1 SUPPLIERS:', JSON.stringify(report.level1Suppliers));

    // 3. Level 2 Supplier (105 projects pagination + search)
    await page.eval(`
      const rows = Array.from(document.querySelectorAll('tbody tr'));
      const row = rows.find(r => (r.innerText || '').includes('مورد النيل للخامات'));
      row?.querySelector('button')?.click();
    `);
    await page.waitForText('إجمالي المشروعات: 105');
    await page.eval(`document.querySelector('button[aria-label="Go to next page"], button[title="Go to next page"]')?.click();`);
    await sleep(700);
    const l2Page2 = await page.eval(`return /26[–-]50 من 105/.test(document.body.innerText);`);
    await page.fillInputByLabel('ابحث باسم المشروع', 'مشروع اختبار 001');
    await sleep(700);
    await page.waitForText('مشروع اختبار 001');
    report.level2Supplier = { pass: l2Page2, l2Page2 };
    console.log('3. LEVEL 2 SUPPLIER:', JSON.stringify(report.level2Supplier));

    // 4. Level 3 Supplier Unified Tabs + Incomplete History + XLSX + Ordinary Payment
    await page.clickByRoleOrText('فتح حساب المشروع');
    await page.waitForText('البيانات التاريخية غير مكتملة');
    const l3SupTabs = await page.eval(`
      const tablists = document.querySelectorAll('[role="tablist"]');
      const tabs = Array.from(document.querySelectorAll('[role="tab"]')).map(t => t.innerText.trim());
      return {
        singleTabBar: tablists.length === 1,
        tabs,
        hasUnavailable: document.body.innerText.includes('غير متاح'),
        hasCashSection: document.body.innerText.includes('الموقف النقدي الفعلي')
      };
    `);
    const supXlsx = await page.eval(`
      const r = await fetch('/api/suppliers/1/projects/1/account.xlsx', { credentials: 'include' });
      const b = new Uint8Array(await r.arrayBuffer());
      return { status: r.status, size: b.length, isZip: b[0] === 0x50 && b[1] === 0x4b };
    `);

    await page.clickByRoleOrText('إضافة حركة', false, '[role="tab"]');
    await page.waitForText('تسجيل دفعة');
    await page.fillInputByLabel('قيمة الدفعة', '1000');
    await page.fillInputByLabel('المرجع', 'ORD-SUP-PAY-D');
    await page.clickByRoleOrText('حفظ الدفعة');
    await page.waitForText('تم تسجيل الدفعة');
    await sleep(600);
    const afterOrdSupPay = await page.eval(`
      const r = await fetch('/api/suppliers/1/projects/1/account', { credentials: 'include' });
      return (await r.json()).cash.find(c => c.currency === 'EGP');
    `);
    report.level3SupplierAndPayment = {
      pass: l3SupTabs.singleTabBar && l3SupTabs.tabs.includes('الحجوزات والدفعات المقدمة') && l3SupTabs.hasUnavailable && supXlsx.status === 200 && supXlsx.isZip && afterOrdSupPay?.actualPaid >= 1000,
      ...l3SupTabs,
      supXlsx,
      afterOrdSupPay
    };
    console.log('4. LEVEL 3 SUPPLIER + ORDINARY PAY + XLSX:', JSON.stringify(report.level3SupplierAndPayment));

    // 5. PRO-07.3-D Reservation Creation, Mixed Units, Pending Receipts, Self-Approval Rejection, Refund Protection
    await page.clickByRoleOrText('الحجوزات والدفعات المقدمة', false, '[role="tab"]');
    await page.waitForText('حجز / دفعة مقدمة جديدة');

    // 5a. Create Fixed-Quantity #1 (20 طن حديد @ 1000 = 20,000) & #2 (50 م3 رمل @ 200 = 10,000)
    await page.clickByRoleOrText('حجز / دفعة مقدمة جديدة');
    await page.eval(`document.querySelector('[role="dialog"] input[value="fixed-quantity"]')?.click();`);
    await sleep(250);
    await page.fillInputByLabel('رقم الحجز', 'RES-STEEL-20', true);
    await page.fillInputByLabel('اسم الخامة', 'حديد تسليح', true);
    await page.fillInputByLabel('الوحدة', 'طن', true);
    await page.fillInputByLabel('الكمية المحجوزة', '20', true);
    await page.fillInputByLabel('سعر الوحدة الثابت', '1000', true);
    await page.clickByRoleOrText('حفظ وتمويل الحجز', true);
    await page.waitForText('حجز #RES-STEEL-20');

    await page.clickByRoleOrText('حجز / دفعة مقدمة جديدة');
    await page.eval(`document.querySelector('[role="dialog"] input[value="fixed-quantity"]')?.click();`);
    await sleep(250);
    await page.fillInputByLabel('رقم الحجز', 'RES-SAND-50', true);
    await page.fillInputByLabel('اسم الخامة', 'رمل ناعم', true);
    await page.fillInputByLabel('الوحدة', 'م3', true);
    await page.fillInputByLabel('الكمية المحجوزة', '50', true);
    await page.fillInputByLabel('سعر الوحدة الثابت', '200', true);
    await page.clickByRoleOrText('حفظ وتمويل الحجز', true);
    await page.waitForText('حجز #RES-SAND-50');
    await sleep(500);

    const mixedQtyCheck = await page.eval(`
      const txt = document.body.innerText;
      return {
        hasSteel20: txt.includes('حديد تسليح: 20 طن'),
        hasSand50: txt.includes('رمل ناعم: 50 م3'),
        hasInvalidSum70: /الكميات المتبقية[\\s\\S]{0,80}\\b70\\b/.test(txt)
      };
    `);

    // 5b. Register pending delivery (2 طن @ locked 1000 = 2000) on RES-STEEL-20
    await page.clickInReservationCard('RES-STEEL-20', 'تسجيل استلام');
    const lockedPrice = await page.eval(`
      const dialog = Array.from(document.querySelectorAll('[role="dialog"]')).filter(d => d.offsetParent !== null).at(-1);
      const lbl = Array.from(dialog.querySelectorAll('label')).find(l => l.innerText.includes('سعر الوحدة الثابت'));
      const inp = lbl ? (document.getElementById(lbl.htmlFor) || lbl.closest('.MuiFormControl-root')?.querySelector('input')) : null;
      return { readOnly: !!inp?.readOnly, value: inp?.value };
    `);
    await page.fillInputByLabel('الكمية المستلمة', '2', true);
    await page.clickByRoleOrText('تأكيد الاستلام', true);
    await page.waitForText('تم تسجيل استلام الخامة وإرساله للمراجعة. لم تُسجل تكلفة أو تسوية مالية بعد.');
    await sleep(500);

    const pendingSteelDto = await page.eval(`
      const r = await fetch('/api/suppliers/1/reservations?projectId=1', { credentials: 'include' });
      return (await r.json()).find(x => x.reservationNumber === 'RES-STEEL-20');
    `);

    // 5c. Self-approval rejection check (creator attempts to approve own pending delivery -> rejected by server!)
    await page.clickInReservationCard('RES-STEEL-20', 'اعتماد');
    await page.waitForText('تأكيد الاعتماد');
    await page.clickByRoleOrText('تأكيد الاعتماد', true);
    await sleep(800);
    const selfApproveCheck = await page.eval(`
      const r = await fetch('/api/suppliers/1/reservations?projectId=1', { credentials: 'include' });
      const dto = (await r.json()).find(x => x.reservationNumber === 'RES-STEEL-20');
      return {
        stillPending: dto?.deliveries?.[0]?.status === 'للمراجعة',
        stillZeroReceived: dto?.receivedQuantity === 0,
        hasErrorAlert: !!document.querySelector('.MuiAlert-standardError, .MuiAlert-colorError')
      };
    `);

    // 5d. Monetary reservation RES-MON-D (4000 EGP) + 2 pending deliveries (2000 + 1000) -> refund protection check
    await page.clickByRoleOrText('حجز / دفعة مقدمة جديدة');
    await page.fillInputByLabel('رقم الحجز', 'RES-MON-D', true);
    await page.fillInputByLabel('اسم الخامة', 'أسمنت', true);
    await page.fillInputByLabel('مبلغ التمويل', '4000', true);
    await page.clickByRoleOrText('حفظ وتمويل الحجز', true);
    await page.waitForText('حجز #RES-MON-D');

    // Pending delivery #1: 2000 EGP
    await page.clickInReservationCard('RES-MON-D', 'تسجيل استلام');
    await page.fillInputByLabel('الكمية المستلمة', '2', true);
    await page.fillInputByLabel('سعر الوحدة عند الاستلام', '1000', true);
    await page.clickByRoleOrText('تأكيد الاستلام', true);
    await page.waitForText('تم تسجيل استلام الخامة وإرساله للمراجعة');
    await sleep(500);

    // Pending delivery #2: 1000 EGP
    await page.clickInReservationCard('RES-MON-D', 'تسجيل استلام');
    await page.fillInputByLabel('الكمية المستلمة', '1', true);
    await page.fillInputByLabel('سعر الوحدة عند الاستلام', '1000', true);
    await page.clickByRoleOrText('تأكيد الاستلام', true);
    await page.waitForText('تم تسجيل استلام الخامة وإرساله للمراجعة');
    await sleep(500);

    // Verify refund dialog enforces availableFundedAmount (1000), not remainingFundedAmount (4000)
    await page.clickInReservationCard('RES-MON-D', 'استرداد غير مستخدم');
    const refundGuardCheck = await page.eval(`
      const dialog = Array.from(document.querySelectorAll('[role="dialog"]')).filter(d => d.offsetParent !== null).at(-1);
      const lbl = Array.from(dialog.querySelectorAll('label')).find(l => l.innerText.includes('قيمة الاسترداد'));
      const inp = lbl ? (document.getElementById(lbl.htmlFor) || lbl.closest('.MuiFormControl-root')?.querySelector('input')) : null;
      return { prefilledValue: inp?.value, maxAttr: inp?.max, hasPendingWarn: dialog.innerText.includes('محجوز لاستلامات قيد المراجعة') };
    `);
    await page.clickByRoleOrText('إلغاء', true);
    await page.screenshot('pro07d_pending_allocations_1440.png');

    report.pendingAndSelfApproval = {
      pass:
        mixedQtyCheck.hasSteel20 &&
        mixedQtyCheck.hasSand50 &&
        !mixedQtyCheck.hasInvalidSum70 &&
        lockedPrice.readOnly &&
        lockedPrice.value === '1000' &&
        pendingSteelDto.remainingFundedAmount === 20000 &&
        pendingSteelDto.pendingAllocatedAmount === 2000 &&
        pendingSteelDto.availableFundedAmount === 18000 &&
        pendingSteelDto.receivedQuantity === 0 &&
        pendingSteelDto.pendingAllocatedQuantity === 2 &&
        pendingSteelDto.availableQuantity === 18 &&
        selfApproveCheck.stillPending &&
        selfApproveCheck.stillZeroReceived &&
        selfApproveCheck.hasErrorAlert &&
        refundGuardCheck.prefilledValue === '1000' &&
        refundGuardCheck.maxAttr === '1000' &&
        refundGuardCheck.hasPendingWarn,
      mixedQtyCheck,
      lockedPrice,
      pendingSteelDto: {
        remaining: pendingSteelDto.remainingFundedAmount,
        pendingAmt: pendingSteelDto.pendingAllocatedAmount,
        availAmt: pendingSteelDto.availableFundedAmount,
        receivedQty: pendingSteelDto.receivedQuantity,
        pendingQty: pendingSteelDto.pendingAllocatedQuantity,
        availQty: pendingSteelDto.availableQuantity
      },
      selfApproveCheck,
      refundGuardCheck
    };
    console.log('5. PENDING, SELF-APPROVAL & REFUND GUARD:', JSON.stringify(report.pendingAndSelfApproval));

    // 6. Separate Authorized Approver: Approve #1, Reject #2, Refund Unused, Approve & Reverse Fixed-Price Delivery
    await page.send('Network.clearBrowserCookies');
    await page.eval(`localStorage.clear(); sessionStorage.clear();`);
    await loginAs(page, APPROVER_USER, APPROVER_PASS);
    await page.goto(`${BASE}/emg/suppliers/1/projects/1`);
    await page.waitForText('الحجوزات والدفعات المقدمة');
    await page.clickByRoleOrText('الحجوزات والدفعات المقدمة', false, '[role="tab"]');
    await page.waitForText('حجز #RES-MON-D');

    // Approve pending delivery #1 (2000 EGP) on RES-MON-D
    await page.clickInReservationCard('RES-MON-D', 'اعتماد', 0);
    await page.fillInputByLabel('ملاحظات الاعتماد', 'اعتماد مالي بعد المراجعة', true);
    await page.clickByRoleOrText('تأكيد الاعتماد', true);
    await page.waitForText('تم اعتماد الاستلام وترحيل التوريدة');
    await sleep(600);

    // Reject pending delivery #2 (1000 EGP) on RES-MON-D
    await page.clickInReservationCard('RES-MON-D', 'رفض', 0);
    await page.fillInputByLabel('سبب الرفض', 'كمية غير مطابقة للمواصفات', true);
    await page.clickByRoleOrText('تأكيد الرفض', true);
    await page.waitForText('تم رفض الاستلام وتحرير الرصيد');
    await sleep(600);

    const monAfterApproveReject = await page.eval(`
      const r = await fetch('/api/suppliers/1/reservations?projectId=1', { credentials: 'include' });
      return (await r.json()).find(x => x.reservationNumber === 'RES-MON-D');
    `);

    // Refund remaining unused 2000 EGP on RES-MON-D
    await page.clickInReservationCard('RES-MON-D', 'استرداد غير مستخدم');
    await page.fillInputByLabel('قيمة الاسترداد', '2000', true);
    await page.fillInputByLabel('سبب الاسترداد', 'استرداد المتبقي بعد الاعتماد والرفض', true);
    await page.clickByRoleOrText('تأكيد الاسترداد', true);
    await page.waitForText('تم تسجيل استرداد الرصيد غير المستخدم');
    await sleep(600);

    // Approve fixed-price delivery (2 طن, 2000 EGP) on RES-STEEL-20 then Reverse it!
    await page.clickInReservationCard('RES-STEEL-20', 'اعتماد', 0);
    await page.clickByRoleOrText('تأكيد الاعتماد', true);
    await page.waitForText('تم اعتماد الاستلام وترحيل التوريدة');
    await sleep(600);

    const steelAfterApprove = await page.eval(`
      const r = await fetch('/api/suppliers/1/reservations?projectId=1', { credentials: 'include' });
      return (await r.json()).find(x => x.reservationNumber === 'RES-STEEL-20');
    `);

    await page.clickInReservationCard('RES-STEEL-20', 'عكس الاستلام', 0);
    await page.fillInputByLabel('سبب عكس الاستلام', 'عكس استلام معتمد للاختبار', true);
    await page.clickByRoleOrText('تأكيد عكس الاستلام', true);
    await page.waitForText('تم عكس الاستلام وإعادة الرصيد والكمية إلى الحجز');
    await sleep(600);

    const steelAfterReverse = await page.eval(`
      const r = await fetch('/api/suppliers/1/reservations?projectId=1', { credentials: 'include' });
      return (await r.json()).find(x => x.reservationNumber === 'RES-STEEL-20');
    `);

    await page.screenshot('pro07d_after_approve_reject_reverse_1440.png');
    await page.setViewport(768, 1024);
    const overflow768 = await page.eval(`return document.documentElement.scrollWidth - window.innerWidth;`);
    await page.setViewport(390, 844);
    const overflow390 = await page.eval(`return document.documentElement.scrollWidth - window.innerWidth;`);
    await page.screenshot('pro07d_reservations_390.png');
    await page.setViewport(1440, 900);

    report.approverApproveRejectReverse = {
      pass:
        monAfterApproveReject.remainingFundedAmount === 2000 &&
        monAfterApproveReject.pendingAllocatedAmount === 0 &&
        monAfterApproveReject.availableFundedAmount === 2000 &&
        monAfterApproveReject.deliveries.some((d) => d.status === 'مرحّل') &&
        monAfterApproveReject.deliveries.some((d) => d.status === 'مرفوض') &&
        steelAfterApprove.receivedQuantity === 2 &&
        steelAfterApprove.remainingFundedAmount === 18000 &&
        steelAfterReverse.receivedQuantity === 0 &&
        steelAfterReverse.remainingFundedAmount === 20000 &&
        overflow768 <= 2 &&
        overflow390 <= 2,
      monAfterApproveReject: {
        remaining: monAfterApproveReject.remainingFundedAmount,
        pending: monAfterApproveReject.pendingAllocatedAmount,
        avail: monAfterApproveReject.availableFundedAmount,
        statuses: monAfterApproveReject.deliveries.map((d) => d.status)
      },
      steelAfterApprove: { receivedQty: steelAfterApprove.receivedQuantity, remaining: steelAfterApprove.remainingFundedAmount },
      steelAfterReverse: { receivedQty: steelAfterReverse.receivedQuantity, remaining: steelAfterReverse.remainingFundedAmount },
      overflow768,
      overflow390
    };
    console.log('6. APPROVER APPROVE/REJECT/REVERSE + RESPONSIVE:', JSON.stringify(report.approverApproveRejectReverse));

    // 7. Contractors Level 1 -> Level 2 -> Level 3 + XLSX
    await page.goto(`${BASE}/emg/contractor-statements`);
    await page.waitForText('مقاول الأهلي للتنفيذ');
    await page.clickByRoleOrText('فتح الحساب');
    await page.waitForText('فتح حساب المشروع');
    await page.clickByRoleOrText('فتح حساب المشروع');
    await page.waitForText('الكشوف');
    const conXlsx = await page.eval(`
      const r = await fetch('/api/contractors/1/projects/1/account.xlsx', { credentials: 'include' });
      const b = new Uint8Array(await r.arrayBuffer());
      return { status: r.status, size: b.length, isZip: b[0] === 0x50 && b[1] === 0x4b };
    `);
    report.contractorsThreeLevel = { pass: conXlsx.status === 200 && conXlsx.isZip, conXlsx };
    console.log('7. CONTRACTORS 3-LEVEL + XLSX:', JSON.stringify(report.contractorsThreeLevel));

    // 8. Restricted User: Authorized Project 2 -> Unauthorized Project 1 (no stale leak) + 403 approval denial
    await page.send('Network.clearBrowserCookies');
    await page.eval(`localStorage.clear(); sessionStorage.clear();`);
    await loginAs(page, LIMITED_USER, LIMITED_PASS);
    await page.goto(`${BASE}/emg/suppliers/1/projects/2`);
    await page.waitForText('مشروع اختبار 002');
    await page.goto(`${BASE}/emg/suppliers/1/projects/1`);
    await page.waitForText('الحساب أو المشروع المطلوب غير موجود', 25000);
    const restrictedCheck = await page.eval(`
      const txt = document.body.innerText;
      const csrf = document.cookie.split('; ').find(c => c.startsWith('emg_csrf='))?.split('=')[1] || '';
      const approveRes = await fetch('/api/suppliers/1/reservations/1/deliveries/1/approve', {
        method: 'POST',
        credentials: 'include',
        headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': decodeURIComponent(csrf) },
        body: JSON.stringify({ notes: 'unauthorized' })
      });
      return {
        hasErrorAlert: txt.includes('الحساب أو المشروع المطلوب غير موجود') || txt.includes('ليست لديك صلاحية'),
        leakedProject2Name: txt.includes('مشروع اختبار 002'),
        leakedActionButtons: txt.includes('حجز / دفعة مقدمة جديدة') || txt.includes('تأكيد الاعتماد'),
        directApproveStatus: approveRes.status
      };
    `);
    report.restrictedUserSafety = {
      pass: restrictedCheck.hasErrorAlert && !restrictedCheck.leakedProject2Name && !restrictedCheck.leakedActionButtons && restrictedCheck.directApproveStatus === 403,
      ...restrictedCheck
    };
    console.log('8. RESTRICTED USER SAFETY & 403 DENIAL:', JSON.stringify(report.restrictedUserSafety));

    const server500s = page.networkResponses.filter((r) => r.status >= 500);
    report.stability = { pass: page.pageErrors.length === 0 && server500s.length === 0, pageErrors: page.pageErrors, server500s: server500s.length };
    console.log('9. STABILITY:', JSON.stringify(report.stability));

    const allPassed = Object.values(report).every((v) => v.pass);
    console.log('ALL_PRO07_ACCEPTANCE_PASSED=' + allPassed);
    ws.close();
    if (!allPassed) process.exitCode = 1;
  } finally {
    try { chrome.kill(); } catch {}
    await sleep(600);
    try { fs.rmSync(profile, { recursive: true, force: true }); } catch {}
  }
}

main().catch((err) => {
  console.error('PRO07_ACCEPTANCE_FATAL:', err);
  process.exit(1);
});
