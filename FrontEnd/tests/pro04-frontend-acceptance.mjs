/**
 * Dedicated PRO-04 Frontend Browser Acceptance Test.
 * Verifies simple Arabic financial resolution, supplier payment reallocation (with targetEntityType/targetEntityId),
 * supplier credit creation & consumption, contractor payment resolution, advance details terminology,
 * custody transfer UI, and responsive layouts across 390px, 768px, and 1440px viewports.
 *
 * Usage:
 *   node FrontEnd/tests/pro04-frontend-acceptance.mjs <frontendUrl> <apiUrl> <screenshotsDir>
 */
import { spawn } from 'node:child_process';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';

const BASE = process.argv[2] || 'http://127.0.0.1:3197';
const API = process.argv[3] || 'http://127.0.0.1:5197';
const OUT = process.argv[4] || path.join(os.tmpdir(), 'emg-pro04-screenshots');
const ADMIN_EMAIL = process.env.PRO04_QA_EMAIL || 'pro04.qa@emg.local';
const ADMIN_PASS = process.env.PRO04_QA_PASS || 'Pro04QaStrong#2026!';

fs.mkdirSync(OUT, { recursive: true });
const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
const log = (m) => console.log(`[PRO04-TEST] ${m}`);

function assert(cond, msg) {
  if (!cond) throw new Error(`ASSERTION FAILED: ${msg}`);
}

async function waitForHealth() {
  for (let i = 0; i < 40; i++) {
    try {
      const r = await fetch(`${API}/api/health`);
      if (r.ok) return;
    } catch {}
    await sleep(400);
  }
  throw new Error('QA API did not become healthy');
}

