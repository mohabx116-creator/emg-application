"""PRO-07.1-D2 disposable PostgreSQL/authenticated reservation oracle."""
import json, os, time, zipfile, io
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
call('/account/csrf'); call('/account/login','POST',{'email':email,'password':password})
try: call('/account/change-password','POST',{'currentPassword':password,'newPassword':password+'R1!'})
except Exception: pass
call('/account/login','POST',{'email':email,'password':password+'R1!'})
suffix=str(time.time_ns()); supplier=call('/suppliers','POST',{'name':'Reservation QA '+suffix})['id']
project=call('/projects','POST',{'name':'Reservation QA '+suffix,'code':'R'+suffix,'officeSharePercentage':0,'projectType':'Structural','clientName':'QA'})['id']
call('/advances','POST',{'projectId':project,'amount':1000000,'currency':'EGP','reference':'RF'+suffix})
r=call(f'/suppliers/{supplier}/reservations','POST',{'projectId':project,'currency':'EGP','mode':'monetary','reservationNumber':'M'+suffix,'materialName':'QA sand','unit':'ton','fundedAmount':1000000,'paymentSource':'مكتب'})
assert r['remainingFundedAmount']==1000000
for amount,remaining in ((200000,800000),(500000,300000)):
    r=call(f'/suppliers/{supplier}/reservations/{r["id"]}/deliveries','POST',{'quantity':amount/1000,'unitPrice':1000,'amount':amount,'reference':'D'+str(amount)+suffix})
    assert r['remainingFundedAmount']==remaining
account=call(f'/suppliers/{supplier}/projects/{project}/account'); assert account['current'][0]['obligations']==700000 and account['current'][0]['effectivePaid']==700000 and account['cash'][0]['actualPaid']==1000000
with session.open(request.Request(api+f'/suppliers/{supplier}/projects/{project}/account.xlsx')) as response:
    workbook=zipfile.ZipFile(io.BytesIO(response.read())); xml=''.join(workbook.read(n).decode('utf-8','ignore') for n in workbook.namelist() if n.startswith('xl/'))
    assert 'تمويل الحجز المقيد' in xml and 'الرصيد المقيد المتبقي' in xml and 'supplier-reservation' in xml
print('Supplier project XLSX reservation fields/cells: PASS')
print('Oracle A monetary funding/delivery: PASS')
r=call(f'/suppliers/{supplier}/reservations/{r["id"]}/refund','POST',{'amount':300000,'reason':'unused balance returned','reference':'REF'+suffix,'directOwnerRecipient':False})
assert r['remainingFundedAmount']==0
account=call(f'/suppliers/{supplier}/projects/{project}/account'); assert account['cash'][0]['actualRefunded']==300000 and account['cash'][0]['netCashPaid']==700000
print('Oracle C unused refund: PASS')
f=call(f'/suppliers/{supplier}/reservations','POST',{'projectId':project,'currency':'EGP','mode':'fixed-quantity','reservationNumber':'F'+suffix,'materialName':'QA steel','unit':'ton','fundedAmount':1000000,'reservedQuantity':25,'fixedUnitPrice':40000,'paymentSource':'مكتب'})
assert call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries','POST',{'quantity':5,'unitPrice':50000,'amount':250000,'reference':'BAD'+suffix},expected=409) is None
d=call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries','POST',{'quantity':5,'unitPrice':40000,'amount':200000,'reference':'GOOD'+suffix}); assert d['remainingFundedAmount']==800000 and d['receivedQuantity']==5
r=call(f'/suppliers/{supplier}/reservations/{f["id"]}/deliveries/{d["deliveries"][0]["id"]}/reverse','POST',{'reason':'delivery reversed in QA'}); assert r['remainingFundedAmount']==1000000 and r['receivedQuantity']==0
print('Oracle B fixed price and Oracle D delivery reversal: PASS')
print('Authenticated PostgreSQL reservation oracle: PASS')
