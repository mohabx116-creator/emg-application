"""Synthetic historical fixtures only. Requires psycopg and a disposable QA database."""
import os, json, time
from urllib import request
from http.cookiejar import CookieJar
import psycopg

dsn = os.environ['EMG_PARTY_QA_DSN']
api = os.environ['EMG_PARTY_API_URL'].rstrip('/')
jar = CookieJar()
session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar))
def call(path, body=None):
    headers = {'Content-Type':'application/json'}
    if body is not None:
        headers['X-CSRF-TOKEN'] = next(c.value for c in jar if c.name == 'emg_csrf')
    with session.open(request.Request(api+path, None if body is None else json.dumps(body).encode(), headers), timeout=60) as r:
        return json.loads(r.read())
call('/account/csrf')
call('/account/login', {'email':'pro071b@example.test','password':os.environ['EMG_PARTY_QA_PASSWORD']})
actor = int(call('/account/me')['user']['id'])
suffix = str(time.time_ns())
project = call('/projects',{'name':'Historical QA '+suffix,'code':'H'+suffix,'officeSharePercentage':0,'projectType':'Structural','clientName':'QA'})['id']
supplier = call('/suppliers',{'name':'Historical supplier '+suffix})['id']
contractor = call('/contractors',{'name':'Historical contractor '+suffix})['id']
with psycopg.connect(dsn) as db:
    assert db.info.dbname == 'emg_pro071b_qa' and db.info.host in ('localhost','127.0.0.1','host.docker.internal') and db.info.port == 55479, 'Disposable QA database required'
    with db.cursor() as c:
        c.execute('INSERT INTO historical_import_batches ("ProjectId","SourceSha256","SourceFileName","MappingVersion","Status","CreatedByUserId","CreatedAtUtc","Version") VALUES (%s,%s,%s,%s,%s,%s,now(),1) RETURNING "Id"', (project,suffix,'synthetic.xlsx','qa','POSTED',actor))
        batch = c.fetchone()[0]
        for party_col, party in (('SupplierId',supplier),('ContractorId',contractor)):
            for currency, obligation, payment in (('EGP',1000,300),('USD',200,50)):
                sheet = 'synthetic-' + party_col + '-' + currency
                c.execute(f'INSERT INTO historical_work_lines ("BatchId","Sheet","Cell","SourceRow","Family","Category","Basis","Amount","Currency","Description","Unit","Party","{party_col}","SourceJson") VALUES (%s,%s,%s,10,%s,%s,%s,%s,%s,%s,%s,%s,%s,%s)', (batch,sheet,'J10','site','site','work',obligation,currency,'synthetic unknown author','unit','QA',party,'{}'))
                c.execute(f'INSERT INTO historical_settlements ("BatchId","Sheet","Cell","Category","Amount","Currency","Party","Narrative","SourceJson","{party_col}") VALUES (%s,%s,%s,%s,%s,%s,%s,%s,%s,%s)', (batch,sheet,'K10','site',payment,currency,'QA','synthetic','{}',party))
for kind, party in (('suppliers',supplier),('contractors',contractor)):
    result = call(f'/{kind}/{party}/account')
    assert result['totalItems'] == 1
    balances = {b['currency']:b for b in result['summary']}
    for currency, expected in (('EGP',(1000,300,700)),('USD',(200,50,150))):
        actual = tuple(balances[currency][k] for k in ('obligations','effectivePaid','outstandingLiability'))
        assert actual == expected, (kind,currency,actual)
        filtered = call(f'/{kind}/{party}/account?currency={currency}')
        assert len(filtered['summary']) == 1 and filtered['summary'][0] == balances[currency]
        print(kind,currency,'historical expected/actual',expected,actual)
        if os.environ.get('EMG_PARTY_PROJECT_ACCEPTANCE') == 'true':
            account = call(f'/{kind}/{party}/projects/{project}/account?currency={currency}')
            assert account['current'][0] == balances[currency]
            assert account['completeness'] == 'incomplete_history'
            assert currency+':missing_business_date' in account['historyLimitations']
            assert all(r['reference'].startswith('synthetic-') for r in account['items'])
            assert all(r['openingBalance'] is None and r['closingBalance'] is None for r in account['period'])
            print(kind,currency,'C2 historical completeness and source references PASS')