async function seedData() {
  const csrfRes = await fetch(`${API}/api/account/csrf`);
  const setCookies1 = csrfRes.headers.getSetCookie();
  const csrfCookie = setCookies1.find((c) => c.startsWith('emg_csrf='))?.split(';')[0];
  const csrfToken = csrfCookie?.split('=')[1];

  const loginRes = await fetch(`${API}/api/account/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json', Cookie: csrfCookie, 'X-CSRF-TOKEN': csrfToken },
    body: JSON.stringify({ email: ADMIN_EMAIL, password: ADMIN_PASS, rememberMe: true })
  });
  if (!loginRes.ok) throw new Error(`Login failed: ${loginRes.status} ${await loginRes.text()}`);
  const cookies = [...setCookies1, ...loginRes.headers.getSetCookie()].map((c) => c.split(';')[0]).join('; ');

  const post = async (url, body) => {
    const r = await fetch(`${API}${url}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json', Cookie: cookies, 'X-CSRF-TOKEN': csrfToken },
      body: JSON.stringify(body)
    });
    if (!r.ok) throw new Error(`POST ${url} -> ${r.status}: ${await r.text()}`);
    return r.json();
  };

  const project = await post('/api/projects', {
    name: 'مشروع اختبار PRO-04',
    code: null,
    projectType: 'Structural',
    clientName: 'عميل اختبار PRO-04',
    ownerName: 'عميل اختبار PRO-04',
    payerName: 'عميل اختبار PRO-04',
    location: 'القاهرة',
    status: 'نشط',
    officeSharePercentage: 5
  });

  // Owner advance receipt (for office custody + AdvanceDetails verification)
  const advance = await post('/api/advances', {
    projectId: project.id,
    clientName: 'عميل اختبار PRO-04',
    payerName: 'عميل اختبار PRO-04',
    amount: 50000,
    currency: 'EGP',
    paymentDate: '2026-12-01',
    paymentMethod: 'تحويل',
    receivingCustody: 'office',
    reference: 'ADV-PRO04-01',
    notes: 'دفعة اختبار'
  });

  // Supplier + 2 supplies + 1 posted payment on Supply 1
  const supplier = await post('/api/suppliers', {
    name: 'مورد اختبار PRO-04',
    supplierType: 'خامات',
    phone: '01000000044'
  });
  const supply1 = await post(`/api/suppliers/${supplier.id}/supplies`, {
    projectId: project.id,
    supplyType: 'خامات',
    itemName: 'توريدة أسمنت أولى',
    unit: 'طن',
    quantity: 10,
    unitPrice: 1000,
    supplyDate: '2026-12-02',
    invoiceNumber: 'INV-PRO04-1',
    notes: ''
  });
  const supply2 = await post(`/api/suppliers/${supplier.id}/supplies`, {
    projectId: project.id,
    supplyType: 'خامات',
    itemName: 'توريدة رمل ثانية',
    unit: 'م3',
    quantity: 20,
    unitPrice: 400,
    supplyDate: '2026-12-03',
    invoiceNumber: 'INV-PRO04-2',
    notes: ''
  });
  const supplierPayment = await post(`/api/suppliers/${supplier.id}/payments`, {
    projectId: project.id,
    supplyId: supply1.id,
    amount: 6000,
    currency: 'EGP',
    paymentSource: 'مكتب',
    paymentDate: '2026-12-03',
    paymentMethod: 'نقدي',
    reference: 'SPAY-PRO04-1',
    notes: 'دفعة اختبار للمورد'
  });

  // Contractor + contract + item + 2 site movements + 2 statements + 1 posted payment
  const contractor = await post('/api/contractors', { name: 'مقاول اختبار PRO-04', phone: '01100000044' });
  const contract = await post(`/api/contractors/${contractor.id}/contracts`, {
    projectId: project.id,
    contractNumber: 'CNT-PRO04-1',
    currency: 'EGP'
  });
  const item = await post(`/api/contractors/contracts/${contract.id}/items`, {
    description: 'أعمال مصنعيات',
    unit: 'م2',
    approvedQuantity: 100,
    unitRate: 100,
    sourceReference: 'ITEM-1'
  });
  const mv1 = await post('/api/site-movements', {
    projectId: project.id,
    contractorId: contractor.id,
    movementType: 'مصنعيات',
    description: 'بند مقاول أول',
    unit: 'م2',
    quantity: 40,
    unitPrice: 100,
    totalAmount: 4000,
    movementDate: '2026-12-02',
    paymentMethod: 'آجل',
    isPaid: false
  });
  const mv2 = await post('/api/site-movements', {
    projectId: project.id,
    contractorId: contractor.id,
    movementType: 'مصنعيات',
    description: 'بند مقاول ثاني',
    unit: 'م2',
    quantity: 50,
    unitPrice: 100,
    totalAmount: 5000,
    movementDate: '2026-12-03',
    paymentMethod: 'آجل',
    isPaid: false
  });
  const stmt1 = await post('/api/contractors/statements', {
    projectId: project.id,
    contractorId: contractor.id,
    contractId: contract.id,
    periodFrom: '2026-12-01',
    periodTo: '2026-12-02',
    currency: 'EGP',
    sourceReference: 'STMT-1',
    lines: [{ contractItemId: item.id, sourceEntityType: 'site-movement', sourceEntityId: mv1.id, quantity: 40, unitRate: 100, sourceReference: 'S1' }]
  });
  const stmt2 = await post('/api/contractors/statements', {
    projectId: project.id,
    contractorId: contractor.id,
    contractId: contract.id,
    periodFrom: '2026-12-03',
    periodTo: '2026-12-04',
    currency: 'EGP',
    sourceReference: 'STMT-2',
    lines: [{ contractItemId: item.id, sourceEntityType: 'site-movement', sourceEntityId: mv2.id, quantity: 50, unitRate: 100, sourceReference: 'S2' }]
  });
  const contractorPayment = await post(`/api/contractors/${contractor.id}/payments`, {
    projectId: project.id,
    contractorStatementId: stmt1.id,
    amount: 3000,
    currency: 'EGP',
    paymentSource: 'مكتب',
    paymentDate: '2026-12-04',
    paymentMethod: 'نقدي',
    reference: 'CPAY-PRO04-1',
    notes: 'دفعة مقاول'
  });

  log(`Seeded project=${project.id}, supplier=${supplier.id}, supply1=${supply1.id}, supply2=${supply2.id}, spay=${supplierPayment.id}, contractor=${contractor.id}, stmt1=${stmt1.id}, stmt2=${stmt2.id}, cpay=${contractorPayment.id}, advance=${advance.id}`);
  return { project, advance, supplier, supply1, supply2, supplierPayment, contractor, stmt1, stmt2, contractorPayment };
}

