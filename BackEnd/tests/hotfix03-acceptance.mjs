// Run from the repository root after building the backend in Release.
import assert from 'node:assert/strict';
import { execFileSync, spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join, resolve } from 'node:path';
import { once } from 'node:events';
import { setTimeout as delay } from 'node:timers/promises';

const name = 'emg-closure-' + randomUUID();
const password = randomUUID();
const directory = mkdtempSync(join(tmpdir(), 'emg-closure-'));
const run = (command, args, options = {}) => execFileSync(command, args, { encoding: 'utf8', windowsHide: true, ...options }).trim();
const docker = (...args) => run('docker', args);
let container, server;
try {
    container = docker('run', '--name', name, '-d', '-p', '127.0.0.1::5432', '--tmpfs', '/var/lib/postgresql/data',
        '-e', 'POSTGRES_PASSWORD=' + password, '-e', 'POSTGRES_DB=emg_closure_qa', 'postgres:16-alpine');
    const port = docker('port', container, '5432/tcp').split(':').pop();
    assert.notEqual(port, '5432');
    const env = { ...process.env, ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: 'http://127.0.0.1:0',
        EMG_MIGRATION_HOST: '127.0.0.1', EMG_MIGRATION_PORT: port, EMG_MIGRATION_DATABASE: 'emg_closure_qa',
        ConnectionStrings__EmgDb: `Host=127.0.0.1;Port=${port};Database=emg_closure_qa;Username=postgres;Password=${password}`,
        Security__BootstrapAdmin__Enabled: 'true', Security__BootstrapAdmin__Email: 'qa@example.test',
        Security__BootstrapAdmin__DisplayName: 'Closure QA', Security__BootstrapAdmin__UserName: 'closureqa',
        Security__BootstrapAdmin__Password: password + 'Aa1!', Logging__LogLevel__Default: 'Warning',
        'Logging__LogLevel__Microsoft.Hosting.Lifetime': 'Information' };
    const ef = (...args) => run('dotnet', ['ef', ...args, '--no-build', '--configuration', 'Release',
        '--project', 'BackEnd/src/EMG.Infrastructure', '--startup-project', 'BackEnd/src/EMG.WebApi'], { env });
    const sql = input => run('docker', ['exec','-i',container,'psql','-XAtq','-v','ON_ERROR_STOP=1','-U','postgres','-d','emg_closure_qa'], { input });
    ef('database','update','20261201120411_ProjectTypes');
    sql(`insert into projects ("Name","Code","Status","OfficeSharePercentage","CreatedAtUtc","ProjectType") values ('QA','QA','active',0,now(),'Structural');
        insert into contractors ("Name","IsActive","CreatedAtUtc") values ('Upgrade probe',true,now());
        insert into contractor_payments ("ProjectId","ContractorId","Amount","PaymentDate","PaymentMethod","CreatedAtUtc","Reference","Status")
        values (1,1,7.25,now(),'QA',now(),'probe','ملغى');`);
    assert.match(ef('migrations','list'), /ContractorSiteMovementAttribution \(Pending\)/);
    ef('database','update');
    ef('migrations','has-pending-model-changes');
    assert.equal(sql(`select "Amount" from contractor_payments where "Reference"='probe' and "SiteMovementId" is null`),'7.25');
    assert.equal(sql("select count(*) from pg_indexes where indexname='IX_contractor_payments_SiteMovementId'"),'1');
    assert.match(sql("select pg_get_constraintdef(oid) from pg_constraint where conname='FK_contractor_payments_site_movements_SiteMovementId'"),/ON DELETE RESTRICT/);
    console.log('PostgreSQL migration, snapshot, index, FK and existing payment verified');
    server = spawn('dotnet',[resolve('BackEnd/src/EMG.WebApi/bin/Release/net10.0/EMG.WebApi.dll')],{ cwd: directory, env, windowsHide: true });
    let log = '';
    server.stdout.on('data', d => log = (log + d).slice(-30000));
    server.stderr.on('data', d => log = (log + d).slice(-30000));
    for (let i=0; i<300 && !log.includes('Now listening on:') && server.exitCode === null; i++) await delay(200);
    const base = log.match(/Now listening on: (http:\/\/127\.0\.0\.1:\d+)/)?.[1];
    assert.ok(base, log);
    sql(`update users set "MustChangePassword"=false where "Email"='qa@example.test'`);
    const cookies = {};
    async function request(path, method='GET', body, expected=200) {
        const form = body instanceof FormData;
        const res = await fetch(base+'/api/'+path, { method, headers: { ...(form ? {} : {'Content-Type':'application/json'}),
            Cookie: Object.entries(cookies).map(([k,v])=>k+'='+v).join('; '), 'X-CSRF-TOKEN': decodeURIComponent(cookies.emg_csrf ?? '') },
            body: form ? body : JSON.stringify(body) });
        for (const c of res.headers.getSetCookie()) {
            const pair = c.split(';')[0], i=pair.indexOf('=');
            cookies[pair.slice(0,i)] = pair.slice(i+1);
        }
        const data = await res.text();
        assert.equal(res.status,expected,method+' '+path+' '+data.slice(0,2200));
        return res.headers.get('content-type')?.includes('json') ? JSON.parse(data) : data;
    }
    await request('account/login','POST',{email:'qa@example.test',password:env.Security__BootstrapAdmin__Password});
    await request('account/csrf');
    const projectId=1, currency='EGP';
    await request('advances','POST',{projectId,currency,amount:100000,receivingCustody:'office',reference:'QA-open'});
    const expense = {projectId,currency,movementType:'مصروفات',description:'QA',expenseCategory:'موقع',counterpartyType:'بدون طرف', supplierId:null,contractorId:null,amount:60000};
    await request('site-movements','POST',expense);
    await request('site-movements','POST',{...expense,projectId:999999},404);
    const control = await request('final-accounts/projects/1');
    assert.deepEqual([control.totalWorks,control.totalPayments,control.cashBalance],[60000,100000,40000]);
    const { id: contractorId } = await request('contractors','POST',{name:'QA contractor'});
    await request('site-movements','POST',{...expense,contractorId},400);
    await request('site-movements','POST',{...expense,currency:'EUR'},400);
    const [ {id: siteMovementId} ] = await request('site-movements/batch','POST',{movements:[
        {...expense,contractorId,counterpartyType:'مقاول',amount:20000,unit:'unit',quantity:1,unitPrice:20000}
    ], initialSettlement:null});
    const balance = async () => {
        const a = await request('final-accounts/projects/1');
        assert.deepEqual([a.totalWorks,a.totalPayments,a.cashBalance],[80000,100000,20000]);
        return a.officeCashExpectation;
    };
    const opening = await balance();
    const pay = {projectId,siteMovementId,currency,amount:12000,paymentSource:'مكتب'};
    const payments = 'contractors/'+contractorId+'/payments';
    await request(payments,'POST',{...pay,siteMovementId:999999},409);
    await request(payments,'POST',{...pay,currency:'USD'},409);
    await request('contractors/1/payments','POST',pay,409);
    const payment=await request(payments,'POST',pay);
    assert.equal(payment.siteMovementId,siteMovementId);
    assert.equal(await balance(),opening-12000);
    const movement=await request('site-movements/'+siteMovementId);
    assert.deepEqual([movement.paidAmount,movement.outstandingAmount,movement.paymentState],[12000,8000,'مسدد جزئيًا']);
    const tx='transactions/contractor-payment/'+payment.id;
    await request('transactions/site-movement/'+siteMovementId,'DELETE',undefined,400);
    await request(tx,'PUT',{values:{Amount:21000},reason:'QA'},422);
    const contract=await request('contractors/'+contractorId+'/contracts','POST',{projectId,currency,contractNumber:'QA-contract'});
    const item=await request('contractors/contracts/'+contract.id+'/items','POST',{description:'QA',unit:'unit',approvedQuantity:1,unitRate:20000});
    const statement=await request('contractors/statements','POST',{projectId,contractorId,currency,contractId:contract.id,
        periodFrom:'2026-01-01',periodTo:'2026-01-31',lines:[{contractItemId:item.id,sourceEntityType:'site-movement',sourceEntityId:siteMovementId,quantity:1,unitRate:20000,sourceReference:'QA-line'}]});
    assert.equal(statement.netAmount,8000);
    const account=(await request('contractors')).find(x=>x.id===contractorId);
    assert.equal(account.historicalBalances.length,0);
    assert.deepEqual(['obligation','paid'].map(k=>account.accountSources.reduce((n,s)=>n+s[k],0)),[20000,12000]);
    await request(payments,'POST',pay,409);
    const rest={...pay,siteMovementId:null,contractorStatementId:statement.id,amount:8000};
    const race=await Promise.allSettled([request(payments,'POST',rest),request(payments,'POST',rest)]);
    assert.equal(race.filter(r=>r.status==='fulfilled').length,1);
    assert.match(String(race.find(r=>r.status==='rejected').reason),/409/);
    const full=await request('site-movements/'+siteMovementId);
    assert.deepEqual([full.paidAmount,full.outstandingAmount],[20000,0]);
    await request(tx,'PUT',{values:{Amount:11000},reason:'QA'});
    const form=new FormData();
    form.append('file',new Blob(['QA attachment'],{type:'application/pdf'}),'evidence.pdf');
    const attachment=await request('attachments/contractor-payment/'+payment.id,'POST',form);
    await request(tx,'DELETE');
    assert.equal(await request('attachments/'+attachment.id+'/download'),'QA attachment');
    const updated=(await request('contractors/statements?projectId=1')).find(s=>s.id===statement.id);
    assert.equal(updated.netAmount,12000);
    sql(`update contractor_statements set "DeductionsAmount"=250,"NetAmount"="NetAmount"-250 where "Id"=${statement.id};
        insert into historical_import_batches ("ProjectId","SourceSha256","SourceFileName","MappingVersion","Status","CreatedByUserId","CreatedAtUtc","Version")
        select 1,repeat('0',64),'synthetic.xlsx','QA','posted',"Id",now(),1 from users where "Email"='qa@example.test';
        insert into historical_work_lines ("BatchId","Sheet","Cell","SourceRow","Family","Category","Basis","Amount","Currency","Description","Unit","Party","SourceJson","ContractorId","OperationalTable","OperationalId")
        values (1,'qa','A1',1,'site','QA','QA',20000,'EGP','QA','unit','QA','{}',${contractorId},'SiteMovement',${siteMovementId});`);
    const legacy=(await request('contractors')).find(x=>x.id===contractorId);
    assert.equal(legacy.historicalBalances[0].works,20000);
    assert.deepEqual(legacy.accountBalances.map(x=>[x.obligation,x.paid,x.outstanding]),[[19750,8000,11750]]);
    await request('transactions/site-movement/'+siteMovementId,'DELETE',undefined,400);
    for (const type of ['Finishing',null]) {
        const id=Number(sql(`insert into projects ("Name","Code","Status","OfficeSharePercentage","CreatedAtUtc","ProjectType") values ('qa','qa-${type}','active',0,now(),${type ? "'Finishing'" : 'null'}) returning "Id"`));
        await request('site-movements/batch','POST',{movements:[{...expense,projectId:id,amount:125}]});
        const a=await request('final-accounts/projects/'+id);
        assert.deepEqual([a.totalWorks,a.totalPayments,a.cashBalance],[125,0,-125]);
    }
    console.log('Authenticated API: works 80000, funding 100000, balance 20000, obligation 20000, paid 12000, outstanding 8000, office custody delta -12000. Linkage, correction, reversal, overpayment, concurrency and attachment verified.');
} finally {
    if (server && server.exitCode===null) { const stopped=once(server,'exit'); server.kill(); await stopped; }
    if (container) docker('rm','-f',container);
    rmSync(directory,{recursive:true,force:true});
}
