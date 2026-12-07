import json, os, time
from decimal import Decimal
from http.cookiejar import CookieJar
from urllib import error, request
from urllib.parse import quote

api = os.environ["EMG_CONTRACTOR_API_URL"].rstrip("/")
suffix = str(int(time.time()))
jar = CookieJar()
session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar))

def call(path, method="GET", payload=None):
    headers, body = {}, None
    if payload is not None:
        body = json.dumps(payload).encode(); headers["Content-Type"] = "application/json"
        csrf = next((c.value for c in jar if c.name == "emg_csrf"), None)
        if csrf: headers["X-CSRF-TOKEN"] = csrf
    try:
        with session.open(request.Request(api + quote(path, safe="/?=&-"), body, headers, method=method), timeout=30) as response:
            raw = response.read(); return json.loads(raw) if raw else None
    except error.HTTPError as exc:
        raise AssertionError(f"{method} {path} -> HTTP {exc.code}: {exc.read().decode(errors='replace')}") from exc

def account(project):
    row = call(f"/final-accounts/projects/{project}")
    return tuple(Decimal(str(row[key])) for key in ("totalWorks", "recognizedOwnerFunding", "officeCashBalance"))

def contractor_balance(contractor_id, project):
    rows = call("/contractors")
    contractor = next(row for row in rows if row["id"] == contractor_id)
    balance = next(row for row in contractor["accountBalances"] if row["projectId"] == project and row["currency"] == "EGP")
    return Decimal(str(balance["outstanding"]))

def assert_account(project, expected, label):
    actual = account(project); assert actual == tuple(map(Decimal, expected)), f"{label}: {actual} != {expected}"; print(label, actual)
    if os.environ.get("EMG_PARTY_ACCOUNT_ACCEPTANCE") == "true":
        summary = call(f"/contractors/{contractor}/account?projectId={project}")["summary"][0]
        liability = {"contractor initial":60000,"statement deduction":40000,"actual work corrected":40000,"contractor cancelled":0,"contractor credit applied":5000}[label]
        assert summary["outstandingLiability"] == liability, (label, summary)
        assert summary["availableCredit"] == (25000 if label == "contractor cancelled" else 0), (label, summary)
        assert summary["obligations"] == expected[0] - (20000 if label == "statement deduction" else 0), (label, summary)
        print("contractor account reconciliation", label, summary)
        if os.environ.get("EMG_PARTY_PROJECT_ACCEPTANCE") == "true":
            detail = call(f"/contractors/{contractor}/projects/{project}/account")
            assert detail["current"][0] == summary
            assert detail["cash"][0]["netCashPaid"] == 200000-expected[2], detail
            if label != "contractor initial":
                assert detail["completeness"] == "incomplete_history" and detail["period"][0]["closingBalance"] is None
            if label == "statement deduction":
                assert sum(r["obligationEffect"] for r in detail["items"] if r["sourceType"] == "site-movement") == 100000
                assert sum(r["obligationEffect"] for r in detail["items"] if r["category"] == "deductions") == -20000
            print("contractor C2 current/cash/history",label,detail["cash"],detail["completeness"])

