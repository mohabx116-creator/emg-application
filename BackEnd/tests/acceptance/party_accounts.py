"""PRO-07.1-B real HTTP oracle; requires a disposable synthetic API."""
import json, os, time
from http.cookiejar import CookieJar
from urllib import request, error
from urllib.parse import urlsplit

api = os.environ['EMG_PARTY_API_URL'].rstrip('/')
assert urlsplit(api).hostname in ('127.0.0.1', 'localhost', 'host.docker.internal'), 'Disposable local API only'
jar = CookieJar()
session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar))

def call(path, method='GET', body=None):
    headers = {}
    if method != 'GET':
        headers['X-CSRF-TOKEN'] = next(c.value for c in jar if c.name == 'emg_csrf')
    if body is not None:
        headers['Content-Type'] = 'application/json'
    with session.open(request.Request(api + path, None if body is None else json.dumps(body).encode(), headers, method=method), timeout=60) as r:
        raw = r.read()
        return json.loads(raw) if raw else None

call('/account/csrf')
password = os.environ['EMG_PARTY_QA_PASSWORD']
call('/account/login', 'POST', {'email': 'pro071b@example.test', 'password': password})
call('/account/change-password', 'POST', {'currentPassword': password, 'newPassword': password + 'R1!'})
call('/account/login', 'POST', {'email': 'pro071b@example.test', 'password': password + 'R1!'})
suffix = str(time.time_ns())
supplier = call('/suppliers', 'POST', {'name': 'QA Supplier ' + suffix})['id']
contractor = call('/contractors', 'POST', {'name': 'QA Contractor ' + suffix})['id']
projects = []
for i, (amount, paid) in enumerate(((30000,10000),(40000,10000),(10000,5000),(20000,20000))):
    project = call('/projects', 'POST', {'name': f'QA {suffix} {i}', 'code': f'Q{suffix}{i}', 'officeSharePercentage': 0, 'projectType': 'Structural', 'clientName': 'QA'})['id']
    projects.append(project)
    call('/advances', 'POST', {'projectId':project, 'amount':200000, 'currency':'EGP', 'reference':f'Q{suffix}{i}'})
    supply = call(f'/suppliers/{supplier}/supplies', 'POST', {'projectId':project,'supplyType':'خامات','itemName':'QA','unit':'unit','quantity':1,'unitPrice':amount})['id']
    call(f'/suppliers/{supplier}/payments', 'POST', {'projectId':project,'supplyId':supply,'amount':paid,'paymentSource':'مكتب','reference':f'S{suffix}{i}'})
    work = call('/site-movements','POST',{'projectId':project,'contractorId':contractor,'currency':'EGP','movementType':'مصروفات','description':'QA','expenseCategory':'تشغيل','unit':'unit','quantity':1,'unitPrice':amount,'isPaid':False})['id']
    call(f'/contractors/{contractor}/payments','POST',{'projectId':project,'siteMovementId':work,'amount':paid,'currency':'EGP','paymentSource':'مكتب','reference':f'C{suffix}{i}'})
for kind, party in (('suppliers',supplier),('contractors',contractor)):
    detail = call(f'/{kind}/{party}/account?pageSize=1')
    summary = detail['summary'][0]
    actual = tuple(summary[k] for k in ('obligations','effectivePaid','outstandingLiability'))
    assert actual == (100000,45000,55000), (kind, actual)
    assert detail['totalItems'] == 4 and len(detail['items']) == 1
    assert call(f'/{kind}/{party}/account?page=2&pageSize=1')['summary'] == detail['summary']
    listing = call(f'/{kind}/accounts?search={suffix}')
    assert listing['summary'] == detail['summary']
    assert isinstance(call(f'/{kind}'), list), 'Legacy shape changed'
    print(kind, actual, 'pagination and legacy responses PASS')

