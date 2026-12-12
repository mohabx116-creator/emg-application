const assert = require('node:assert/strict');
const { chromium } = require('playwright');

async function main() {
  const { preview } = await import('vite');
  const browser = await chromium.launch({ channel: process.env.EMG_BROWSER_CHANNEL || 'chrome' });
  const externalBaseUrl = process.env.EMG_PREVIEW_URL;
  const server = externalBaseUrl ? null : await preview({ preview: { host: '127.0.0.1', port: 0, open: false } });
  const baseUrl = externalBaseUrl || `http://127.0.0.1:${server.httpServer.address().port}`;
  const projects = Array.from({ length: 42 }, (_, i) => ({
    id: i + 1, name: 'مشروع تشطيب ' + 'المرحلةالثانية'.repeat(6) + ' ' + i,
    status: i === 41 ? 'مغلق' : 'نشط', historicalFundingBasis: i ? 'operational' : 'conflicting_ownership',
    historicalFundingUnknown: true, cashBalance: null, totalWorks: 0, totalPayments: null
  }));
  try {
    for (const role of ['admin', 'director']) {
      const page = await browser.newPage({ serviceWorkers: 'block' });
      await page.route('**/api/**', route => {
        const path = new URL(route.request().url()).pathname;
        const data = path === '/api/account/csrf' ? { csrf: true } :
          path === '/api/account/me' ? { user: { id: '1', role, permissions: ['projects.view', 'reports.view', 'suppliers.view', 'advances.view', 'notifications.view', 'attendance.view'], displayName: role === 'admin' ? 'مدير النظام' : 'المدير العام', mustChangePassword: false } } :
          path === '/api/projects' ? projects : [];
        return route.fulfill({ json: data });
      });
      for (const width of [360, 1440]) {
      await page.setViewportSize({ width, height: 900 });
      await page.goto(baseUrl + '/emg/dashboard');
      const card = page.locator('.MuiCard-root').filter({ has: page.getByText('بيانات التمويل تحتاج مراجعة', { exact: true }) });
      const links = card.locator('a[href^="/emg/projects/"]');
      await links.first().waitFor();
      assert.equal(await links.count(), 6);
      assert.match(await card.innerText(), /إجمالي المشاريع المصرح بها 42 \(41 نشط، 1 مغلق\)/);
      await card.getByRole('link', { name: 'عرض كل المشاريع' }).click();
      assert.equal(await page.url(), baseUrl + '/emg/projects');
      await page.goBack();
      await card.getByRole('button', { name: /عرض باقي المشاريع/ }).click();
      assert.deepEqual(await links.evaluateAll(nodes => nodes.map(node => node.getAttribute('href'))), projects.map(p => '/emg/projects/' + p.id));
      assert.ok((await links.allTextContents()).every((name, i) => name.includes(projects[i].name)));
      assert.doesNotMatch(await card.innerText(), /operational|conflicting_ownership/);
      assert.match(await card.innerText(), /تعارض فعلي في إسناد التمويل التاريخي/);
      assert.ok(await links.evaluateAll(nodes => nodes.every(node => getComputedStyle(node).direction === 'rtl' && node.scrollWidth <= node.clientWidth + 1)));
      await card.getByRole('button', { name: 'عرض عدد أقل' }).click();
      assert.equal(await links.count(), 6);
      console.log(role + ' ' + width + 'px: 42 project links verified');
      }
      await page.close();
    }
  } finally {
    await browser.close();
    if (server) await server.close();
  }
}
main().catch(error => { console.error(error); process.exitCode = 1; });
