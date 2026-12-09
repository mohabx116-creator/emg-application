// Existing-project execution-section backfill acceptance on disposable PostgreSQL.
import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { once } from 'node:events';
import { setTimeout as delay } from 'node:timers/promises';

const name = `emg-pro09a-execution-${randomUUID()}`;
const password = `${randomUUID()}Aa1!`;
const directory = mkdtempSync(join(tmpdir(), 'emg-pro09a-execution-'));
const run = (command, args, options = {}) => execFileSync(command, args, { encoding: 'utf8', windowsHide: true, ...options }).trim();
const docker = (...args) => run('docker', args);
let container;
let server;

const startServer = async (env) => {
    server = spawn('dotnet', [resolve('BackEnd/src/EMG.WebApi/bin/Release/net10.0/EMG.WebApi.dll')], { cwd: directory, env, windowsHide: true });
    let log = '';
    server.stdout.on('data', data => { log = (log + data).slice(-30000); });
    server.stderr.on('data', data => { log = (log + data).slice(-30000); });
    for (let i = 0; i < 300 && server.exitCode === null; i++) {
        const match = log.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/);
        if (match) return match[1];
        await delay(200);
    }
    throw new Error(`Server did not start.\n${log}`);
};

const stopServer = async () => {
    const child = server;
    server = undefined;
    if (!child || child.exitCode !== null || child.signalCode !== null) return;
    try {
        if (!child.killed) child.kill('SIGTERM');
    } catch {
        return;
    }
    if (child.exitCode === null && child.signalCode === null) {
        await Promise.race([once(child, 'exit'), delay(5000)]);
    }
};

