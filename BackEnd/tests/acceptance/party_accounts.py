"""PRO-07.1-B real HTTP oracle; requires a disposable synthetic API."""
import json, os, time
from http.cookiejar import CookieJar
from urllib import request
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
