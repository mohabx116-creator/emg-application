// Run after the production build, with Playwright available to Node.
const assert = require('node:assert/strict');
const { chromium } = require('playwright');
const path = require('node:path');
const dist = path.resolve(__dirname, '../dist');
const origin = 'http://emg-fixture.invalid';

async function run() {
  const browser = await chromium.launch();
  try {
    const page = await browser.newPage({ serviceWorkers: 'block', viewport: { width: 1440, height: 900 } });
    const payments = [];
    const requests = [];
    const project = { id: 3, name: 'Fixture project', code: 'P3', clientName: 'Test client', status: 'Active' };
    const movement = { id: 8, projectId: 3, movementDate: '2026-01-01', totalAmount: 12, description: 'Synthetic movement', status: 'active', currency: 'EGP' };
    const attendance = { id: 9, userName: 'Fixture', checkInAtUtc: '2026-01-01T09:00:00Z', checkOutAtUtc: null };
    let posted = 0;
    let uploadFailures = 0;
    const permissions = ['suppliers.view', 'reports.view', 'suppliers.payments-create'];
    const account = { id: 'fixture', displayName: 'Fixture', role: 'user', mustChangePassword: false, permissions };
    const contractor = { id: 5, name: 'Fixture contractor', historicalBalances: [], isActive: true };
    const contract = { id: 6, projectId: 3, projectName: 'Fixture site', contractorId: 5, currency: 'EGP', contractNumber: 'C-6' };
    const statement = { ...contract, id: 7, contractId: 6, netAmount: 100, grossAmount: 100, lines: [] };
    await page.route('**/*', async route => {
      const url = new URL(route.request().url());
      if (url.origin !== origin) return route.abort();
      if (!url.pathname.startsWith('/api/')) {
        const file = path.resolve(dist, '.' + (path.extname(url.pathname) ? url.pathname : '/index.html'));
        if (!file.startsWith(dist + path.sep)) return route.abort();
        return route.fulfill({ path: file });
      }
      requests.push(url.pathname);
      const responses = {
        '/api/account/csrf': { csrf: true }, '/api/account/me': { user: account },
        '/api/contractors': [contractor], '/api/contractors/contracts': [contract],
        '/api/contractors/statements': [statement],
        '/api/contractors/5/historical-account': { works: [], settlements: [] }
      };
      Object.assign(responses, {
        '/api/projects': [project], '/api/projects/3': project, '/api/site-movements/8': movement,
        '/api/workflow/site-movement/8/audit': { blockingChecks: [], warnings: [] },
        '/api/attendance': [attendance], '/api/attendance/today': attendance,
        '/api/advances/ledger': { fundingEntries: [], allocationEntries: [], historical: [], totals: [], warnings: [] }
      });
      if (url.pathname === '/api/contractors/5/payments') {
        payments.push(route.request().postDataJSON());
        return route.fulfill({ status: 400, json: { message: 'Fixture rejection' } });
      }
      if (route.request().method() !== 'GET') {
        if (url.pathname === '/api/attachments/concrete/123') uploadFailures++;
        if (url.pathname === '/api/concrete' && posted) {
          posted++;
          return route.fulfill({ json: { id: 123 } });
        }
        return route.fulfill({ status: 400, json: { message: 'Fixture rejection' } });
      }
      return route.fulfill({ json: responses[url.pathname] ?? [] });
    });
    page.setDefaultTimeout(10000);
    page.on('pageerror', error => console.error(error.message));
    await page.goto(origin + '/emg/contractor-statements');
    await page.getByText(contractor.name, { exact: true }).first().click();
    const open = page.getByRole('button', { name: /دفع مباشر من المالك/ });
    await open.click();
    const dialog = page.getByRole('dialog');
    await dialog.getByText('إلغاء').click();
    await open.click();
    const amount = dialog.getByRole('spinbutton');
    await amount.fill('-1');
    const save = dialog.getByRole('button', { name: 'حفظ الدفع' });
    await save.click();
    await dialog.getByRole('alert').filter({ hasText: 'موجب' }).waitFor();
    assert.equal(payments.length, 0);
    await amount.fill('12.50');
    await save.evaluate(button => { button.click(); button.click(); });
    await dialog.getByRole('alert').filter({ hasText: 'تعذر' }).waitFor();
    assert.equal(await amount.inputValue(), '12.50');
    assert.deepEqual(payments, [{ projectId: 3, contractorStatementId: 7, amount: 12.5, currency: 'EGP', paymentSource: 'مالك مباشر', notes: 'تخليص حساب' }]);
    permissions.splice(1);
    requests.length = 0;
    await page.reload();
    await page.getByText(contractor.name, { exact: true }).first().click();
    assert(await open.isDisabled());
    assert(!requests.includes('/api/contractors/statements'));
    assert(!requests.includes('/api/projects'));
    console.log('PASS contractor detail open, close, validation, retained amount, payload, duplicate click and restricted account');
    permissions.push('projects.view', 'users.view', 'users.manage', 'suppliers.create', 'advances.view', 'advances.create',
      'attendance.view', 'transactions.correct', 'site-movements.create', 'site-movements.view', 'site-movements.edit',
      'concrete.create', 'excavation.create', 'steel.create', 'finishing.create');
    const forms = [
      ['projects/3/concrete', 'تسجيل صب خرسانة جديد'], ['projects/3/excavation', 'تسجيل عمل حفر جديد'],
      ['projects/3/steel', 'تسجيل توريد حديد جديد'], ['projects/3/finishing', 'تسجيل عمل تشطيبات جديد'],
      ['projects/3/movements', 'تسجيل حركة جديدة'], ['projects/3/advances', 'تسجيل دفعة'],
      ['users', 'إضافة مستخدم'], ['suppliers', /إضافة مورد/], ['site-movements/8', 'تصحيح'], ['attendance', 'تعديل']
    ];
    for (const [path, name] of forms) {
      await page.goto(origin + '/emg/' + path);
      await page.getByRole('button', { name, exact: true }).first().click();
      const form = dialog.locator('form');
      if (await form.count()) await form.first().dispatchEvent('submit');
      else await dialog.getByRole('button', { name: /حفظ/ }).last().click();
      await dialog.locator('.MuiAlert-standardError,.MuiAlert-colorError').first().waitFor();
      console.log('PASS visible modal failure', path);
      if (path.endsWith('/concrete')) {
        posted = 1;
        await dialog.locator('input[type=file]').last().setInputFiles({ name: 'proof.docx', mimeType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document', buffer: Buffer.from('synthetic') });
        await dialog.getByText(/proof.docx/).waitFor();
        const reads = requests.filter(url => url === '/api/projects').length;
        await form.evaluate(el => { el.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true })); el.dispatchEvent(new Event('submit', { bubbles: true, cancelable: true })); });
        await dialog.waitFor({ state: 'hidden' });
        assert.equal(posted, 2);
        assert.equal(uploadFailures, 1);
        assert(requests.filter(url => url === '/api/projects').length > reads);
        console.log('PASS single financial post, failed attachment, cache refresh and closed form');
      }
    }
  } finally {
    await browser.close();
  }
}
run().catch(error => { console.error(error); process.exitCode = 1; });
