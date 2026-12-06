import assert from 'node:assert/strict';
import fs from 'node:fs';
import http from 'node:http';
import path from 'node:path';
import { createRequire } from 'node:module';
import { spawn } from 'node:child_process';
import { setTimeout as delay } from 'node:timers/promises';

const require = createRequire(import.meta.url);
const { chromium } = require('playwright');
const root = path.resolve(import.meta.dirname, '..', '..');
const pg = process.env.EMG_USER_ARCHIVAL_PG_CONNECTION;
assert.ok(pg, 'EMG_USER_ARCHIVAL_PG_CONNECTION is required');
// The unified browser acceptance runs immediately before this script on the same
// disposable database and rotates its bootstrap password through the official API.
// Reuse that existing acceptance account rather than creating a second smoke user.
const email = process.env.EMG_USER_ARCHIVAL_EMAIL || 'uop-ci@example.test';
const password = process.env.EMG_USER_ARCHIVAL_PASSWORD || 'UopCiAccept!2026Aa1R1!';
const artifact = path.join(root, 'FrontEnd', 'test-artifacts', 'user-archival');
fs.mkdirSync(artifact, { recursive: true });

const api = spawn('dotnet', [path.join(root, 'BackEnd', 'src', 'EMG.WebApi', 'bin', 'Release', 'net10.0', 'EMG.WebApi.dll')], {
  cwd: root, env: { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: 'http://127.0.0.1:0', ConnectionStrings__EmgDb: pg,
    Security__BootstrapAdmin__Enabled: 'true', Security__BootstrapAdmin__Email: email, Security__BootstrapAdmin__UserName: 'pro04bbrowser',
    Security__BootstrapAdmin__DisplayName: 'PRO-04B Browser', Security__BootstrapAdmin__Password: password }
});
let log = '';
api.stdout.on('data', d => { log = (log + d).slice(-20000); });
api.stderr.on('data', d => { log = (log + d).slice(-20000); });
for (let i = 0; i < 200 && !log.includes('Now listening on:') && api.exitCode === null; i++) await delay(200);
const apiBase = log.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/)?.[1];
assert.ok(apiBase, `API failed to start: ${log}`);

