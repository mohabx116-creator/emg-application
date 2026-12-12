const { chromium } = require('playwright');
const { readFileSync, mkdirSync, writeFileSync } = require('node:fs');
const { join } = require('node:path');
const { execFileSync } = require('node:child_process');
const assert = require('node:assert/strict');

const { target, project, cookies, expected } = JSON.parse(readFileSync(0, 'utf8'));
const output = process.env.EMG_QA_ARTIFACTS || join(process.cwd(), 'qa-artifacts');
mkdirSync(output, { recursive: true });

function numericValues(workbook) {
  const xml = execFileSync('unzip', ['-p', workbook, 'xl/worksheets/sheet1.xml'], { encoding: 'utf8' });
  return [...xml.matchAll(/<c[^>]*r="([A-Z]+\d+)"[^>]*>(?:<f[^>]*>.*?<\/f>)?<v>(-?\d+(?:\.\d+)?)<\/v>/g)]
    .map((match) => [match[1], Number(match[2])]);
}

async function main() {
  const { preview, port } = await import('vite').then(async ({ preview }) => {
    const server = await preview({ preview: { host: '127.0.0.1', port: 0, open: false, proxy: { '/api': target } } });
    return { preview: server, port: server.httpServer.address().port };
  });
  const origin = `http://127.0.0.1:${port}`;
  const browser = await chromium.launch({ channel: process.env.EMG_BROWSER_CHANNEL || undefined });
  try {
    async function dashboard(base, label) {
      const context = await browser.newContext({ serviceWorkers: 'block' });
      try {
        await context.addCookies(cookies.map(cookie => ({ ...cookie, url: base })));
        const page = await context.newPage();
        // Isolate the two display magnitudes from the authenticated QA ledger.
        for (const resource of ['projects', 'suppliers']) {
          await page.route('**/api/' + resource, async route => {
            const res = await route.fetch();
            assert.equal(res.status(), 200);
            const [row] = await res.json();
            assert.ok(row);
            const json = resource === 'suppliers' ? [{ ...row, remaining: 67250637.45 }] :
              [{ ...row, cashBalance: -37192353.95, historicalFundingUnknown: true, historicalFundingBasis: 'conflicting_ownership' }];
            await route.fulfill({ response: res, json });
          });
        }
        for (const width of label === 'before' ? [400] : [320, 390, 400, 768, 1440]) {
          await page.setViewportSize({ width, height: 900 });
          await page.goto(base + '/emg');
          for (const value of ['67,250,637.45 ج.م', '37,192,353.95 ج.م']) {
            const amount = page.getByText(value, { exact: true }).first();
            await amount.waitFor();
            await page.evaluate(() => document.fonts.ready);
            if (label === 'after') assert.ok(await amount.evaluate(el => {
              const card = el.closest('.MuiCard-root').getBoundingClientRect();
              const range = document.createRange();
              range.selectNodeContents(el);
              return Array.from(range.getClientRects()).every(r => r.left >= card.left - 1 && r.right <= card.right + 1);
            }), width + 'px clipped ' + value);
          }
          if (label === 'after') await page.getByText(/تعارض فعلي في إسناد التمويل التاريخي/).first().waitFor();
          await page.screenshot({ path: join(output, 'dashboard-' + label + '-' + width + '.png'), fullPage: true });
        }
      } finally { await context.close(); }
    }
    if (process.env.EMG_QA_PRIOR_DIST) {
      const { preview: serve } = await import('vite');
      const prior = await serve({ build: { outDir: process.env.EMG_QA_PRIOR_DIST },
        preview: { host: '127.0.0.1', port: 0, open: false, proxy: { '/api': target } } });
      try { await dashboard('http://127.0.0.1:' + prior.httpServer.address().port, 'before'); }
      finally { await prior.close(); }
    }
    await dashboard(origin, 'after');
    for (const width of [1440, 390]) {
      const context = await browser.newContext({ viewport: { width, height: 900 }, serviceWorkers: 'block' });
      await context.addCookies(cookies.map((cookie) => ({ ...cookie, url: origin })));
      const page = await context.newPage();
      await page.goto(`${origin}/emg/reports/builder`);
      await page.getByText('مركز التقارير المالي', { exact: true }).waitFor({ timeout: 30000 });
      await page.screenshot({ path: join(output, `report-builder-${width}.png`), fullPage: true });

      const selectCurrency = async (currency) => {
        // The report builder's MUI selects expose a generated accessible label;
        // currency is the third select after preset and scope.
        const select = page.getByRole('combobox').nth(2);
        await select.click();
        await page.getByRole('option', { name: new RegExp(currency) }).click();
      };
      const runFromUi = async (currency) => {
        await selectCurrency(currency);
        const [response] = await Promise.all([
          page.waitForResponse((item) => item.request().method() === 'POST' && new URL(item.url()).pathname === '/api/reports/builder/preview'),
          page.getByRole('button', { name: 'تشغيل المعاينة' }).click()
        ]);
        assert.equal(response.status(), 200, `${currency} UI preview returned ${response.status()}`);
        const body = await response.json();
        assert.equal(body.query.currency, currency);
        await page.getByText(/المعاينة مكتملة|المعاينة تحتوي/).waitFor({ timeout: 30000 });
        return body;
      };

      const request = async (currency, body = {}) => page.evaluate(async ({ currency, body }) => {
        await fetch('/api/account/csrf');
        const csrf = decodeURIComponent(document.cookie.split('; ').find((item) => item.startsWith('emg_csrf='))?.split('=')[1] || '');
        const response = await fetch('/api/reports/builder/preview', {
          method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
          body: JSON.stringify({ projectIds: [body.project], detailLevel: 'both', snapshot: 'current',
            groupBy: ['currency'], columns: ['project', 'currency', 'currentAmount'], includeUnresolved: true,
            ...(currency === undefined ? {} : { currency }) })
        });
        return { status: response.status, body: await response.json() };
      }, { currency, body });

      const defaultResult = await request(undefined, { project });
      assert.equal(defaultResult.status, 200, JSON.stringify(defaultResult.body));
      assert.equal(defaultResult.body.query.currency, 'EGP');
      assert.ok(defaultResult.body.transactions.every((row) => row.currency === 'EGP'));
      await runFromUi('EGP');

      for (const currency of ['USD', 'EUR']) {
        const uiResult = await runFromUi(currency);
        assert.ok(uiResult.transactions.length > 0, `${currency} UI report should contain the synthetic receipt`);
        const uiTotal = uiResult.transactions.reduce((sum, row) => sum + Number(row.currentAmount || 0), 0);
        assert.equal(uiTotal, expected[currency]);
        const result = await request(currency, { project });
        assert.equal(result.status, 200, JSON.stringify(result.body));
        assert.equal(result.body.query.currency, currency);
        assert.ok(result.body.transactions.length > 0, `${currency} report should contain the synthetic receipt`);
        assert.ok(result.body.transactions.every((row) => row.currency === currency));
        const total = result.body.transactions.reduce((sum, row) => sum + Number(row.currentAmount || 0), 0);
        assert.equal(total, expected[currency]);

         const workbook = await page.evaluate(async ({ currency, project }) => {
           await fetch('/api/account/csrf');
           const csrf = decodeURIComponent(document.cookie.split('; ').find((item) => item.startsWith('emg_csrf='))?.split('=')[1] || '');
          const response = await fetch('/api/reports/builder/export.xlsx', {
            method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
            body: JSON.stringify({ presentation: 'custom', query: { projectIds: [project], currency,
              detailLevel: 'both', snapshot: 'current', groupBy: ['currency'],
              columns: ['project', 'currency', 'currentAmount'], includeUnresolved: true } })
          });
          return { status: response.status, type: response.headers.get('content-type'), bytes: [...new Uint8Array(await response.arrayBuffer())] };
         }, { currency, project });
         assert.equal(workbook.status, 200, `XLSX ${currency}: ${workbook.type}`);
        assert.match(workbook.type || '', /spreadsheetml/);
        const workbookPath = join(output, `report-${currency}-${width}.xlsx`);
        writeFileSync(workbookPath, Buffer.from(workbook.bytes));
        const values = numericValues(workbookPath).map(([, value]) => value);
        assert.ok(values.some((value) => value === expected[currency]), `${currency} XLSX must contain ${expected[currency]}`);

         await selectCurrency(currency);
         const [download] = await Promise.all([
           page.waitForEvent('download'),
           page.getByRole('button', { name: 'تصدير Excel' }).click()
         ]);
         const uiWorkbookPath = join(output, `report-ui-${currency}-${width}.xlsx`);
         await download.saveAs(uiWorkbookPath);
         const uiValues = numericValues(uiWorkbookPath).map(([, value]) => value);
         assert.ok(uiValues.some((value) => value === expected[currency]), `${currency} UI XLSX must contain ${expected[currency]}`);
      }

      const invalid = await request('GBP', { project });
       assert.equal(invalid.status, 400, JSON.stringify(invalid.body));
      assert.equal(invalid.body.code, 'REPORT_CURRENCY_UNSUPPORTED');
      console.log(`Reporting browser acceptance ${width}px: EGP default, USD/EUR isolation, XLSX parity, GBP=400`);
      await context.close();
    }
  } finally {
    await browser.close();
    await preview.close();
  }
}

main().catch((error) => { console.error(error.stack || error.message); process.exitCode = 1; });
