import concurrent.futures
import http.cookiejar
import json
import os
import sys
import traceback
import urllib.error
import urllib.parse
import urllib.request
from decimal import Decimal
from io import BytesIO

import openpyxl

sys.stdout.reconfigure(encoding="utf-8")

BASE = os.environ.get("EMG_API_BASE", "http://localhost:55985")
ADMIN_EMAIL = os.environ.get("EMG_ADMIN_EMAIL", "admin@emg.local")
ADMIN_PASS = os.environ.get("EMG_ADMIN_PASSWORD", "Phase3CiAdmin!2026")
ENG_EMAIL = os.environ.get("EMG_ENG_EMAIL", "p3eng@emg.local")
ENG_PASS = os.environ.get("EMG_ENG_PASSWORD", "Phase3CiEng!2026")
EVIDENCE_PATH = os.environ.get("EMG_ACCEPTANCE_EVIDENCE_PATH", "/tmp/phase03-acceptance-evidence.txt")

EVIDENCE_LINES = []


def log_line(msg):
    EVIDENCE_LINES.append(msg)
    print(msg, flush=True)


def flush_evidence():
    if not EVIDENCE_PATH:
        return
    try:
        os.makedirs(os.path.dirname(EVIDENCE_PATH) or ".", exist_ok=True)
        with open(EVIDENCE_PATH, "w", encoding="utf-8") as f:
            f.write("\n".join(EVIDENCE_LINES) + "\n")
    except Exception as exc:
        print(f"WARN: Failed writing evidence file {EVIDENCE_PATH}: {exc}", flush=True)


def make_client(email, password):
    """Create an isolated authenticated HTTP session honoring EMG's double-submit emg_csrf cookie contract."""
    cj = http.cookiejar.CookieJar()
    opener = urllib.request.build_opener(
        urllib.request.ProxyHandler({}), urllib.request.HTTPCookieProcessor(cj)
    )

    def get_csrf_cookie():
        for cookie in cj:
            if cookie.name == "emg_csrf" and cookie.value:
                return urllib.parse.unquote(cookie.value)
        return ""

    def req(method, path, body=None, headers=None, raw=False, allow_err=False):
        hdrs = {"User-Agent": "Mozilla/5.0", "Origin": BASE, "Referer": BASE + "/"}
        if method.upper() not in ("GET", "HEAD", "OPTIONS"):
            csrf_token = get_csrf_cookie()
            if csrf_token:
                hdrs["X-CSRF-TOKEN"] = csrf_token
        hdrs.update(headers or {})
        data = json.dumps(body).encode("utf-8") if body is not None else None
        if data is not None:
            hdrs["Content-Type"] = "application/json"
        r = urllib.request.Request(BASE + path, data=data, headers=hdrs, method=method)
        try:
            with opener.open(r, timeout=30) as resp:
                b = resp.read()
                return resp.status, (b if raw else (json.loads(b.decode("utf-8")) if b else None))
        except urllib.error.HTTPError as e:
            body_txt = e.read().decode("utf-8", errors="replace")
            if allow_err:
                return e.code, body_txt
            log_line(f"HTTP {e.code} on {method} {path}: {body_txt}")
            raise

    st_csrf1, _ = req("GET", "/api/account/csrf")
    assert st_csrf1 == 200, f"Initial /api/account/csrf failed: {st_csrf1}"
    assert get_csrf_cookie(), "Expected emg_csrf cookie after initial GET /api/account/csrf"

    st_login, _ = req("POST", "/api/account/login", {"email": email, "password": password})
    assert st_login == 200, f"Login failed for {email}: {st_login}"

    st_csrf2, _ = req("GET", "/api/account/csrf")
    assert st_csrf2 == 200, f"Post-login /api/account/csrf failed: {st_csrf2}"
    token = get_csrf_cookie()
    assert token, f"Expected non-empty emg_csrf cookie after post-login GET /api/account/csrf for {email}"
    return req, token


def d2(v):
    return Decimal(str(v)).quantize(Decimal("0.01"))


def run_acceptance():
    req, csrf = make_client(ADMIN_EMAIL, ADMIN_PASS)
    H = {"X-CSRF-TOKEN": csrf}
    log_line("PASS [1]: Authenticated to Release EMG.WebApi on PG16 (upgraded 50 -> 51) with valid emg_csrf double-submit token")

# ---------------------------------------------------------------------------
# 2. SYNTHETIC ORABY PROJECT 84 HISTORICAL PRESERVATION + LIQUIDITY FIX
# ---------------------------------------------------------------------------
_, fa84 = req("GET", "/api/final-accounts/projects/84")
_, led84 = req("GET", "/api/advances/ledger?projectId=84")
liq84 = led84["totals"][0]["liquidity"]