class CDP {
  constructor(wsUrl) {
    this.ws = new WebSocket(wsUrl);
    this.id = 0;
    this.pending = new Map();
  }
  async open() {
    await new Promise((res, rej) => {
      const t = setTimeout(() => rej(new Error('CDP open timeout')), 10000);
      this.ws.onopen = () => { clearTimeout(t); res(); };
      this.ws.onerror = (e) => { clearTimeout(t); rej(e); };
    });
    this.ws.onmessage = (ev) => {
      const m = JSON.parse(ev.data);
      if (m.id && this.pending.has(m.id)) {
        const { res, rej, timer } = this.pending.get(m.id);
        clearTimeout(timer);
        this.pending.delete(m.id);
        if (m.error) rej(new Error(m.error.message));
        else res(m.result);
      }
    };
  }
  send(method, params = {}, timeoutMs = 15000) {
    const id = ++this.id;
    return new Promise((res, rej) => {
      const timer = setTimeout(() => { this.pending.delete(id); rej(new Error(`CDP timeout: ${method}`)); }, timeoutMs);
      this.pending.set(id, { res, rej, timer });
      this.ws.send(JSON.stringify({ id, method, params }));
    });
  }
  close() { try { this.ws.close(); } catch {} }
}

async function run() {
  await waitForHealth();
  const data = await seedData();

  const chromePath = fs.existsSync('C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe')
    ? 'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe'
    : 'google-chrome';
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'emg-pro04-chrome-'));
  const chrome = spawn(chromePath, [
    '--headless=new', '--no-first-run', '--no-sandbox', '--disable-gpu', '--disable-dev-shm-usage',
    '--remote-debugging-port=9239', '--remote-allow-origins=*', '--window-size=1440,900',
    `--user-data-dir=${tmpDir}`, 'about:blank'
  ], { stdio: 'ignore' });

  const results = {};
  try {
    let wsUrl = null;
    for (let i = 0; i < 40; i++) {
      try {
        const p = (await (await fetch('http://127.0.0.1:9239/json')).json()).find((x) => x.type === 'page');
        if (p?.webSocketDebuggerUrl) { wsUrl = p.webSocketDebuggerUrl; break; }
      } catch {}
      await sleep(250);
    }
    if (!wsUrl) throw new Error('Chrome CDP unavailable');

    const cdp = new CDP(wsUrl);
    await cdp.open();
    await cdp.send('Page.enable');
    await cdp.send('Runtime.enable');

    const setVp = (w, h, mobile = false) => cdp.send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 1, mobile });
    const nav = async (p, ms = 800) => { await cdp.send('Page.navigate', { url: `${BASE}${p}` }); await sleep(ms); };
    const evalJs = async (expression) => (await cdp.send('Runtime.evaluate', { expression, awaitPromise: true, returnByValue: true })).result?.value;
    const waitFor = async (expr, ms = 15000) => {
      const end = Date.now() + ms;
      while (Date.now() < end) {
        if (await evalJs(`Boolean(${expr})`)) return true;
        await sleep(250);
      }
      throw new Error(`waitFor timeout: ${expr}`);
    };
    const shot = async (name) => {
      const { data: b64 } = await cdp.send('Page.captureScreenshot', { format: 'png' });
      fs.writeFileSync(path.join(OUT, name), Buffer.from(b64, 'base64'));
      log(`SHOT ${name}`);
    };
    const setInput = async (selector, val) => evalJs(`(() => {
      const el = document.querySelector(${JSON.stringify(selector)});
      if (!el) return false;
      const proto = el.tagName === 'TEXTAREA' ? HTMLTextAreaElement.prototype : HTMLInputElement.prototype;
      Object.getOwnPropertyDescriptor(proto, 'value').set.call(el, ${JSON.stringify(String(val))});
      el.dispatchEvent(new Event('input', { bubbles: true }));
      el.dispatchEvent(new Event('change', { bubbles: true }));
      return true;
    })()`);

    // 1. Login
    await setVp(1440, 900, false);
    await nav('/login');
    await waitFor(`document.querySelector('input[type="password"]')`, 45000);
    await evalJs(`(() => {
      const setVal = (el, v) => {
        Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set.call(el, v);
        el.dispatchEvent(new Event('input', { bubbles: true }));
        el.dispatchEvent(new Event('change', { bubbles: true }));
      };
      const pass = document.querySelector('input[type="password"]');
      const email = [...document.querySelectorAll('input')].find(i => i !== pass && i.type !== 'checkbox' && i.type !== 'hidden');
      setVal(email, ${JSON.stringify(ADMIN_EMAIL)});
      setVal(pass, ${JSON.stringify(ADMIN_PASS)});
      document.querySelector('button[type="submit"]').click();
    })()`);
    await waitFor(`window.location.pathname !== '/login'`, 15000);
    log('Logged in successfully');

    // 2. SupplierDetails: Payment resolution (reallocation with targetEntityType + targetEntityId) & credit consumption
    await nav(`/emg/suppliers/${data.supplier.id}`);
    await waitFor(`document.body.innerText.includes('مورد اختبار PRO-04')`, 15000);
    // Switch to Payments tab
    await evalJs(`([...document.querySelectorAll('[role="tab"]')].find(t => t.textContent.includes('المدفوعات')))?.click()`);
    await waitFor(`document.body.innerText.includes('معالجة الدفعة')`, 10000);
    await evalJs(`([...document.querySelectorAll('button')].find(b => b.textContent.includes('معالجة الدفعة')))?.click()`);
    await waitFor(`document.body.innerText.includes('الفلوس اللي اتدفعت حصل فيها إيه؟')`, 8000);
    const hasRefundRecipientQ = await evalJs(`document.body.innerText.includes('مين استلم الفلوس؟')`);
    assert(hasRefundRecipientQ, 'Missing refund recipient question');
    await shot('01-supplier-resolution-refund-1440.png');

    // Select reallocation option
    await evalJs(`document.querySelector('input[type="radio"][value="reallocation"]')?.click()`);
    await waitFor(`document.body.innerText.includes('التوريدة المستهدفة') || document.body.innerText.includes('المستهدف')`, 5000);
    // Open target Select & pick supply2
    await evalJs(`([...document.querySelectorAll('[role="combobox"]')].pop())?.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }))`);
    await waitFor(`document.body.innerText.includes('توريدة رمل ثانية')`, 5000);
    await evalJs(`([...document.querySelectorAll('[role="option"]')].find(o => o.textContent.includes('توريدة رمل ثانية')))?.click()`);
    await sleep(400);
    await setInput('.MuiDialog-root input[type="number"]', '2000');
    await setInput('.MuiDialog-root textarea:not([aria-hidden="true"])', 'تحويل جزء من الدفعة لتوريدة الرمل');
    await shot('02-supplier-reallocation-1440.png');
    await evalJs(`([...document.querySelectorAll('.MuiDialog-root button[type="submit"]')].pop())?.click()`);
    await waitFor(`document.body.innerText.includes('تم إعادة تخصيص المبلغ')`, 12000);
    await waitFor(`!document.querySelector('.MuiDialog-root')`, 8000);
    results.supplierReallocation = 'PASS';
    log('Supplier reallocation PASS');

    // Create supplier credit (1000 EGP) and consume it against supply2
    await sleep(400);
    await evalJs(`([...document.querySelectorAll('button')].find(b => b.textContent.includes('معالجة الدفعة')))?.click()`);
    await waitFor(`document.querySelector('.MuiDialog-root') && document.body.innerText.includes('الفلوس لسه عند الطرف الآخر')`, 8000);
    await evalJs(`document.querySelector('.MuiDialog-root input[type="radio"][value="credit"]')?.click()`);
    await sleep(300);
    await setInput('.MuiDialog-root input[type="number"]', '1000');
    await setInput('.MuiDialog-root textarea:not([aria-hidden="true"])', 'الباقي رصيد متاح لدى المورد');
    await sleep(250);
    await evalJs(`([...document.querySelectorAll('.MuiDialog-root button[type="submit"]')].pop())?.click()`);
    await waitFor(`document.body.innerText.includes('تطبيق الرصيد على توريدة')`, 12000);
    await waitFor(`!document.querySelector('.MuiDialog-root')`, 8000);
    await evalJs(`([...document.querySelectorAll('button')].find(b => b.textContent.includes('تطبيق الرصيد على توريدة')))?.click()`);
    await waitFor(`document.querySelector('.MuiDialog-root') && document.body.innerText.includes('الرصيد المتاح لدى المورد')`, 8000);
    await evalJs(`([...document.querySelectorAll('.MuiDialog-root [role="combobox"]')].pop())?.dispatchEvent(new MouseEvent('mousedown', { bubbles: true }))`);
    await waitFor(`document.body.innerText.includes('توريدة رمل ثانية')`, 5000);
    await evalJs(`([...document.querySelectorAll('[role="option"]')].find(o => o.textContent.includes('توريدة رمل ثانية')))?.click()`);
    await sleep(300);
    await setInput('.MuiDialog-root textarea:not([aria-hidden="true"])', 'استخدام الرصيد في سداد توريدة الرمل');
    await sleep(250);
    await shot('03-supplier-credit-consume-1440.png');
    await evalJs(`([...document.querySelectorAll('.MuiDialog-root button[type="submit"]')].pop())?.click()`);
    await waitFor(`document.body.innerText.includes('تم تطبيق الرصيد المتاح لدى المورد')`, 12000);
    results.supplierCreditConsume = 'PASS';
    log('Supplier credit consumption PASS');

    // 3. ContractorStatements: verify shared FinancialResolutionDialog on posted contractor payment (no technical terms)
    await nav('/emg/contractor-statements');
    await waitFor(`document.body.innerText.includes('مقاول اختبار PRO-04')`, 15000);
    await evalJs(`([...document.querySelectorAll('button,div,td,h4,h5,h6,p,span')].find(el => el.textContent?.trim() === 'مقاول اختبار PRO-04'))?.click()`);
    await waitFor(`document.body.innerText.includes('المدفوعات') || document.body.innerText.includes('السداد')`, 10000);
    await evalJs(`([...document.querySelectorAll('[role="tab"]')].find(t => t.textContent.includes('المدفوعات') || t.textContent.includes('السداد')))?.click()`);
    await waitFor(`document.body.innerText.includes('معالجة الدفعة')`, 10000);
    await evalJs(`([...document.querySelectorAll('button')].find(b => b.textContent.includes('معالجة الدفعة')))?.click()`);
    await waitFor(`document.querySelector('.MuiDialog-root') && document.body.innerText.includes('الفلوس اللي اتدفعت حصل فيها إيه؟')`, 8000);
    const dialogText = await evalJs(`document.querySelector('.MuiDialog-root')?.innerText || ''`);
    assert(!/\b(refund|StateVersion|FinancialResolution)\b/i.test(dialogText), `Technical term leaked in contractor dialog: ${dialogText}`);
    await evalJs(`document.querySelector('.MuiDialog-root input[type="radio"][value="reallocation"]')?.click()`);
    await sleep(400);
    await shot('04-contractor-payment-resolution-1440.png');
    results.contractorPaymentResolution = 'PASS';
    log('Contractor payment resolution PASS');

    // 4. AdvanceDetails: verify simplified terminology
    await nav(`/emg/advances/${data.advance.id}`);
    await waitFor(`document.body.innerText.includes('قيمة الدفعة')`, 15000);
    const advText = await evalJs(`document.body.innerText`);
    assert(advText.includes('المبلغ المخصص') && advText.includes('المتاح للتخصيص'), 'Missing simplified advance terminology');
    await shot('05-advance-details-1440.png');
    results.advanceTerminology = 'PASS';

    // 5. ProjectDetails -> CustodyTransfers
    await nav(`/emg/projects/${data.project.id}`);
    await waitFor(`document.body.innerText.includes('تحويلات العهدة')`, 15000);
    await evalJs(`([...document.querySelectorAll('button')].find(b => b.textContent.includes('تحويلات العهدة')))?.click()`);
    await sleep(800);
    await shot('06-custody-transfers-1440.png');
    results.custodyTransfers = 'PASS';

    // 6. Responsive checks: 768px tablet & 390px mobile
    await setVp(768, 1024, true);
    await nav(`/emg/suppliers/${data.supplier.id}`, 1500);
    const tabletOverflow = await evalJs(`document.documentElement.scrollWidth - window.innerWidth`);
    await shot('07-supplier-tablet-768.png');

    await setVp(390, 844, true);
    await nav(`/emg/suppliers/${data.supplier.id}`, 1500);
    await evalJs(`([...document.querySelectorAll('[role="tab"]')].find(t => t.textContent.includes('المدفوعات')))?.click()`);
    await sleep(600);
    await evalJs(`([...document.querySelectorAll('button')].find(b => b.textContent.includes('معالجة الدفعة')))?.click()`);
    await waitFor(`document.body.innerText.includes('الفلوس اللي اتدفعت حصل فيها إيه؟')`, 8000);
    const mobileOverflow = await evalJs(`document.documentElement.scrollWidth - window.innerWidth`);
    await shot('08-resolution-dialog-mobile-390.png');

    assert(tabletOverflow <= 2, `Tablet 768px horizontal overflow: ${tabletOverflow}px`);
    assert(mobileOverflow <= 2, `Mobile 390px horizontal overflow: ${mobileOverflow}px`);

    cdp.close();
    console.log(JSON.stringify({ ok: true, results, tabletOverflow, mobileOverflow, screenshots: fs.readdirSync(OUT).sort() }, null, 2));
  } finally {
    chrome.kill('SIGTERM');
    try { fs.rmSync(tmpDir, { recursive: true, force: true }); } catch {}
  }
}

run().catch((err) => {
  console.error('PRO04_TEST_FAILED:', err);
  process.exit(1);
});
