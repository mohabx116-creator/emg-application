"""PRO-07.1-D2 disposable PostgreSQL/authenticated reservation oracle."""
import json, os, time, zipfile, io
from concurrent.futures import ThreadPoolExecutor
import xml.etree.ElementTree as ET
from urllib import request, error
from http.cookiejar import CookieJar

api=os.environ["EMG_RESERVATION_API_URL"].rstrip("/"); password=os.environ["EMG_RESERVATION_QA_PASSWORD"]; email=os.environ.get("EMG_RESERVATION_QA_EMAIL","pro071d@example.test")
jar=CookieJar(); session=request.build_opener(request.ProxyHandler({}),request.HTTPCookieProcessor(jar))
def call(path,method="GET",body=None,expected=None):
    headers={}
    if method!="GET": headers["X-CSRF-TOKEN"]=next(c.value for c in jar if c.name=="emg_csrf")
    if body is not None: headers["Content-Type"]="application/json"
    try:
        with session.open(request.Request(api+path,None if body is None else json.dumps(body).encode(),headers,method=method),timeout=60) as r:
            raw=r.read(); value=json.loads(raw) if raw else None
            if expected and r.status!=expected: raise AssertionError(r.status)
            return value
    except error.HTTPError as exc:
        if expected and exc.code==expected: return None
        raise
call('/account/csrf'); active_password=password
try: call('/account/login','POST',{'email':email,'password':active_password})
except error.HTTPError as exc:
    if exc.code != 401: raise
    active_password=password+'R1!'; call('/account/login','POST',{'email':email,'password':active_password})
if active_password == password:
    call('/account/change-password','POST',{'currentPassword':password,'newPassword':password+'R1!'})
    time.sleep(2); call('/account/login','POST',{'email':email,'password':password+'R1!'})
suffix=str(time.time_ns()); supplier=call('/suppliers','POST',{'name':'Reservation QA '+suffix})['id']
project=call('/projects','POST',{'name':'Reservation QA '+suffix,'code':'R'+suffix,'officeSharePercentage':0,'projectType':'Structural','clientName':'QA'})['id']
call('/advances','POST',{'projectId':project,'amount':1000000,'currency':'EGP','reference':'RF'+suffix})
# Provision all QA identities through the supported administrator API. These
# accounts exist only in the disposable database and use generated passwords.
creator_password='Creator-'+suffix+'-A1!'; approver_password='Approver-'+suffix+'-A1!'; restricted_password='Restricted-'+suffix+'-A1!'
creator=call('/users','POST',{'userName':'reservation-creator-'+suffix,'email':'reservation-creator-'+suffix+'@example.test','displayName':'Reservation QA Creator','password':creator_password,'role':'engineer'})
approver_user=call('/users','POST',{'userName':'reservation-approver-'+suffix,'email':'reservation-approver-'+suffix+'@example.test','displayName':'Reservation QA Approver','password':approver_password,'role':'accountant'})
restricted=call('/users','POST',{'userName':'reservation-restricted-'+suffix,'email':'reservation-restricted-'+suffix+'@example.test','displayName':'Reservation QA Restricted','password':restricted_password,'role':'user'})
for qa_user in (creator, approver_user, restricted):
    call(f'/users/{qa_user["id"]}/projects/{project}','POST')
def login_as(user_email, user_password):
    qa_jar=CookieJar(); qa_session=request.build_opener(request.ProxyHandler({}),request.HTTPCookieProcessor(qa_jar))
    def qa_call(path,method='GET',body=None,expected=None):
        headers={}
        if method!='GET': headers['X-CSRF-TOKEN']=next(c.value for c in qa_jar if c.name=='emg_csrf')
        if body is not None: headers['Content-Type']='application/json'
        try:
            with qa_session.open(request.Request(api+path,None if body is None else json.dumps(body).encode(),headers,method=method),timeout=60) as resp:
                raw=resp.read(); value=json.loads(raw) if raw else None
                if expected and resp.status!=expected: raise AssertionError(resp.status)
                return value
        except error.HTTPError as exc:
            if expected and exc.code==expected: return None
            raise
    qa_session.open(request.Request(api+'/account/csrf'),timeout=60).read()
    qa_call('/account/login','POST',{'email':user_email,'password':user_password})
    rotated=user_password+'R1!'
    try: qa_call('/account/change-password','POST',{'currentPassword':user_password,'newPassword':rotated})
    except Exception: rotated=user_password
    time.sleep(2)
    qa_call('/account/login','POST',{'email':user_email,'password':rotated})
    return qa_session, qa_jar, qa_call