assert d2(fa84["totalOutgoing"]) == Decimal("528822.08"), fa84
assert d2(fa84["totalIncoming"]) == Decimal("559403.00"), fa84
assert d2(fa84["cashBalance"]) == Decimal("30580.92"), fa84
assert d2(fa84["officeSharePercentage"]) == Decimal("20.00"), fa84
assert d2(fa84["officeShareAmount"]) == Decimal("105764.42"), fa84
assert d2(fa84["supplierOutstanding"]) == Decimal("170.00"), fa84

assert d2(liq84["recognizedWorks"]) == Decimal("528822.08"), liq84
assert d2(liq84["recognizedOwnerFunding"]) == Decimal("559403.00"), liq84
assert d2(liq84["activeAllocations"]) == Decimal("527652.50"), liq84
assert d2(liq84["effectiveSettlements"]) == Decimal("527652.08"), f"Liquidity bug not fixed: {liq84}"
assert d2(liq84["actualOutgoingPayments"]) == Decimal("527652.08"), liq84
assert d2(liq84["officeCash"]) == Decimal("31750.92"), liq84
assert d2(liq84["outstandingSupplierObligations"]) == Decimal("170.00"), liq84
assert d2(liq84["outstandingContractorObligations"]) == Decimal("1000.00"), liq84
print(
    "PASS [2]: Migration 50->51 preserved synthetic Oraby P84 100% AND fixed supplier site-movement liquidity "
    "(works=528,822.08, funding=559,403.00, alloc=527,652.50, effective=527,652.08, officeCash=31,750.92, supOut=170, conOut=1,000)",
    flush=True,
)

# ---------------------------------------------------------------------------
# 3. MANDATORY 500,000 EGP 3-RECEIPT / 4-PARTY SCENARIO (PROJECT 200)
# ---------------------------------------------------------------------------
_, r1 = req("POST", "/api/advances", {"projectId": 200, "clientName": "عميل 200", "payerName": "عميل 200", "amount": 200000, "currency": "EGP", "receivingCustody": "office", "reference": "P3-R1"}, headers=H)
_, r2 = req("POST", "/api/advances", {"projectId": 200, "clientName": "عميل 200", "payerName": "عميل 200", "amount": 150000, "currency": "EGP", "receivingCustody": "office", "reference": "P3-R2"}, headers=H)
_, r3 = req("POST", "/api/advances", {"projectId": 200, "clientName": "عميل 200", "payerName": "عميل 200", "amount": 150000, "currency": "EGP", "receivingCustody": "office", "reference": "P3-R3"}, headers=H)

_, t_init = req("GET", f"/api/advances/{r1['id']}/settlement-targets")
by_desc = {t["description"]: t for t in t_init["targets"]}
t_supA = by_desc["P3-SupA-100k"]
t_supB = by_desc["P3-SupB-80k"]
t_conA = by_desc["P3-ConA-120k"]
t_conB = by_desc["P3-ConB-70k"]

# Step 1: R1 -> Sup A 30,000
st, s1 = req("POST", f"/api/advances/{r1['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supA["sourceEntityType"], "sourceEntityId": t_supA["sourceEntityId"], "amount": 30000, "reference": "CI-S1"}
]}, headers=H)
assert st == 200 and d2(s1["remainingReceiptCapacityAfter"]) == Decimal("170000.00") and d2(s1["availableCustodyCashAfter"]) == Decimal("470000.00")
assert d2(s1["items"][0]["remainingObligationAfter"]) == Decimal("70000.00")

# Duplicate reference protection (409)
st_dup, _ = req("POST", f"/api/advances/{r1['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supA["sourceEntityType"], "sourceEntityId": t_supA["sourceEntityId"], "amount": 1000, "reference": "CI-S1"}
]}, headers=H, allow_err=True)
assert st_dup == 409, f"Expected 409 on duplicate reference, got {st_dup}"

# Atomic multi-item rollback (1 valid + 1 over-settlement -> zero mutation)
st_ov, _ = req("POST", f"/api/advances/{r1['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supB["sourceEntityType"], "sourceEntityId": t_supB["sourceEntityId"], "amount": 10000, "reference": "CI-RB-1"},
    {"targetKind": "contractor", "sourceEntityType": t_conB["sourceEntityType"], "sourceEntityId": t_conB["sourceEntityId"], "amount": 99999, "reference": "CI-RB-2"},
]}, headers=H, allow_err=True)
assert st_ov == 400, f"Expected 400 on over-settlement batch, got {st_ov}"
_, t_after_rb = req("GET", f"/api/advances/{r1['id']}/settlement-targets")
assert d2(t_after_rb["remainingReceiptCapacity"]) == Decimal("170000.00")

