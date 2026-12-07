"""Focused authenticated Level 3 XLSX acceptance against disposable PostgreSQL."""
import io, json, os, time, zipfile, xml.etree.ElementTree as ET
from http.cookiejar import CookieJar
from urllib import request, error

api=os.environ['EMG_PARTY_API_URL'].rstrip('/')
password=os.environ['EMG_PARTY_QA_PASSWORD']
jar=CookieJar(); session=request.build_opener(request.ProxyHandler({}),request.HTTPCookieProcessor(jar))
def call(path,method='GET',body=None):
    headers={}; data=None
    if body is not None:
        data=json.dumps(body).encode(); headers['Content-Type']='application/json'; headers['X-CSRF-TOKEN']=next(c.value for c in jar if c.name=='emg_csrf')
    with session.open(request.Request(api+path,data,headers,method=method),timeout=60) as r:
        raw=r.read(); return json.loads(raw) if raw else None
call('/account/csrf'); call('/account/login','POST',{'email':'pro071b@example.test','password':password})
suffix=str(time.time_ns())
project=call('/projects','POST',{'name':'XLSX QA '+suffix,'code':'X'+suffix,'officeSharePercentage':0,'projectType':'Structural','clientName':'QA'})['id']
supplier=call('/suppliers','POST',{'name':'XLSX Supplier '+suffix})['id']
supply=call(f'/suppliers/{supplier}/supplies','POST',{'projectId':project,'supplyType':'خامات','itemName':'XLSX','unit':'unit','quantity':1,'unitPrice':1000})['id']
with session.open(request.Request(api+f'/suppliers/{supplier}/projects/{project}/account.xlsx?currency=EGP'),timeout=60) as r:
    assert r.status==200 and r.headers.get_content_type()=='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'; blob=r.read()
with zipfile.ZipFile(io.BytesIO(blob)) as book:
    names=set(book.namelist()); assert 'xl/worksheets/sheet1.xml' in names and not any('externalLinks' in n for n in names)
    xml=book.read('xl/worksheets/sheet1.xml'); assert b'<f' not in xml
    cells={c.attrib.get('r'):c.findtext('{*}v') for c in ET.fromstring(xml).findall('.//{*}c')}
    assert cells.get('B7')=='1000', cells
print('supplier XLSX B7 numeric 1000, no formulas/external links PASS')
try:
    session.open(request.Request(api+f'/suppliers/{supplier}/projects/{project+999999}/account.xlsx'),timeout=60)
    raise AssertionError('unauthorized project export exposed')
except error.HTTPError as exc: assert exc.code==404, exc.code
print('supplier XLSX unauthorized project 404 PASS')
contractor=call('/contractors','POST',{'name':'XLSX Contractor '+suffix})['id']
call('/site-movements','POST',{'projectId':project,'contractorId':contractor,'currency':'EGP','movementType':'مصروفات','description':'XLSX','expenseCategory':'تشغيل','unit':'unit','quantity':1,'unitPrice':2000,'isPaid':False})
with session.open(request.Request(api+f'/contractors/{contractor}/projects/{project}/account.xlsx?currency=EGP'),timeout=60) as r:
    assert r.status==200 and r.headers.get_content_type()=='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet'; contractor_blob=r.read()
with zipfile.ZipFile(io.BytesIO(contractor_blob)) as book:
    assert b'<f' not in book.read('xl/worksheets/sheet1.xml')
print('contractor XLSX authenticated export PASS')