creator_session, creator_jar, creator_call = login_as(creator['email'], creator_password)
approver_session, approver_jar, approver_call = login_as(approver_user['email'], approver_password)
restricted_session, restricted_jar, restricted_call = login_as(restricted['email'], restricted_password)
session=creator_session; jar=creator_jar
r=call(f'/suppliers/{supplier}/reservations','POST',{'projectId':project,'currency':'EGP','mode':'monetary','reservationNumber':'M'+suffix,'materialName':'QA sand','unit':'ton','fundedAmount':1000000,'paymentSource':'مكتب'})
assert r['remainingFundedAmount']==1000000
posted=call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries','POST',{'quantity':200,'unitPrice':1000,'amount':200000,'reference':'D200000'+suffix})
assert posted['remainingFundedAmount']==800000 and posted['pendingAllocatedAmount']==0
assert posted['deliveries'][0]['status']=='مرحّل'
# Approval, rejection, and review-queue are obsolete routes; delivery is posted by the scoped creator.
assert call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{posted["deliveries"][0]["id"]}/approve','POST',{'notes':'obsolete'},expected=404) is None
assert call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{posted["deliveries"][0]["id"]}/reject','POST',{'notes':'obsolete'},expected=404) is None
assert call('/workflow/review-queue','GET',expected=404) is None
# Generic workflow and financial-resolution endpoints must not mutate reservation-linked supplies.
res_supply_id=posted['deliveries'][0]['supplierSupplyId']
assert approver_call(f'/workflow/supplier-supply/{res_supply_id}/%D8%A5%D9%84%D8%BA%D8%A7%D8%A1','POST',{'notes':'bypass'},expected=403) is None
assert approver_call(f'/transactions/supplier-supply/{res_supply_id}/cancel-with-resolution','POST',{'reason':'bypass','resolutions':[{'resolutionType':'refund','amount':200000,'currency':'EGP','reason':'bypass'}]},expected=422) is None
assert restricted_call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries','POST',{'quantity':500,'unitPrice':1000,'amount':500000,'reference':'UNAUTH'+suffix},expected=403) is None
posted_two=call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries','POST',{'quantity':500,'unitPrice':1000,'amount':500000,'reference':'D500000'+suffix})
assert posted_two['remainingFundedAmount']==300000 and posted_two['pendingAllocatedAmount']==0 and posted_two['deliveries'][-1]['status']=='مرحّل'
account=call(f'/suppliers/{supplier}/projects/{project}/account')
assert account['current'][0]['obligations']==700000 and account['current'][0]['effectivePaid']==700000 and account['cash'][0]['actualPaid']==1000000
with session.open(request.Request(api+f'/suppliers/{supplier}/projects/{project}/account.xlsx')) as response:
    xlsx_bytes=response.read(); workbook=zipfile.ZipFile(io.BytesIO(xlsx_bytes)); xml=''.join(workbook.read(n).decode('utf-8','ignore') for n in workbook.namelist() if n.startswith('xl/'))
    assert 'تمويل الحجز المقيد' in xml and 'الرصيد المقيد المتبقي' in xml and 'supplier-reservation' in xml
    # Validate stored numeric cells, not only worksheet labels/XML presence.
    import openpyxl
    workbook_values=openpyxl.load_workbook(io.BytesIO(xlsx_bytes), data_only=False, read_only=True)
    numeric={cell.value for sheet in workbook_values.worksheets for row in sheet.iter_rows() for cell in row if isinstance(cell.value,(int,float))}
    for sheet in workbook_values.worksheets:
        for row in sheet.iter_rows():
            if any(label in str(cell.value) for cell in row for label in ('تمويل الحجز المقيد','المستهلك من الحجز','الرصيد المقيد المتبقي')):
                print('XLSX reservation row:', [cell.value for cell in row])
    print('XLSX numeric values:', sorted(value for value in numeric if abs(value) >= 100000)[:20])
    # Ordinary project office advance (1,000,000 EGP) is independent and must NOT be added
    # to restricted supplier reservation funding: funded = 1,000,000, consumed = 700,000, remaining = 300,000.
    assert 1000000 in numeric and 700000 in numeric and 300000 in numeric
    assert 2000000 not in numeric and 1300000 not in numeric
    assert not workbook_values._external_links
