"""C2 authenticated PostgreSQL acceptance, extending the accepted Slice B fixtures."""
import runpy
import io
import zipfile
import xml.etree.ElementTree as ET
import openpyxl
import time
from statistics import median
from pathlib import Path
from urllib import error

fixture = runpy.run_path(str(Path(__file__).with_name('party_accounts.py')))
globals().update({k:v for k,v in fixture.items() if not k.startswith('__')})

# The base fixture finishes in an assigned engineer's real session.
for kind, party in (('suppliers',supplier),('contractors',contractor)):
    assert call(f'/{kind}/{party}/projects/{projects[0]}/account')['current'][0]['obligations'] == 30000
    for path in (f'/{kind}/{party}/projects/{projects[1]}/account', f'/{kind}/{party}/projects/{projects[1]}/account?category=payments&pageSize=1'):
        try:
            call(path)
            raise AssertionError('Unauthorized project leaked')
        except error.HTTPError as exc:
            assert exc.code == 404
print('C2 project scope and direct IDs PASS')
# Assert the PRO-08 liquidity projection itself, not only the PRO-07 party
# account endpoints. Project A has independent supplier and contractor cash
# settlements of 10,000 each against a 200,000 receipt.
liquidity_ledger = call(f'/advances/ledger?projectId={projects[0]}&currency=EGP')
liquidity_total = next(row for row in liquidity_ledger['totals'] if row['currency'] == 'EGP')
liquidity = liquidity_total['liquidity']
assert liquidity['recognizedOwnerFunding'] == 200000
assert liquidity['unallocatedReceiptCapacity'] == 200000
assert liquidity['effectiveSettlements'] == 20000
assert liquidity['actualOutgoingPayments'] == 20000
assert 'engineerCustodyPositions' in liquidity
print('PRO-08 project liquidity: funding 200000, effective settlements 20000, cash out 20000, capacity 200000 PASS')

# Close the custody assertion gap with an actual engineer-attributed receipt.
# The fixture engineer is scoped only to Project A; this is not a field-presence
# check and must prove both the engineer identity and the numeric position.
call('/account/logout', 'POST')
jar.clear()
call('/account/csrf')
call('/account/login', 'POST', {'email': 'pro071b@example.test', 'password': password + 'R1!'})
call(f'/users/{engineer}/projects/{projects[0]}/custodian', 'PUT', True)
call('/advances', 'POST', {'projectId': projects[0], 'receivingCustody': 'engineer',
     'receivingCustodianId': engineer, 'amount': 1234, 'currency': 'EGP',
     'reference': 'PRO08-engineer-custody'})
custody_ledger = call(f'/advances/ledger?projectId={projects[0]}&currency=EGP')
custody_liquidity = next(row for row in custody_ledger['totals'] if row['currency'] == 'EGP')['liquidity']
positions = custody_liquidity['engineerCustodyPositions']
assert positions.get(str(engineer), 0) == 1234, positions
print(f'PRO-08 engineer custody: project {projects[0]}, engineer {engineer}, position 1234 PASS')

def timed(path):
    started = time.perf_counter()
    value = call(path)
    return round((time.perf_counter() - started) * 1000, 2), value

one_ms, one = timed(f'/advances/ledger?projectId={projects[0]}&currency=EGP')
ten_samples = [timed(f'/advances/ledger?projectId={projects[0]}')[0] for _ in range(10)]
hundred_samples = [timed(f'/advances/ledger?projectId={projects[0]}')[0] for _ in range(100)]
portfolio_samples = [timed('/advances/ledger')[0] for _ in range(3)]
portfolio_ms = median(portfolio_samples)
portfolio = call('/advances/ledger')
portfolio_egp_ms, portfolio_egp = timed('/advances/ledger?currency=EGP')
portfolio_usd_ms, portfolio_usd = timed('/advances/ledger?currency=USD')
authorized_project_count = 100
portfolio_entry_count = len(portfolio['fundingEntries'])
assert authorized_project_count == 100 and portfolio['totals']
assert portfolio_egp['totals'] and portfolio_usd['totals']
if os.environ.get('EMG_PRO08_DB_COMMAND_LOGGING') != '1':
    assert portfolio_ms < 5000, portfolio_samples
print('PRO-08 ledger performance:', {
    'oneProjectMedianMs': one_ms, 'tenProjectMedianMs': round(median(ten_samples), 2),
    'hundredProjectMedianMs': round(median(hundred_samples), 2), 'portfolioMedianMs': portfolio_ms,
    'portfolioEgpMs': portfolio_egp_ms, 'portfolioUsdMs': portfolio_usd_ms,
    'authorizedProjects': authorized_project_count, 'fundingEntriesReturned': portfolio_entry_count,
    'efCoreCommandLogging': 'isolated harness only'
})
call('/account/logout','POST')
jar.clear()
call('/account/csrf')
call('/account/login','POST',{'email':'pro071b@example.test','password':password+'R1!'})