session.open(api + "/account/csrf", timeout=30).close()
email = os.environ["Security__BootstrapAdmin__Email"]
password = os.environ["Security__BootstrapAdmin__Password"]
call("/account/login", "POST", {"email": email, "password": password})
changed = password + "R1!"
call("/account/change-password", "POST", {"currentPassword": password, "newPassword": changed})
call("/account/login", "POST", {"email": email, "password": changed})
project = call("/projects", "POST", {"name": f"PRO-04A contractor lifecycle {suffix}", "code": f"PRO04AC-{suffix}", "officeSharePercentage": 5, "projectType": "Structural", "clientName": "QA"})["id"]
call("/advances", "POST", {"projectId": project, "amount": "200000.00", "currency": "EGP", "reference": f"PRO04AC-O-{suffix}"})
contractor = call("/contractors", "POST", {"name": f"PRO-04A contractor {suffix}"})["id"]
contract = call(f"/contractors/{contractor}/contracts", "POST", {"projectId": project, "contractNumber": f"C-{suffix}", "currency": "EGP"})["id"]
item = call(f"/contractors/contracts/{contract}/items", "POST", {"description": "QA installation", "unit": "m", "approvedQuantity": 1, "unitRate": 100000})["id"]
work = call("/site-movements", "POST", {"projectId": project, "contractorId": contractor, "currency": "EGP", "movementType": "مصروفات", "description": "QA installation", "expenseCategory": "تشغيل", "unit": "m", "quantity": 1, "unitPrice": 100000, "isPaid": False})["id"]
assert any(x["sourceEntityId"] == work and not x["alreadyUsed"] for x in call(f"/contractors/contracts/{contract}/eligible-work"))
line = {"contractItemId": item, "sourceEntityType": "site-movement", "sourceEntityId": work, "quantity": 1, "unitRate": 100000, "sourceReference": f"C-W-{suffix}"}
statement = call("/contractors/statements", "POST", {"projectId": project, "contractorId": contractor, "contractId": contract, "periodFrom": "2026-12-01", "periodTo": "2026-12-31", "currency": "EGP", "lines": [line]})
sid = statement["id"]
call(f"/contractors/{contractor}/payments", "POST", {"projectId": project, "contractorStatementId": sid, "amount": 40000, "currency": "EGP", "paymentSource": "مكتب", "reference": f"C-P-{suffix}"})
assert_account(project, (100000, 200000, 160000), "contractor initial")
assert contractor_balance(contractor, project) == Decimal("60000")
preview = call(f"/transactions/contractor-statement/{sid}/impact-preview", "POST", {"values": {"DeductionsAmount": 20000}, "reason": "contractor correction preview"})
assert Decimal(str(preview["existingPayments"])) == Decimal("40000")
call(f"/transactions/contractor-statement/{sid}", "PUT", {"values": {"DeductionsAmount": 20000}, "reason": "contractor correction", "previewStateVersion": preview["stateVersion"]})
assert_account(project, (100000, 200000, 160000), "statement deduction")
assert contractor_balance(contractor, project) == Decimal("40000")
preview = call(f"/transactions/contractor-statement/{sid}/impact-preview", "POST", {"values": {"DeductionsAmount": 0}, "reason": "restore statement deduction"})
call(f"/transactions/contractor-statement/{sid}", "PUT", {"values": {"DeductionsAmount": 0}, "reason": "restore statement deduction", "previewStateVersion": preview["stateVersion"]})
work_preview = call(f"/transactions/site-movement/{work}/impact-preview", "POST", {"values": {"TotalAmount": 80000}, "reason": "actual work correction"})
call(f"/transactions/site-movement/{work}", "PUT", {"values": {"TotalAmount": 80000}, "reason": "actual work correction", "previewStateVersion": work_preview["stateVersion"]})
assert_account(project, (80000, 200000, 160000), "actual work corrected")
assert contractor_balance(contractor, project) == Decimal("40000")
cancel_preview = call(f"/transactions/contractor-statement/{sid}/impact-preview", "POST", {"values": {}, "reason": "contractor cancellation preview"})
cancel = call(f"/transactions/contractor-statement/{sid}/cancel-with-resolution", "POST", {"reason": "contractor mixed cancellation", "previewStateVersion": cancel_preview["stateVersion"], "cancelUnderlyingWork": True, "resolutions": [{"resolutionType": "refund", "amount": 15000, "currency": "EGP", "reason": "returned to office"}, {"resolutionType": "credit", "amount": 25000, "currency": "EGP", "reason": "contractor credit"}]})
assert_account(project, (0, 200000, 175000), "contractor cancelled")
assert Decimal(str(cancel["contractorCredit"])) == Decimal("25000")
credit_id = cancel["creditResolutionId"]
contract2 = call(f"/contractors/{contractor}/contracts", "POST", {"projectId": project, "contractNumber": f"C2-{suffix}", "currency": "EGP"})["id"]
item2 = call(f"/contractors/contracts/{contract2}/items", "POST", {"description": "QA replacement", "unit": "m", "approvedQuantity": 1, "unitRate": 30000})["id"]
work2 = call("/site-movements", "POST", {"projectId": project, "contractorId": contractor, "currency": "EGP", "movementType": "مصروفات", "description": "QA replacement", "expenseCategory": "تشغيل", "unit": "m", "quantity": 1, "unitPrice": 30000, "isPaid": False})["id"]
statement2 = call("/contractors/statements", "POST", {"projectId": project, "contractorId": contractor, "contractId": contract2, "periodFrom": "2026-12-01", "periodTo": "2026-12-31", "currency": "EGP", "lines": [{"contractItemId": item2, "sourceEntityType": "site-movement", "sourceEntityId": work2, "quantity": 1, "unitRate": 30000, "sourceReference": f"C-W2-{suffix}"}]})
if os.environ.get("EMG_PARTY_ACCOUNT_ACCEPTANCE") == "true":
    simultaneous = call(f"/contractors/{contractor}/account?projectId={project}")["summary"][0]
    assert (simultaneous["outstandingLiability"], simultaneous["availableCredit"]) == (30000,25000), simultaneous
    print("contractor simultaneous liability/credit", 30000, 25000)
    if os.environ.get("EMG_PARTY_PROJECT_ACCEPTANCE") == "true":
        assert call(f"/contractors/{contractor}/projects/{project}/account")["current"][0] == simultaneous
call(f"/transactions/resolutions/{credit_id}/consume", "POST", {"amount": 25000, "reason": "apply contractor credit", "targetEntityType": "contractor-statement", "targetEntityId": statement2["id"]})
assert_account(project, (30000, 200000, 175000), "contractor credit applied")
assert contractor_balance(contractor, project) == Decimal("5000")
print("PRO-04A contractor PostgreSQL/API acceptance: PASS")
