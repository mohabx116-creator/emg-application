import json
import os
import time
from concurrent.futures import ThreadPoolExecutor
from decimal import Decimal
from http.cookiejar import CookieJar
from urllib import error, request
from urllib.parse import quote
from zipfile import ZipFile
from io import BytesIO
from xml.etree import ElementTree

api = os.environ["EMG_SUPPLIER_API_URL"].rstrip("/")
run_id = str(int(time.time()))
jar = CookieJar()
session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar))

def call(path, method="GET", payload=None):
    headers, body = {}, None
    if payload is not None:
        body = json.dumps(payload).encode()
        headers["Content-Type"] = "application/json"
        csrf = next((c.value for c in jar if c.name == "emg_csrf"), None)
        if csrf: headers["X-CSRF-TOKEN"] = csrf
    try:
        with session.open(request.Request(api + quote(path, safe="/?=&-"), body, headers, method=method), timeout=30) as response:
            raw = response.read()
            return json.loads(raw) if raw else None
    except error.HTTPError as exc:
        raise AssertionError(f"{method} {path} -> HTTP {exc.code}: {exc.read().decode(errors='replace')}") from exc

def account(project):
    result = call(f"/final-accounts/projects/{project}")
    return tuple(Decimal(str(result[key])) for key in ("totalWorks", "recognizedOwnerFunding", "officeCashBalance", "supplierOutstanding"))

def assert_account(project, expected, label):
    actual = account(project)
    assert actual == tuple(map(Decimal, expected)), f"{label}: {actual} != {expected}"
    print(label, actual)
    if os.environ.get("EMG_PARTY_ACCOUNT_ACCEPTANCE") == "true":
        summary = call(f"/suppliers/{supplier}/account?projectId={project}")["summary"][0]
        expected_credit = 25000 if label == "cancelled" else 0
        assert summary["outstandingLiability"] == expected[3], (label, summary)
        assert summary["availableCredit"] == expected_credit, (label, summary)
        assert summary["obligations"] == expected[0], (label, summary)
        print("supplier account reconciliation", label, summary)
        if os.environ.get("EMG_PARTY_PROJECT_ACCEPTANCE") == "true":
            detail = call(f"/suppliers/{supplier}/projects/{project}/account")
            assert detail["current"][0] == summary
            assert detail["cash"][0]["netCashPaid"] == 200000-expected[2], detail
            if label != "initial":
                assert detail["completeness"] == "incomplete_history" and detail["period"][0]["closingBalance"] is None
            print("supplier C2 current/cash/history",label,detail["cash"],detail["completeness"])

def attempt(fn):
    try:
        return fn()
    except AssertionError as exc:
        return exc

session.open(api + "/account/csrf", timeout=30).close()
email = os.environ["Security__BootstrapAdmin__Email"]
password = os.environ["Security__BootstrapAdmin__Password"]
call("/account/login", "POST", {"email": email, "password": password})
changed = password + "R1!"
call("/account/change-password", "POST", {"currentPassword": password, "newPassword": changed})
call("/account/login", "POST", {"email": email, "password": changed})
project = call("/projects", "POST", {"name": f"PRO-04A supplier lifecycle {run_id}", "code": f"PRO04A-{run_id}", "officeSharePercentage": 5, "projectType": "Structural", "clientName": "QA"})["id"]
call("/advances", "POST", {"projectId": project, "amount": "200000.00", "currency": "EGP", "reference": f"PRO04A-OFFICE-{run_id}"})
supplier = call("/suppliers", "POST", {"name": f"PRO-04A supplier {run_id}"})["id"]
supply = call(f"/suppliers/{supplier}/supplies", "POST", {"projectId": project, "itemName": "QA material", "supplyType": "خامات", "unit": "طن", "quantity": 1, "unitPrice": 100000, "invoiceNumber": f"PRO04A-1-{run_id}"})["id"]
call(f"/suppliers/{supplier}/payments", "POST", {"projectId": project, "supplyId": supply, "amount": 40000, "currency": "EGP", "paymentSource": "مكتب", "reference": f"PRO04A-P1-{run_id}"})
assert_account(project, (100000, 200000, 160000, 60000), "initial")
preview = call(f"/transactions/supplier-supply/{supply}/impact-preview", "POST", {"values": {"TotalAmount": 80000}, "reason": "PRO-04A correction preview"})
assert Decimal(str(preview["existingPayments"])) == Decimal("40000")
assert Decimal(str(preview["remainingLiability"])) == Decimal("40000")
call(f"/transactions/supplier-supply/{supply}", "PUT", {"values": {"TotalAmount": 80000}, "reason": "PRO-04A correction", "previewStateVersion": preview["stateVersion"]})
assert_account(project, (80000, 200000, 160000, 40000), "corrected")
cancel_preview = call(f"/transactions/supplier-supply/{supply}/impact-preview", "POST", {"values": {}, "reason": "PRO-04A cancellation preview"})
cancel_payload = {"reason": "PRO-04A mixed cancellation", "previewStateVersion": cancel_preview["stateVersion"], "resolutions": [
    {"resolutionType": "refund", "amount": 15000, "currency": "EGP", "reason": "returned to office"},
    {"resolutionType": "credit", "amount": 25000, "currency": "EGP", "reason": "supplier credit"}]}