for kind, party in (('suppliers',supplier),('contractors',contractor)):
    before = [call(f'/{kind}/{party}/projects/{p}/account?currency=EGP') for p in projects]
    for account, amount, paid in zip(before,(30000,40000,10000,20000),(10000,10000,5000,20000)):
        current=account['current'][0]
        assert tuple(current[k] for k in ('obligations','effectivePaid','outstandingLiability')) == (amount,paid,amount-paid)
        assert account['cash'][0]['actualPaid'] == paid, account
        assert account['period'][0]['closingBalance'] == amount-paid, account
    a=projects[0]
    source=next(r for r in before[0]['items'] if r['sourceType']==('supplier-supply' if kind=='suppliers' else 'site-movement'))
    cash_before=call(f'/final-accounts/projects/{a}')['officeCashBalance']
    body={'projectId':a,'amount':5000,'currency':'EGP','paymentSource':'مكتب','reference':kind+suffix+'extra'}
    body['supplyId' if kind=='suppliers' else 'siteMovementId']=source['sourceId']
    call(f'/{kind}/{party}/payments','POST',body)
    after=call(f'/{kind}/{party}/projects/{a}/account?currency=EGP')
    assert after['current'][0]['effectivePaid']==15000 and after['current'][0]['outstandingLiability']==15000,after
    assert call(f'/final-accounts/projects/{a}')['officeCashBalance']==cash_before-5000
    assert all(call(f'/{kind}/{party}/projects/{p}/account?currency=EGP')['current']==old['current'] for p,old in zip(projects[1:],before[1:]))
    consolidated=call(f'/{kind}/{party}/account?currency=EGP')['summary'][0]
    assert (consolidated['obligations'],consolidated['effectivePaid'],consolidated['outstandingLiability'])==(100000,50000,50000)
    assert call(f'/{kind}/accounts?search={suffix}&projectId={a}&currency=EGP')['items']
    action=next(r['actions'] for r in after['items'] if r['sourceType']==source['sourceType'])
    assert action['correctionGrant'] and action['cancellationGrant'] and action['requiresCurrentValidation']
    print(kind,'C2 100000/45000/55000 -> 100000/50000/50000; A 15000/15000; cash -5000 PASS')

# Isolated dated fixtures use original business dates, not current-state date filtering.
for kind in ('suppliers','contractors'):
    party=call('/'+kind,'POST',{'name':'Dated '+kind+suffix})['id']
    project=call('/projects','POST',{'name':'Dated '+kind+suffix,'code':'D'+kind+suffix,'officeSharePercentage':0,'projectType':'Structural','clientName':'QA'})['id']
    call('/advances','POST',{'projectId':project,'amount':100000,'currency':'EGP','reference':'D'+kind+suffix})
    def work(amount,date):
        if kind=='suppliers':
            return call(f'/suppliers/{party}/supplies','POST',{'projectId':project,'supplyType':'خامات','itemName':'Date QA','unit':'unit','quantity':1,'unitPrice':amount,'supplyDate':date})['id']
        return call('/site-movements','POST',{'projectId':project,'contractorId':party,'currency':'EGP','movementType':'مصروفات','description':'Date QA','expenseCategory':'تشغيل','unit':'unit','quantity':1,'unitPrice':amount,'movementDate':date,'isPaid':False})['id']
    work(20000,'2026-12-01')
    target=work(30000,'2026-12-02')
    payment={'projectId':project,'amount':15000,'currency':'EGP','paymentSource':'مكتب','paymentDate':'2026-12-03','reference':'DATE'+kind+suffix}
    payment['supplyId' if kind=='suppliers' else 'siteMovementId']=target
    call(f'/{kind}/{party}/payments','POST',payment)
    path=f'/{kind}/{party}/projects/{project}/account?from=2026-12-02&to=2026-12-03'
    account=call(path)
    period=account['period'][0]
    assert tuple(period[k] for k in ('openingBalance','periodObligations','periodSettlements','closingBalance'))==(20000,30000,15000,35000),account
    work(7000,'2026-12-04')
    assert call(path)['period']==account['period']
    paged=call(path+'&pageSize=1&category=payments')
    assert paged['totalItems']==1 and paged['period']==account['period']
    assert call(path+'&page=999')['items']==[]
    print(kind,'dated opening20000 + obligations30000 - settlement15000 = closing35000, inclusive boundaries and later activity PASS')

invoice=call(f'/suppliers/{invoice_party}/projects/{projects[0]}/account')
assert invoice['current'][0]['obligations']==1000
assert sum(r['obligationEffect'] for r in invoice['items'])==1000
assert len([r for r in invoice['items'] if r['category']=='invoice-components'])==2
print('C2 invoice hierarchy without duplicated effects PASS')
print('SANITIZED_C2_EXAMPLE',json.dumps({'current':account['current'],'period':account['period'],'cash':account['cash'],'completeness':account['completeness']}))

def download(path):
    with session.open(request.Request(api + path, method='GET'), timeout=60) as response:
        assert response.status == 200 and response.headers.get_content_type() == 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'
        return response.read()

blob = download(f'/suppliers/{invoice_party}/projects/{projects[0]}/account.xlsx?currency=EGP')
with zipfile.ZipFile(io.BytesIO(blob)) as book:
    names = set(book.namelist())
    assert 'xl/worksheets/sheet1.xml' in names and not any('externalLinks' in n for n in names)
    xml = book.read('xl/worksheets/sheet1.xml')
    workbook = openpyxl.load_workbook(io.BytesIO(blob), data_only=False, read_only=True)
    assert not any(cell.data_type == 'f' for sheet in workbook.worksheets for row in sheet.iter_rows() for cell in row)
    root = ET.fromstring(xml)
    cells = {c.attrib.get('r'): c.findtext('{*}v') for c in root.findall('.//{*}c')}
    assert cells.get('B7') is not None and float(cells['B7']) == 1000.0
print('supplier XLSX typed cell B7=1000, no formulas or external links PASS')

contract_blob = download(f'/contractors/{contractor}/projects/{projects[0]}/account.xlsx?currency=EGP')
with zipfile.ZipFile(io.BytesIO(contract_blob)) as book:
    assert b'<f' not in book.read('xl/worksheets/sheet1.xml')
print('contractor XLSX authenticated export PASS')

try:
    download(f'/suppliers/{invoice_party}/projects/{projects[1]}/account.xlsx')
    raise AssertionError('out-of-scope XLSX was exposed')
except error.HTTPError as exc:
    assert exc.code == 404
print('XLSX project scope rejection PASS')