# Step 2 & 3 (batch): R1 -> Sup B 80,000 + Con A 90,000
st, s23 = req("POST", f"/api/advances/{r1['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supB["sourceEntityType"], "sourceEntityId": t_supB["sourceEntityId"], "amount": 80000, "reference": "CI-S2"},
    {"targetKind": "contractor", "sourceEntityType": t_conA["sourceEntityType"], "sourceEntityId": t_conA["sourceEntityId"], "amount": 90000, "reference": "CI-S3"},
]}, headers=H)
assert st == 200 and d2(s23["remainingReceiptCapacityAfter"]) == Decimal("0.00") and d2(s23["availableCustodyCashAfter"]) == Decimal("300000.00")

# Step 4, 5, 6 (batch): R2 -> Sup A 40,000 + Con A 30,000 + Con B 70,000
st, s456 = req("POST", f"/api/advances/{r2['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supA["sourceEntityType"], "sourceEntityId": t_supA["sourceEntityId"], "amount": 40000, "reference": "CI-S4"},
    {"targetKind": "contractor", "sourceEntityType": t_conA["sourceEntityType"], "sourceEntityId": t_conA["sourceEntityId"], "amount": 30000, "reference": "CI-S5"},
    {"targetKind": "contractor", "sourceEntityType": t_conB["sourceEntityType"], "sourceEntityId": t_conB["sourceEntityId"], "amount": 70000, "reference": "CI-S6"},
]}, headers=H)
assert st == 200 and d2(s456["remainingReceiptCapacityAfter"]) == Decimal("10000.00") and d2(s456["availableCustodyCashAfter"]) == Decimal("160000.00")

# Step 7 (REAL PG16 CONCURRENCY TEST): 2 parallel requests racing for final 30,000 of Sup A from R3
def race_last(ref):
    c_req, c_csrf = make_client(ADMIN_EMAIL, ADMIN_PASS)
    return c_req("POST", f"/api/advances/{r3['id']}/settlements", {"items": [
        {"targetKind": "supplier", "sourceEntityType": t_supA["sourceEntityType"], "sourceEntityId": t_supA["sourceEntityId"], "amount": 30000, "reference": ref}
    ]}, headers={"X-CSRF-TOKEN": c_csrf}, allow_err=True)

with concurrent.futures.ThreadPoolExecutor(max_workers=2) as ex:
    fa, fb = ex.submit(race_last, "CI-S7-A"), ex.submit(race_last, "CI-S7-B")
    ra, rb = fa.result(), fb.result()

race_codes = sorted([ra[0], rb[0]])
assert race_codes[0] == 200 and race_codes[1] != 200, f"Concurrency guard failed: {race_codes}"
print(f"PASS [3]: PG16 Concurrency race codes = {race_codes} (exact 1 winner, 1 clean rejection)", flush=True)

# Verify Final 500,000 EGP Reconciliation
_, led200 = req("GET", "/api/advances/ledger?projectId=200&currency=EGP")
liq200 = led200["totals"][0]["liquidity"]
assert d2(liq200["recognizedOwnerFunding"]) == Decimal("500000.00")
assert d2(liq200["recognizedWorks"]) == Decimal("370000.00")
assert d2(liq200["effectiveSettlements"]) == Decimal("370000.00")
assert d2(liq200["actualOutgoingPayments"]) == Decimal("370000.00")
assert d2(liq200["officeCash"]) == Decimal("130000.00")
assert d2(liq200["clientAccountingBalance"]) == Decimal("130000.00")
assert d2(liq200["outstandingSupplierObligations"]) == Decimal("0.00")
assert d2(liq200["outstandingContractorObligations"]) == Decimal("0.00")
assert d2(liq200["restrictedMaterialReservationBalance"]) == Decimal("0.00")

_, hist_r1 = req("GET", f"/api/advances/{r1['id']}/settlements")
assert len(hist_r1) == 3
print("PASS [4]: 500,000 EGP scenario reconciled 100% (funding=500k, works=370k, settled=370k, officeCash=130k, all 4 parties=0)", flush=True)

# ---------------------------------------------------------------------------
# 4. CURRENCY ISOLATION (USD RECEIPT CANNOT SETTLE EGP), CANCELLATION SYMMETRY & SCOPE
# ---------------------------------------------------------------------------
_, r_usd = req("POST", "/api/advances", {"projectId": 200, "clientName": "عميل 200", "payerName": "عميل 200", "amount": 5000, "currency": "USD", "receivingCustody": "office", "reference": "P3-USD-1"}, headers=H)
st_cur, _ = req("POST", f"/api/advances/{r_usd['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supA["sourceEntityType"], "sourceEntityId": t_supA["sourceEntityId"], "amount": 100}
]}, headers=H, allow_err=True)
assert st_cur == 400, f"Expected 400 on USD->EGP mismatch, got {st_cur}"

