const { chromium } = require('playwright');
const { readFileSync } = require('node:fs');
const assert = require('node:assert/strict');

async function main() {
  const { target, project, cookies } = JSON.parse(readFileSync(0, 'utf8'));
  assert.match(target, /^http:\/\/127\.0\.0\.1:\d+$/);
  const { preview } = await import('vite');
  const server = await preview({ preview: { host: '127.0.0.1', port: 0, open: false, proxy: { '/api': target } } });
  try {
    const origin = `http://127.0.0.1:${server.httpServer.address().port}`;
    const browser = await chromium.launch({ channel: process.env.EMG_BROWSER_CHANNEL || undefined });
    try {
      for (const width of [1440, 390]) {
        const context = await browser.newContext({ viewport: { width, height: 900 }, serviceWorkers: 'block' });
        try {
          await context.addCookies(cookies.map(cookie => ({ ...cookie, url: origin })));
          const page = await context.newPage();
          await page.goto(origin + '/emg/reports/' + project);
          const liquidity = page.getByText('المتاح للصرف', { exact: true });
          const remaining = page.getByText('المتبقي على المالك للأعمال', { exact: true });
          await liquidity.waitFor();
          assert.match(await liquidity.locator('..').innerText(), /20,000/);
          assert.match(await remaining.locator('..').innerText(), /30,000/);
          assert.equal(await page.locator('body').evaluate(el => getComputedStyle(el).direction), 'rtl');
          console.log(`Authenticated report at ${width}px: available EGP 20,000; remaining from owner EGP 30,000; RTL`);
        } finally {
          await context.close();
        }
      }
    } finally {
      await browser.close();
    }
  } finally {
    await server.close();
  }
}

main().catch(error => { console.error(error.stack); process.exitCode = 1; });
