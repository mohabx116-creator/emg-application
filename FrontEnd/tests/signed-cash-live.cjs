const { chromium } = require('playwright');
const { readFileSync } = require('node:fs');
const assert = require('node:assert/strict');

async function main() {
  const { target, project, engineer, cookies } = JSON.parse(readFileSync(0, 'utf8'));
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
        await page.goto(origin + '/emg/reports/' + project);
        await page.getByText('المقبوضات المنسوبة للعهدة ناقص المدفوعات (EGP)', { exact: true }).waitFor();
        assert.match(await page.getByText('المقبوضات المنسوبة للعهدة ناقص المدفوعات (EGP)', { exact: true }).locator('..').innerText(), /-10,000/);
        await page.getByText('رصيد العميل', { exact: true }).first().waitFor();
        assert.ok(await page.getByText(/-30,000/).count() > 0);
        assert.equal(await page.locator('body').evaluate(el => getComputedStyle(el).direction), 'rtl');
        console.log(`Authenticated report at ${width}px: client -30,000; attributed receipts less payments -10,000; RTL`);
        await page.goto(origin + '/emg/projects/' + project);
        await page.getByRole('button', { name: 'إدارة أمناء عهدة المشروع' }).click();
        const member = page.getByText(`Custody QA (#${engineer})`, { exact: true }).locator('..');
        await member.getByRole('button', { name: 'تعيين أمين عهدة', exact: true }).click();
        await member.getByRole('button', { name: 'إلغاء تعيين أمين العهدة' }).click();
        await member.getByRole('button', { name: 'تعيين أمين عهدة', exact: true }).waitFor();
        console.log(`Authenticated designation and revocation passed at ${width}px`);
        await context.close();
      }
    } finally { await browser.close(); }
  } finally { await server.close(); }
}
main().catch(error => { console.error(error.message); process.exitCode = 1; });