try {
    container = docker('run', '--name', name, '-d', '-p', '127.0.0.1::5432', '--tmpfs', '/var/lib/postgresql/data',
        '-e', `POSTGRES_PASSWORD=${password}`, '-e', 'POSTGRES_DB=emg_pro09a_qa', 'postgres:16-alpine');
    const port = docker('port', container, '5432/tcp').split(':').pop();
    const connection = `Host=127.0.0.1;Port=${port};Database=emg_pro09a_qa;Username=postgres;Password=${password}`;
    const baseEnv = {
        ...process.env,
        ASPNETCORE_ENVIRONMENT: 'Development',
        DOTNET_ENVIRONMENT: 'Development',
        ASPNETCORE_URLS: 'http://127.0.0.1:0',
        ConnectionStrings__EmgDb: connection,
        Logging__LogLevel__Default: 'Warning',
        'Logging__LogLevel__Microsoft.Hosting.Lifetime': 'Information',
        Security__BootstrapAdmin__Enabled: 'true',
        Security__BootstrapAdmin__UserName: 'pro09a-admin',
        Security__BootstrapAdmin__DisplayName: 'PRO-09A QA',
        Security__BootstrapAdmin__Email: 'pro09a@example.test',
        Security__BootstrapAdmin__Password: password,
    };
    const sql = input => run('docker', ['exec', '-i', container, 'psql', '-XAtq', '-v', 'ON_ERROR_STOP=1', '-U', 'postgres', '-d', 'emg_pro09a_qa'], { input });

    // Wait for PostgreSQL to finish initdb and accept real TCP connections (avoids 57P03 during startup).
    let pgReady = false;
    const probePg = () => run('docker', ['exec', '-e', `PGPASSWORD=${password}`, container, 'psql', '-h', '127.0.0.1', '-U', 'postgres', '-d', 'emg_pro09a_qa', '-XAtq', '-c', 'select 1'], { stdio: 'pipe' });
    for (let attempt = 0; attempt < 60; attempt++) {
        try {
            if (probePg() === '1') {
                await delay(300);
                if (probePg() === '1') { pgReady = true; break; }
            }
        } catch {
            // PostgreSQL still initializing or restarting after initdb.
        }
        await delay(500);
    }
    assert.ok(pgReady, 'Disposable PostgreSQL container did not become ready for TCP connections.');

    const firstOrigin = await startServer({ ...baseEnv, Database__ApplyMigrations: 'true' });
    await fetch(`${firstOrigin}/api/health`);
    await stopServer();

    const projectId = Number(sql(`insert into projects ("Name","Code","Status","OfficeSharePercentage","CreatedAtUtc","ProjectType")
        values ('Oraby QA','PRO09A-ORABY','active',0,now(),'Finishing') returning "Id";`));
    const adminId = Number(sql(`select "Id" from users where "Email"='pro09a@example.test'`));
    assert.ok(projectId > 0);
    assert.ok(adminId > 0);
    sql(`insert into project_work_categories ("ProjectId","Name","Classification","IsActive","CreatedByUserId","CreatedAtUtc") values
        (${projectId},'أعمال الموقع','أعمال الموقع',true,${adminId},now()),
        (${projectId},'الجبس','الجبس',true,${adminId},now()),
        (${projectId},'أعمال لاندسكيب','التشطيبات',true,${adminId},now()),
        (${projectId},'قسم متوقف','التشطيبات',false,${adminId},now());`);

    const origin = await startServer({ ...baseEnv, Database__ApplyMigrations: 'false', Security__BootstrapAdmin__Enabled: 'false' });
    const cookies = {};
    const request = async (path, method = 'GET', body, expected = 200) => {
        const headers = { Cookie: Object.entries(cookies).map(([key, value]) => `${key}=${value}`).join('; ') };
        if (body !== undefined) {
            headers['Content-Type'] = 'application/json';
            headers['X-CSRF-TOKEN'] = decodeURIComponent(cookies.emg_csrf ?? '');
        }
        const response = await fetch(`${origin}${path}`, { method, headers, body: body === undefined ? undefined : JSON.stringify(body) });
        for (const setCookie of response.headers.getSetCookie()) {
            const pair = setCookie.split(';')[0];
            const index = pair.indexOf('=');
            cookies[pair.slice(0, index)] = pair.slice(index + 1);
        }
        const text = await response.text();
        assert.equal(response.status, expected, `${method} ${path}: ${text.slice(0, 1000)}`);
        return text ? JSON.parse(text) : null;
    };
    await request('/api/account/csrf');
    await request('/api/account/login', 'POST', { email: 'pro09a@example.test', password });
    const rotatedPassword = `${password}R1!`;
    await request('/api/account/change-password', 'POST', { currentPassword: password, newPassword: rotatedPassword });
    await request('/api/account/login', 'POST', { email: 'pro09a@example.test', password: rotatedPassword });
    await request('/api/account/csrf');
    const summary = await request(`/api/projects/${projectId}/execution/summary`);
    assert.deepEqual(summary.sections.map(section => section.name), ['الجبس', 'أعمال لاندسكيب']);
    assert.ok(summary.sections.every(section => section.completionPercentage === null));
    assert.equal(summary.weights.sections.length, 2);
    assert.equal(sql(`select count(*) from project_execution_weight_configurations where "ProjectId"=${projectId}`), '1');
    assert.equal(sql(`select count(*) from project_execution_progress_events where "ProjectId"=${projectId}`), '0');
    assert.equal(sql(`select count(*) from site_movements where "ProjectId"=${projectId}`), '0');
    await stopServer();

    const secondOrigin = await startServer({ ...baseEnv, Database__ApplyMigrations: 'false', Security__BootstrapAdmin__Enabled: 'false' });
    await fetch(`${secondOrigin}/api/health`);
    assert.equal(sql(`select count(*) from project_execution_sections where "ProjectId"=${projectId}`), '3');
    assert.equal(sql(`select count(*) from project_execution_weight_configurations where "ProjectId"=${projectId}`), '1');
    console.log('PRO-09A existing-project execution sections: PostgreSQL backfill, custom/disabled/general filtering, no zero progress, and idempotence PASS');
} finally {
    await stopServer();
    if (container) docker('rm', '-f', container);
    rmSync(directory, { recursive: true, force: true });
}