advances_list=call(f'/advances?projectId={project}')
assert any(a['amount']==1000000 and a['currency']=='EGP' and a['status']=='مرحّل' for a in advances_list)
print('Direct-posting monetary lifecycle and XLSX: PASS')
r=approver_call(f'/suppliers/{supplier}/reservations/{r["id"]}/refund','POST',{'amount':300000,'reason':'unused balance returned','reference':'REF'+suffix,'directOwnerRecipient':False})
assert r['remainingFundedAmount']==0
account=call(f'/suppliers/{supplier}/projects/{project}/account'); assert account['cash'][0]['actualRefunded']==300000 and account['cash'][0]['netCashPaid']==700000
print('Oracle A monetary direct-posting/refund: PASS')
f=call(f'/suppliers/{supplier}/reservations','POST',{'projectId':project,'currency':'EGP','mode':'fixed-quantity','reservationNumber':'F'+suffix,'materialName':'QA steel','unit':'ton','fundedAmount':1000000,'reservedQuantity':25,'fixedUnitPrice':40000,'paymentSource':'مكتب'})
assert call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries','POST',{'quantity':5,'unitPrice':50000,'amount':250000,'reference':'BAD'+suffix},expected=409) is None
d=call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries','POST',{'quantity':5,'unitPrice':40000,'amount':200000,'reference':'GOOD'+suffix}); assert d['remainingFundedAmount']==800000 and d['receivedQuantity']==5
r=approver_call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries/{d["deliveries"][0]["id"]}/reverse','POST',{'reason':'delivery reversed in QA'}); assert r['remainingFundedAmount']==1000000 and r['receivedQuantity']==0
assert approver_call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries/{d["deliveries"][0]["id"]}/reverse','POST',{'reason':'repeated reversal'},expected=409) is None
print('Fixed quantity direct posting, scoped capability and reversal: PASS')

# Serializable project locking: two independent sessions cannot over-commit a
# one-million reservation. Exactly one delivery posts; the other must be a
# controlled conflict, never a second successful consumption.
c=call(f'/suppliers/{supplier}/reservations','POST',{'projectId':project,'currency':'EGP','mode':'monetary','reservationNumber':'C'+suffix,'materialName':'QA cement','unit':'ton','fundedAmount':1000000,'paymentSource':'مكتب'})
def compete(fn, reference):
    try:
        value=fn(f'/suppliers/{supplier}/reservations/{c["id"]}/deliveries','POST',{'quantity':600,'unitPrice':1000,'amount':600000,'reference':reference})
        return ('ok', value)
    except error.HTTPError as exc:
        return ('error', exc.code)
with ThreadPoolExecutor(max_workers=2) as pool:
    outcomes=list(pool.map(lambda item: compete(item[0], item[1]), [(creator_call,'C1'+suffix),(approver_call,'C2'+suffix)]))
assert sum(1 for outcome,_ in outcomes if outcome=='ok') == 1 and sum(1 for outcome,value in outcomes if outcome=='error' and value in (409,422)) == 1
posted_rows=[delivery for delivery in call(f'/suppliers/{supplier}/reservations/{c["id"]}')['deliveries'] if delivery['status']=='مرحّل']
assert len(posted_rows)==1
for delivery in posted_rows: approver_call(f'/suppliers/{supplier}/reservations/{c["id"]}/deliveries/{delivery["id"]}/reverse','POST',{'reason':'concurrency cleanup'})
assert approver_call(f'/suppliers/{supplier}/reservations/{c["id"]}/refund','POST',{'amount':1000000,'reason':'concurrency cleanup','reference':'CR'+suffix,'directOwnerRecipient':False})['remainingFundedAmount']==0
print('Concurrent competing receipts and direct consumption lock: PASS')
print('Authenticated PostgreSQL direct-posting reservation oracle: PASS')