# Cancel R1->SupA 30k settlement -> restores receipt capacity + SupA liability + officeCash, then re-settle it back
alloc_s1 = s1["items"][0]["allocationId"]
st_c, _ = req("DELETE", f"/api/advances/{r1['id']}/allocations/{alloc_s1}", {"reason": "اختبار إلغاء متماثل"}, headers=H)
assert st_c == 200
_, led200_c = req("GET", "/api/advances/ledger?projectId=200&currency=EGP")
assert d2(led200_c["totals"][0]["liquidity"]["officeCash"]) == Decimal("160000.00")
assert d2(led200_c["totals"][0]["liquidity"]["outstandingSupplierObligations"]) == Decimal("30000.00")
# Re-settle back to 370k so final state & XLSX match 500k/370k/130k
st_re, _ = req("POST", f"/api/advances/{r1['id']}/settlements", {"items": [
    {"targetKind": "supplier", "sourceEntityType": t_supA["sourceEntityType"], "sourceEntityId": t_supA["sourceEntityId"], "amount": 30000, "reference": "CI-S1-RESETTLE"}
]}, headers=H)
assert st_re == 200

# Project scope & unauthorized access: Engineer assigned ONLY to Project 200 cannot access Project 84
eng_req, _ = make_client(ENG_EMAIL, ENG_PASS)
st_unauth_fa, _ = eng_req("GET", "/api/final-accounts/projects/84", allow_err=True)
st_unauth_xlsx, _ = eng_req("GET", "/api/reports/projects/84.xlsx", raw=True, allow_err=True)
assert st_unauth_fa in (403, 404), f"Unauthorized P84 final account leaked: {st_unauth_fa}"
assert st_unauth_xlsx in (403, 404), f"Unauthorized P84 XLSX leaked: {st_unauth_xlsx}"
print("PASS [5]: Currency isolation, cancellation symmetry, and project-scope 403/404 verified!", flush=True)

# ---------------------------------------------------------------------------
# 5. ACTUAL XLSX WORKSHEET & CELL-LEVEL VALIDATION (P84 + P200 + PARTY STATEMENTS)
# ---------------------------------------------------------------------------
def verify_xlsx(label, path):
    st_x, data_x = req("GET", path, raw=True)
    assert st_x == 200 and len(data_x) > 2000, f"{label}: status={st_x} len={len(data_x)}"
    wb = openpyxl.load_workbook(BytesIO(data_x), data_only=False)
    for sn in wb.sheetnames:
        ws = wb[sn]
        for r in range(1, ws.max_row + 1):
            for c in range(1, ws.max_column + 1):
                v = ws.cell(r, c).value
                if isinstance(v, str) and any(e in v for e in ["#REF!", "#NAME?", "#VALUE!", "#DIV/0!"]):
                    raise AssertionError(f"Broken formula in {label} {sn}!{ws.cell(r,c).coordinate}: {v}")
    print(f"PASS [XLSX]: {label} ({len(data_x)} B, {len(wb.sheetnames)} sheets, 0 broken formulas) -> {wb.sheetnames}", flush=True)
    return wb

wb84 = verify_xlsx("Synthetic Oraby P84 (/api/reports/projects/84.xlsx)", "/api/reports/projects/84.xlsx")
ws84_fin = wb84["كشف حساب نهائي"]
assert abs(float(ws84_fin["H13"].value) - 0.2) < 1e-6
assert d2(ws84_fin["K9"].value) == Decimal("528822.08")
assert d2(ws84_fin["K10"].value) == Decimal("559403.00")
assert d2(ws84_fin["E15"].value) == Decimal("30580.92")
assert d2(ws84_fin["K15"].value) == Decimal("105764.42")
assert d2(ws84_fin["I13"].value) == Decimal("105764.42")
verify_xlsx("Synthetic Oraby P84 Period (/api/reports/projects/84/finishing.xlsx)", "/api/reports/projects/84/finishing.xlsx")

wb200 = verify_xlsx("Phase-03 P200 (/api/reports/projects/200.xlsx)", "/api/reports/projects/200.xlsx")
ws200_fin = wb200["كشف حساب نهائي"]
assert d2(ws200_fin["K9"].value) == Decimal("370000.00")
assert d2(ws200_fin["K10"].value) == Decimal("500000.00")
assert d2(ws200_fin["E15"].value) == Decimal("130000.00")
verify_xlsx("Phase-03 P200 Period (/api/reports/projects/200/finishing.xlsx)", "/api/reports/projects/200/finishing.xlsx")
verify_xlsx("P200 Supplier A Statement XLSX", f"/api/suppliers/{t_supA['partyId']}/projects/200/account.xlsx")
verify_xlsx("P200 Contractor A Statement XLSX", f"/api/contractors/{t_conA['partyId']}/projects/200/account.xlsx")

print("\nALL_PHASE03_SPECIALIZED_PG16_ACCEPTANCE_PASS=true", flush=True)
