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
pending=call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries','POST',{'quantity':200,'unitPrice':1000,'amount':200000,'reference':'D200000'+suffix})
assert pending['remainingFundedAmount']==1000000 and pending['pendingAllocatedAmount']==200000 and pending['availableFundedAmount']==800000
assert pending['deliveries'][0]['status']=='للمراجعة'
# The creator has the create grant but must not approve their own receipt.
assert call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{pending["deliveries"][0]["id"]}/approve','POST',{'notes':'self approval must be rejected'},expected=403) is None
assert restricted_call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{pending["deliveries"][0]["id"]}/approve','POST',{'notes':'unauthorized QA attempt'},expected=403) is None
approved=approver_call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{pending["deliveries"][0]["id"]}/approve','POST',{'notes':'approved QA receipt'})
assert approved['remainingFundedAmount']==800000 and approved['pendingAllocatedAmount']==0 and approved['deliveries'][0]['status']=='مرحّل'
assert approver_call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{pending["deliveries"][0]["id"]}/approve','POST',{'notes':'duplicate approval'},expected=409) is None
pending_rejected=call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries','POST',{'quantity':500,'unitPrice':1000,'amount':500000,'reference':'D500000'+suffix})
assert pending_rejected['remainingFundedAmount']==800000 and pending_rejected['pendingAllocatedAmount']==500000
rejected=approver_call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries/{pending_rejected["deliveries"][-1]["id"]}/reject','POST',{'notes':'rejected QA receipt'})
assert rejected['remainingFundedAmount']==800000 and rejected['pendingAllocatedAmount']==0 and rejected['deliveries'][-1]['status']=='مرفوض'
account=call(f'/suppliers/{supplier}/projects/{project}/account'); assert account['current'][0]['obligations']==200000 and account['current'][0]['effectivePaid']==200000 and account['cash'][0]['actualPaid']==1000000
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
    # The QA project also has the 1,000,000 EGP office advance created above;
    # the account therefore reports 1,000,000 advance + 1,000,000 reservation.
    assert 2000000 in numeric and 200000 in numeric and 1800000 in numeric
    assert not workbook_values._external_links
print('Pending/approved/rejected monetary lifecycle and XLSX: PASS')
r=approver_call(f'/suppliers/{supplier}/reservations/{r["id"]}/refund','POST',{'amount':800000,'reason':'unused balance returned','reference':'REF'+suffix,'directOwnerRecipient':False})
assert r['remainingFundedAmount']==0
account=call(f'/suppliers/{supplier}/projects/{project}/account'); assert account['cash'][0]['actualRefunded']==800000 and account['cash'][0]['netCashPaid']==200000
print('Oracle A monetary approval/refund: PASS')
f=call(f'/suppliers/{supplier}/reservations','POST',{'projectId':project,'currency':'EGP','mode':'fixed-quantity','reservationNumber':'F'+suffix,'materialName':'QA steel','unit':'ton','fundedAmount':1000000,'reservedQuantity':25,'fixedUnitPrice':40000,'paymentSource':'مكتب'})
assert call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries','POST',{'quantity':5,'unitPrice':50000,'amount':250000,'reference':'BAD'+suffix},expected=409) is None
d=call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries','POST',{'quantity':5,'unitPrice':40000,'amount':200000,'reference':'GOOD'+suffix}); assert d['remainingFundedAmount']==1000000 and d['pendingAllocatedQuantity']==5 and d['availableQuantity']==20
ad=approver_call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries/{d["deliveries"][0]["id"]}/approve','POST',{'notes':'approved fixed QA receipt'}); assert ad['remainingFundedAmount']==800000 and ad['receivedQuantity']==5
r=approver_call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries/{d["deliveries"][0]["id"]}/reverse','POST',{'reason':'delivery reversed in QA'}); assert r['remainingFundedAmount']==1000000 and r['receivedQuantity']==0
assert approver_call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries/{d["deliveries"][0]["id"]}/reverse','POST',{'reason':'repeated reversal'},expected=409) is None
print('Fixed quantity approval, self-approval/capability and reversal: PASS')

# Serializable project locking: two independent sessions cannot over-commit a
# one-million reservation. One request may remain pending; the other must be a
# controlled conflict, never a second successful allocation.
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
pending_rows=[delivery for delivery in call(f'/suppliers/{supplier}/reservations/{c["id"]}')['deliveries'] if delivery['status']=='للمراجعة']
for delivery in pending_rows: approver_call(f'/suppliers/{supplier}/reservations/{c["id"]}/deliveries/{delivery["id"]}/reject','POST',{'notes':'concurrency cleanup'})
assert approver_call(f'/suppliers/{supplier}/reservations/{c["id"]}/refund','POST',{'amount':1000000,'reason':'concurrency cleanup','reference':'CR'+suffix,'directOwnerRecipient':False})['remainingFundedAmount']==0
print('Concurrent competing receipts and persisted pending allocation: PASS')
print('Authenticated PostgreSQL reservation approval oracle: PASS')
