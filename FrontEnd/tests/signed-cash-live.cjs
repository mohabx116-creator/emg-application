const { chromium } = require('playwright');
const { readFileSync } = require('node:fs');
const assert = require('node:assert/strict');

async function main() {
  const { target, project, engineer, cookies, payment } = JSON.parse(readFileSync(0, 'utf8'));
  assert.match(target, /^http:\/\/127\.0\.0\.1:\d+$/);
  const { preview } = await import('vite');
  const server = await preview({ preview: { host: '127.0.0.1', port: 0, open: false, proxy: { '/api': target } } });
  try {
    const origin = `http://127.0.0.1:${server.httpServer.address().port}`;
    const browser = await chromium.launch({ channel: 'chrome' });
    try {
      for (const width of [1440, 390]) {
        const context = await browser.newContext({ viewport: { width, height: 900 }, serviceWorkers: 'block' });
        await context.addCookies(cookies.map(cookie => ({ ...cookie, url: origin })));
        const page = await context.newPage();
        if (payment) {
          const { module, id, endpoint } = payment;
          const route = {supplier:'suppliers/' + id, site:'site-movements/' + id, contractor:'contractor-statements'}[module];
          await page.goto(origin + '/emg/' + route);
          let form;
          async function select(combo, option) {
            await combo.click();
            await page.getByRole('option', {name:option}).click();
          }
          if (module === 'supplier') {
            await page.getByRole('tab', {name:'إضافة حركة'}).click();
            form = page.locator('form').filter({has:page.getByRole('button',{name:'حفظ الدفعة'})});
            await form.getByRole('combobox').nth(1).click();
            await page.locator('li[role="option"][data-value^="source:supplier-supply:"]').filter({hasText:'Materials'}).click();
          } else {
            if (module === 'contractor') {
              if (width === 390) await page.getByRole('button',{name:'فتح حساب المقاول'}).click();
              else await page.getByText('Oracle B contractor',{exact:true}).first().click();
            }
            await page.getByRole('button',{name:module === 'contractor' ? 'تسجيل دفعة' : 'تسجيل تسوية',exact:true}).click();
            form = page.getByRole('dialog');
          }
          await select(form.getByRole('combobox').nth(module === 'site' ? 0 : 2), 'عهدة مهندس');
          await select(form.getByLabel('أمين العهدة الدافع'), 'Transfer Engineer');
          await form.getByRole('spinbutton').fill('2500');
          await form.getByLabel('المرجع',{exact:true}).fill('UI-' + module + '-' + width);
          const [response] = await Promise.all([
            page.waitForResponse(r => r.request().method() === 'POST' && new URL(r.url()).pathname === '/api' + endpoint),
            form.getByRole('button',{name:{supplier:'حفظ الدفعة',contractor:'حفظ الدفع',site:'حفظ التسوية'}[module]}).click()
          ]);
          assert.ok(response.ok(), String(response.status()));
          assert.equal(response.request().postDataJSON().custody.payingCustodianId, engineer);
          console.log(module, width, response.status(), 'EGP 2500');
          await context.close();
          continue;
        }
        await page.goto(origin + '/emg');
        await page.getByText('إجمالي دفعات تمويل الأعمال', { exact: true }).first().waitFor();
        await page.goto(origin + '/emg/projects');
        await page.getByText('إجمالي دفعات تمويل الأعمال', { exact: true }).first().waitFor();
        console.log(`Financial terminology displayed on dashboard and projects at ${width}px`);
        await page.goto(origin + '/emg/reports/' + project);
        await page.getByText('المقبوضات المنسوبة للعهدة ناقص المدفوعات (EGP)', { exact: true }).waitFor();
        assert.match(await page.getByText('المقبوضات المنسوبة للعهدة ناقص المدفوعات (EGP)', { exact: true }).locator('..').innerText(), /-10,000/);
        await page.getByText('رصيد العميل', { exact: true }).first().waitFor();
        assert.ok(await page.getByText(/-30,000/).count() > 0);
        assert.equal(await page.locator('body').evaluate(el => getComputedStyle(el).direction), 'rtl');
        console.log(`Authenticated report at ${width}px: client -30,000; attributed receipts less payments -10,000; RTL`);
        await page.goto(origin + '/emg/projects/' + project);
        await page.getByRole('button', { name: 'إدارة أمناء عهدة المشروع' }).waitFor();
        if (process.env.EMG_QA_SCREENSHOTS) {
          await page.evaluate(() => document.fonts.ready);
          await page.screenshot({ path: require('node:path').join(process.env.EMG_QA_SCREENSHOTS, `project-${width}.png`), fullPage: true });
        }
        await page.getByRole('button', { name: 'إدارة أمناء عهدة المشروع' }).click();
        const member = page.getByText(`Custody QA (#${engineer})`, { exact: true }).locator('..');
        await member.getByRole('button', { name: 'تعيين أمين عهدة', exact: true }).click();
        await member.getByRole('button', { name: 'إلغاء تعيين أمين العهدة' }).click();
        await member.getByRole('button', { name: 'تعيين أمين عهدة', exact: true }).waitFor();
        console.log(`Authenticated designation and revocation passed at ${width}px`);
        if (process.env.EMG_QA_FEE_BROWSER === '1') {
          await page.getByRole('button', { name: 'سداد أتعاب المكتب' }).click();
          const form = page.locator('form').filter({ has: page.getByLabel('مرجع السداد') });
          const reference = 'BROWSER-FEE-' + width;
          await form.getByLabel('المبلغ').fill('1500');
          await form.getByLabel('مرجع السداد').fill(reference);
          await form.getByRole('button', { name: 'حفظ السداد' }).click();
          const row = page.getByText(new RegExp(reference)).locator('..');
          await row.getByRole('button', { name: 'تصحيح' }).click();
          await form.getByLabel('المبلغ').fill('1000');
          await form.getByRole('button', { name: 'حفظ السداد' }).click();
          await row.getByText(/1000 EGP/).waitFor();
          page.once('dialog', dialog => dialog.accept());
          await row.getByRole('button', { name: 'إلغاء السداد' }).click();
          await row.getByText(/ملغى/).waitFor();
          console.log(`Authenticated fee entry, correction and cancellation passed at ${width}px`);
          await member.getByRole('button', { name: 'تعيين أمين عهدة', exact: true }).click();
          await member.getByRole('button', { name: 'إلغاء تعيين أمين العهدة' }).waitFor();
          await page.getByRole('button', { name: 'تحويلات العهدة' }).click();
          const transfer = page.locator('form').filter({has: page.getByLabel('مرجع التحويل')});
          await transfer.getByLabel('إلى عهدة').click();
          await page.getByRole('option', {name:'Custody QA'}).click();
          await transfer.getByLabel('مبلغ التحويل').fill('150');
          await transfer.getByLabel('تاريخ التحويل').fill('2026-11-30');
          await transfer.getByLabel('مرجع التحويل').fill('UI-TRANSFER-' + width);
          await transfer.getByLabel('مستند تمويل العجز').fill('Synthetic QA evidence');
          await transfer.getByRole('button', {name:'إرسال للمراجعة'}).click();
          const transferRow = page.getByText(new RegExp('UI-TRANSFER-' + width)).locator('..');
          const cancelResponse = page.waitForResponse(response =>
            response.request().method() === 'POST' && /\/api\/workflow\/custody-transfer\/\d+\/%D8%A5%D9%84%D8%BA%D8%A7%D8%A1$/.test(response.url()));
          await transferRow.getByRole('button', {name:'إلغاء', exact:true}).click();
          assert.ok((await cancelResponse).ok(), 'custody-transfer cancellation request must succeed');
          await transferRow.getByText(/ملغى/).waitFor();
          await member.getByRole('button', { name: 'إلغاء تعيين أمين العهدة' }).click();
          await member.getByRole('button', { name: 'تعيين أمين عهدة', exact: true }).waitFor();
          console.log(`Authenticated transfer submission and cancellation passed at ${width}px`);
        }
        await context.close();
      }
    } finally { await browser.close(); }
  } finally { await server.close(); }
}
main().catch(error => { console.error(error.message); process.exitCode = 1; });