const dist = path.join(root, 'FrontEnd', 'dist');
const proxy = http.createServer((req, res) => {
  if ((req.url || '').startsWith('/api/')) {
    const target = new URL(apiBase);
    const p = http.request({ hostname: target.hostname, port: target.port, path: req.url, method: req.method, headers: { ...req.headers, host: target.host } }, r => { res.writeHead(r.statusCode ?? 500, r.headers); r.pipe(res); });
    p.on('error', e => { res.writeHead(502); res.end(String(e)); }); req.pipe(p); return;
  }
  let file = path.join(dist, (req.url || '/') === '/' ? 'index.html' : (req.url || '/'));
  if (!fs.existsSync(file) || fs.statSync(file).isDirectory()) file = path.join(dist, 'index.html');
  res.writeHead(200, { 'Content-Type': file.endsWith('.js') ? 'application/javascript' : 'text/html' }); fs.createReadStream(file).pipe(res);
});
await new Promise(resolve => proxy.listen(0, '127.0.0.1', resolve));
const origin = `http://127.0.0.1:${proxy.address().port}`;
const browser = await chromium.launch({ headless: true });
try {
  let activePassword = password;
  let passwordRotated = false;
  for (const viewport of [{ width: 1440, height: 900 }, { width: 390, height: 844 }]) {
    const context = await browser.newContext({ viewport, serviceWorkers: 'block' });
    const page = await context.newPage();
    const gotoApp = async (url) => {
      for (let attempt = 0; attempt < 3; attempt++) {
        try {
          await page.goto(url, { waitUntil: 'domcontentloaded' });
          return;
        } catch (error) {
          const retryableNavigation = String(error).includes('ERR_ABORTED') || String(error).includes('interrupted by another navigation');
          if (!retryableNavigation || attempt === 2) throw error;
          await delay(250);
        }
      }
    };
    await gotoApp(`${origin}/login`);
    await page.getByLabel(/البريد الإلكتروني|Email/i).fill(email);
    await page.getByRole('textbox', { name: /كلمة المرور|Password/i }).fill(activePassword);
    const loginResponse = page.waitForResponse(response => response.url().includes('/api/account/login') && response.request().method() === 'POST');
    await page.getByRole('button', { name: /دخول|Login/i }).click();
    const loginStatus = (await loginResponse).status();
    assert.ok([200, 201, 204].includes(loginStatus), `browser login failed with HTTP ${loginStatus}`);
    if (!passwordRotated) {
      const rotatedPassword = `${activePassword}R1!`;
      const changed = await page.evaluate(async ({ password, rotatedPassword }) => {
        const csrf = decodeURIComponent(document.cookie.split('; ').find(item => item.startsWith('emg_csrf='))?.split('=').slice(1).join('=') ?? '');
        const response = await fetch('/api/account/change-password', { method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf }, body: JSON.stringify({ currentPassword: password, newPassword: rotatedPassword }) });
        return response.ok;
      }, { password: activePassword, rotatedPassword });
      assert.ok(changed, 'bootstrap admin password rotation failed');
      activePassword = rotatedPassword;
      passwordRotated = true;
      await gotoApp(`${origin}/login`);
      await page.getByLabel(/البريد الإلكتروني|Email/i).fill(email);
      await page.getByRole('textbox', { name: /كلمة المرور|Password/i }).fill(activePassword);
      const reloginResponse = page.waitForResponse(response => response.url().includes('/api/account/login') && response.request().method() === 'POST');
      await page.getByRole('button', { name: /دخول|Login/i }).click();
      const reloginStatus = (await reloginResponse).status();
      assert.ok([200, 201, 204].includes(reloginStatus), `browser re-login after password rotation failed with HTTP ${reloginStatus}`);
    }
    await gotoApp(`${origin}/emg/users`);
    await page.getByText('المستخدمون').first().waitFor({ state: 'visible', timeout: 15000 });
    const displayName = `PRO-04B browser target ${viewport.width}`;
    const created = await page.evaluate(async ({ displayName, width }) => {
      const csrf = decodeURIComponent(document.cookie.split('; ').find(item => item.startsWith('emg_csrf='))?.split('=').slice(1).join('=') ?? '');
      const response = await fetch('/api/users', {
        method: 'POST', headers: { 'Content-Type': 'application/json', 'X-CSRF-TOKEN': csrf },
        body: JSON.stringify({ userName: `pro04b_browser_${width}`, email: `pro04b_browser_${width}@example.test`, displayName, password: 'Pro04B-Target-2026!Aa', role: 'user' })
      });
      if (!response.ok) throw new Error(`fixture user creation failed: ${response.status}`);
      return response.json();
    }, { displayName, width: viewport.width });
    await page.reload({ waitUntil: 'networkidle' });
    if (viewport.width <= 500) {
      const card = page.getByText(displayName, { exact: true }).locator('..').locator('..').locator('..');
      await card.getByRole('button', { name: 'حذف', exact: true }).click();
    } else {
      const row = page.getByRole('row').filter({ hasText: displayName });
      await row.getByRole('button', { name: 'أرشفة وحذف الحساب' }).click();
    }
    const deletion = page.getByRole('dialog');
    await deletion.getByLabel('سبب الأرشفة والإيقاف').fill('PRO-04B browser acceptance');
    const deletionResponse = page.waitForResponse(response => response.url().includes(`/api/users/${created.id}`) && response.request().method() === 'DELETE');
    await deletion.getByRole('button', { name: 'حذف الحساب', exact: true }).click();
    assert.equal((await deletionResponse).status(), 200);
    await page.getByText(displayName, { exact: true }).waitFor({ state: 'detached', timeout: 15000 });
    if (viewport.width === 1440) {
      const openCustody = await page.evaluate(async () => {
        const csrf = () => decodeURIComponent(document.cookie.split('; ').find(item => item.startsWith('emg_csrf='))?.split('=').slice(1).join('=') ?? '');
        const request = async (path, method = 'GET', body) => {
          const headers = method === 'GET' ? {} : { 'X-CSRF-TOKEN': csrf() };
          if (body !== undefined) headers['Content-Type'] = 'application/json';
          const response = await fetch(path, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
          if (!response.ok) throw new Error(`${method} ${path} failed: ${response.status}`);
          return response.status === 204 ? null : response.json();
        };
        const me = await request('/api/account/me');
        if (!me?.user?.id || me.user.isActive === false) throw new Error('authenticated administrator identity was not established');
        const project = await request('/api/projects', 'POST', { name: 'PRO-04B browser custody', code: `PRO04B-BROWSER-${Date.now()}`, clientName: 'PRO-04B browser client', projectType: 'Structural', officeSharePercentage: 0 });
        const engineer = await request('/api/users', 'POST', { userName: `pro04b_open_${Date.now()}`, email: `pro04b_open_${Date.now()}@example.test`, displayName: 'PRO-04B browser open custody', password: 'PRO04B-Open-2026!Aa', role: 'engineer' });
        await request(`/api/users/${engineer.id}/projects/${project.id}`, 'POST');
        await request(`/api/users/${engineer.id}/projects/${project.id}/custodian`, 'PUT', true);
        await request('/api/advances', 'POST', { projectId: project.id, amount: 100000, currency: 'EGP', receivingCustody: 'office', reference: `PRO04B-BROWSER-RECEIPT-${Date.now()}` });
        await request(`/api/projects/${project.id}/custody/transfers`, 'POST', { fromCustodianId: null, toCustodianId: engineer.id, amount: 20000, currency: 'EGP', transferDate: '2026-12-06', reference: `PRO04B-BROWSER-TRANSFER-${Date.now()}`, shortfallEvidence: null });
        return { id: engineer.id, name: engineer.displayName };
      });
      await page.waitForFunction(async (name) => {
        const response = await fetch('/api/users');
        if (!response.ok) return false;
        const users = await response.json();
        return users.some((user) => user.displayName === name && user.isActive !== false);
      }, openCustody.name, { timeout: 15000 });
      await page.reload({ waitUntil: 'networkidle' });
      const refreshedUsers = page.waitForResponse(response => response.url().includes('/api/users') && response.request().method() === 'GET');
      await page.getByRole('button', { name: 'تحديث', exact: true }).click();
      const refreshedUsersBody = await (await refreshedUsers).json();
      assert.ok(refreshedUsersBody.some((user) => user.displayName === openCustody.name && user.isActive !== false), 'open-custody fixture missing from refreshed user list');
      await page.getByPlaceholder('ابحث بالاسم الكامل أو البريد الإلكتروني أو الدور الوظيفي...').fill(openCustody.name);
      const openUser = page.getByText(openCustody.name);
      const openRow = viewport.width <= 500 ? openUser.locator('..').locator('..').locator('..') : page.getByRole('row').filter({ hasText: openCustody.name });
      if (await openUser.count() === 0) {
        await page.screenshot({ path: path.join(artifact, 'users-open-custody-debug.png'), fullPage: true });
        fs.writeFileSync(path.join(artifact, 'users-open-custody-debug.html'), await page.content());
      }
      await openRow.getByRole('button', { name: viewport.width <= 500 ? 'حذف' : 'أرشفة وحذف الحساب', exact: viewport.width <= 500 }).click();
      const blocked = page.getByRole('dialog');
      const blockedDelete = blocked.getByRole('button', { name: 'حذف الحساب', exact: true });
      assert.equal(await blockedDelete.isDisabled(), true, 'deletion confirmation must require a reason');
      await blocked.getByLabel('سبب الأرشفة والإيقاف').fill('PRO-04B open custody rejection');
      const blockedResponse = page.waitForResponse(response => response.url().includes(`/api/users/${openCustody.id}`) && response.request().method() === 'DELETE');
      await blockedDelete.click();
      assert.equal((await blockedResponse).status(), 409, 'open custody deletion must return HTTP 409');
      await page.getByRole('alert').filter({ hasText: /عهدة|custody/i }).waitFor({ state: 'visible', timeout: 10000 });
      await page.reload({ waitUntil: 'networkidle' });
      await openUser.waitFor({ state: 'visible', timeout: 10000 });
      await page.screenshot({ path: path.join(artifact, 'users-open-custody-rejected-1440.png'), fullPage: true });
      await blocked.getByRole('button', { name: /إغلاق|Close|إلغاء|Cancel/i }).first().click().catch(() => {});
    }
    await page.screenshot({ path: path.join(artifact, `users-${viewport.width}.png`), fullPage: true });
    await context.close();
  }
} finally {
  await browser.close(); proxy.close(); api.kill();
}
console.log('PRO-04B authenticated browser user-management acceptance: PASS (1440px, 390px)');