with ThreadPoolExecutor(max_workers=2) as pool:
    cancel_results = list(pool.map(lambda _: attempt(lambda: call(f"/transactions/supplier-supply/{supply}/cancel-with-resolution", "POST", cancel_payload)), range(2)))
cancel = next((item for item in cancel_results if isinstance(item, dict)), None)
assert cancel is not None, "concurrent cancellation did not produce a successful result"
assert_account(project, (0, 200000, 175000, 0), "cancelled")
assert Decimal(str(cancel["supplierCredit"])) == Decimal("25000")
credit_id = cancel["creditResolutionId"]
assert credit_id
target = call(f"/suppliers/{supplier}/supplies", "POST", {"projectId": project, "itemName": "QA replacement", "supplyType": "خامات", "unit": "طن", "quantity": 1, "unitPrice": 30000, "invoiceNumber": f"PRO04A-2-{run_id}"})["id"]
credit_payload = {"amount": 25000, "reason": "PRO-04A apply supplier credit", "targetEntityType": "supplier-supply", "targetEntityId": target}
if os.environ.get("EMG_PARTY_ACCOUNT_ACCEPTANCE") == "true":
    simultaneous = call(f"/suppliers/{supplier}/account?projectId={project}")["summary"][0]
    assert (simultaneous["outstandingLiability"], simultaneous["availableCredit"]) == (30000,25000), simultaneous
    print("supplier simultaneous liability/credit", 30000, 25000)
    if os.environ.get("EMG_PARTY_PROJECT_ACCEPTANCE") == "true":
        assert call(f"/suppliers/{supplier}/projects/{project}/account")["current"][0] == simultaneous
with ThreadPoolExecutor(max_workers=2) as pool:
    credit_results = list(pool.map(lambda _: attempt(lambda: call(f"/transactions/resolutions/{credit_id}/consume", "POST", credit_payload)), range(2)))
assert sum(isinstance(item, dict) for item in credit_results) == 1, "concurrent credit consumption was not serialized"
assert_account(project, (30000, 200000, 175000, 5000), "credit-applied")
with session.open(api + f"/reports/projects/{project}.xlsx", timeout=30) as response, ZipFile(BytesIO(response.read())) as book:
    root = ElementTree.fromstring(book.read("xl/worksheets/sheet6.xml"))
    cells = {c.get("r"): Decimal(c.findtext("{*}v")) for c in root.findall(".//{*}c") if c.get("t") in (None, "n") and c.findtext("{*}v")}
    assert (cells["K9"], cells["K10"]) == (Decimal("30000"), Decimal("200000"))
print("PRO-04A supplier PostgreSQL/API/XLSX acceptance: PASS")