# A contract is an association even before it has a payable statement.
large = call('/contractors', 'POST', {'name':'100-project QA ' + suffix})['id']
large_supplier = call('/suppliers', 'POST', {'name':'100-project supplier QA ' + suffix})['id']
for i in range(100):
    project = call('/projects','POST',{'name':f'Scale {suffix} {i:03}', 'code':f'L{suffix}{i}', 'officeSharePercentage':0,'projectType':'Structural','clientName':'QA'})['id']
    call(f'/contractors/{large}/contracts','POST',{'projectId':project,'contractNumber':f'L{suffix}{i}','currency':'EGP'})
    call(f'/suppliers/{large_supplier}/supplies','POST',{'projectId':project,'supplyType':'خامات','itemName':'QA','unit':'unit','quantity':1,'unitPrice':10})
for kind, party in (('suppliers',large_supplier),('contractors',large)):
    seen = []
    first = call(f'/{kind}/{party}/account?pageSize=17&sort=id')
    for page in range(1,7):
        data = call(f'/{kind}/{party}/account?pageSize=17&sort=id&page={page}')
        assert data['totalItems'] == 100
        assert data['summary'] == first['summary']
        seen.extend(p['projectId'] for p in data['items'])
    assert len(seen) == len(set(seen)) == 100 and seen == sorted(seen)
    assert call(f'/{kind}/{party}/account?projectId={seen[0]}')['totalItems'] == 1
    assert call(f'/{kind}/{party}/account?search=Scale%20{suffix}%20099')['totalItems'] == 1
    print(kind, '100 projects, search, sorting, stable summaries PASS')

# Multi-currency source work; no exchange-rate aggregation.
call('/site-movements','POST',{'projectId':projects[0],'contractorId':contractor,'currency':'USD','movementType':'مصروفات','description':'USD QA','expenseCategory':'تشغيل','unit':'unit','quantity':1,'unitPrice':700,'isPaid':False})
usd = call(f'/contractors/{contractor}/account?currency=USD')['summary']
assert len(usd) == 1 and usd[0]['obligations'] == 700 and usd[0]['currency'] == 'USD'
assert call(f'/contractors/{contractor}/account?currency=EGP')['summary'][0]['obligations'] == 100000
print('contractor USD/EGP isolation PASS')

# Invoice header and generated movement must not duplicate component supplies.
invoice_party = call('/suppliers','POST',{'name':'Invoice QA '+suffix})['id']
call('/suppliers/invoices','POST',{'projectId':projects[0],'supplierId':invoice_party,'currency':'EGP','initialPayment':0,'lines':[{'description':'line one','unit':'unit','quantity':1,'unitPrice':400},{'description':'line two','unit':'unit','quantity':1,'unitPrice':600}]})
invoice_balance = call(f'/suppliers/{invoice_party}/account')['summary'][0]
assert invoice_balance['obligations'] == 1000, invoice_balance
print('invoice components 1000, header/movement not duplicated PASS')

# Independent engineer session exercises database-backed scope, not synthetic claims.
engineer_password = 'Synthetic-Scoped-QA-2026!'
engineer_email = f'scoped{suffix}@example.test'
engineer = call('/users','POST',{'userName':'scoped'+suffix,'email':engineer_email,'displayName':'Scoped QA','password':engineer_password,'role':'engineer'})['id']
call(f'/users/{engineer}/projects/{projects[0]}','POST')
call('/account/logout','POST')
jar.clear()
call('/account/csrf')
call('/account/login','POST',{'email':engineer_email,'password':engineer_password})
call('/account/change-password','POST',{'currentPassword':engineer_password,'newPassword':engineer_password+'R1!'})
call('/account/login','POST',{'email':engineer_email,'password':engineer_password+'R1!'})
for kind, party, hidden in (('suppliers',supplier,large_supplier),('contractors',contractor,large)):
    scoped = call(f'/{kind}/{party}/account?currency=EGP')
    assert scoped['totalItems'] == 1
    assert scoped['summary'][0]['obligations'] == 30000
    assert call(f'/{kind}/{party}/account?projectId={projects[1]}')['items'] == []
    assert call(f'/{kind}/accounts?search=100-project')['totalItems'] == 0
    try:
        call(f'/{kind}/{hidden}/account')
        raise AssertionError('Out-of-scope direct ID exposed')
    except error.HTTPError as exc:
        assert exc.code == 404, exc.code
print('engineer scope, direct IDs, search and metadata isolation PASS')
