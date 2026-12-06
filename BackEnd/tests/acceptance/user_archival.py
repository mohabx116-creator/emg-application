"""PRO-04B authenticated API acceptance against disposable PostgreSQL.

This is deliberately fail-closed: the workflow must provide an API and a
database connection, and every assertion exercises the real UsersController.
"""
import json
import os
import subprocess
import time
from concurrent.futures import ThreadPoolExecutor
from http.cookiejar import CookieJar
from urllib import error, request
from urllib.parse import quote

API = os.environ.get("EMG_USER_ARCHIVAL_API_URL", "").rstrip("/")
PG = os.environ.get("EMG_USER_ARCHIVAL_PG_CONNECTION", "")
ADMIN_EMAIL = os.environ.get("Security__BootstrapAdmin__Email", "")
ADMIN_PASSWORD = os.environ.get("Security__BootstrapAdmin__Password", "")
assert API and PG and ADMIN_EMAIL and ADMIN_PASSWORD, "PRO-04B acceptance configuration is incomplete"

jar = CookieJar()
http = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar))
run = str(int(time.time()))

def call(path, method="GET", payload=None, expected=200, session=http, cookie_jar=jar):
    headers, body = {}, None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        body = json.dumps(payload).encode()
        csrf = next((c.value for c in cookie_jar if c.name == "emg_csrf"), None)
        if csrf:
            headers["X-CSRF-TOKEN"] = csrf
    try:
        with session.open(request.Request(API + quote(path, safe="/?=&-"), body, headers, method=method), timeout=30) as response:
            raw = response.read()
            expected_codes = set(expected) if isinstance(expected, (tuple, list, set)) else {expected}
            assert response.status in expected_codes, f"{method} {path}: expected {expected}, got {response.status}"
            return json.loads(raw) if raw else None
    except error.HTTPError as exc:
        body_text = exc.read().decode(errors="replace")
        expected_codes = set(expected) if isinstance(expected, (tuple, list, set)) else {expected}
        assert exc.code in expected_codes, f"{method} {path}: expected {expected}, got {exc.code}: {body_text[:500]}"
        return json.loads(body_text) if body_text else None

def login(email, password, expected=200, session=http, cookie_jar=jar):
    cookie_jar.clear()
    session.open(API + "/account/csrf", timeout=30).close()
    call("/account/login", "POST", {"email": email, "password": password}, expected, session, cookie_jar)

def status_call(path, method, payload, session, cookie_jar):
    headers = {"Content-Type": "application/json"}
    csrf = next((c.value for c in cookie_jar if c.name == "emg_csrf"), None)
    if csrf:
        headers["X-CSRF-TOKEN"] = csrf
    body = json.dumps(payload).encode()
    try:
        with session.open(request.Request(API + quote(path, safe="/?=&-"), body, headers, method=method), timeout=30) as response:
            response.read()
            return response.status
    except error.HTTPError as exc:
        exc.read()
        return exc.code

def db_value(sql):
    return subprocess.run(["psql", PG, "-Atqc", sql], check=True, capture_output=True, text=True).stdout.strip()

login(ADMIN_EMAIL, ADMIN_PASSWORD)
rotated_admin_password = ADMIN_PASSWORD + "R1!"
call("/account/change-password", "POST", {"currentPassword": ADMIN_PASSWORD, "newPassword": rotated_admin_password})
ADMIN_PASSWORD = rotated_admin_password
login(ADMIN_EMAIL, ADMIN_PASSWORD)
call("/account/me")

def create(suffix, role="user"):
    return call("/users", "POST", {
        "userName": f"pro04b_{suffix}_{run}",
        "email": f"pro04b_{suffix}_{run}@example.test",
        "displayName": f"PRO-04B {suffix}",
        "password": f"PRO04B-{suffix}-2026!Aa",
        "role": role
    })

target = create("historical")
target_id = target["id"]
target_email = target["email"]
target_username = target["userName"]
target_password = f"PRO04B-historical-2026!Aa"
target_jar = CookieJar()
target_session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(target_jar))
login(target_email, target_password, session=target_session, cookie_jar=target_jar)

users = call("/users")
assert any(item["id"] == target_id for item in users), "new user missing from active management"
call(f"/users/{target_id}/reset-password", "POST", {"password": target_password})

# Reset-password revokes the old session. Re-authenticate and prove that this
# is a valid session immediately before archival, so the post-delete 401 is
# evidence of archival revocation rather than the earlier password reset.
login(target_email, target_password, session=target_session, cookie_jar=target_jar)
call("/account/me", session=target_session, cookie_jar=target_jar)

# An ordinary user cannot delete another account.
ordinary = create("ordinary")
ordinary_password = "PRO04B-ordinary-2026!Aa"
ordinary_jar = CookieJar()
ordinary_session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(ordinary_jar))
login(ordinary["email"], ordinary_password, session=ordinary_session, cookie_jar=ordinary_jar)
call(f"/users/{target_id}", "DELETE", {"reason": "unauthorized test", "confirm": True}, 403, ordinary_session, ordinary_jar)

# Self deletion is rejected by the service, not by a UI-only guard.
admin = call("/account/me")["user"]
call(f"/users/{admin['id']}", "DELETE", {"reason": "self deletion test", "confirm": True}, 409)

# Deletion is authenticated, reasoned and permanent for the login identity.
call(f"/users/{target_id}", "DELETE", {"reason": "PRO-04B archival acceptance", "confirm": True})
assert not any(item["id"] == target_id for item in call("/users")), "archived user leaked into active management"
call("/account/me", expected=401, session=target_session, cookie_jar=target_jar)
# The authentication endpoint intentionally rate-limits repeated failures. Wait
# for that protection window so the explicit post-archival login assertion can
# observe the domain result (401), not an unrelated 429 throttle response.
time.sleep(65)
login(target_email, target_password, expected=401, session=target_session, cookie_jar=target_jar)

# Archived IDs cannot be reactivated or reset through ordinary account APIs.
call(f"/users/{target_id}/reset-password", "POST", {"password": "NeverUsed-2026!Aa"}, 404)
call(f"/users/{target_id}", "PUT", {"email": target_email, "displayName": "reactivation", "role": "user", "isActive": True}, 404)

# The original identifiers are reusable without inheriting the archived identity.
replacement = call("/users", "POST", {
    "userName": target_username,
    "email": target_email,
    "displayName": "PRO-04B replacement",
    "password": "PRO04B-replacement-2026!Aa",
    "role": "user"
})
assert replacement["id"] != target_id and replacement["isActive"] is True

# Verify persistence without exposing password hashes or account secrets.
sql = ('SELECT "IsDeleted"::int || \'/\' || (("PasswordHash" IS NULL) OR "PasswordHash" = \'\')::int || \'/\' || "UserName" '
       f'FROM users WHERE "Id" = {int(target_id)}')
row = db_value(sql)
assert row.startswith("1/1/"), f"database archival state or credential removal was not persisted: {row!r}"

# Open custody must block archival; after a real reverse-direction transfer,
# the settled historical engineer can be archived without changing records.
custody_project = call("/projects", "POST", {"name": "PRO-04B custody deletion", "code": f"PRO04B-CUST-{run}", "clientName": "PRO-04B custody client", "projectType": "Structural", "officeSharePercentage": 0}, 201)
custody_project_id = custody_project["id"]
engineer = create("custody-engineer", "engineer")
engineer_id = engineer["id"]
call(f"/users/{engineer_id}/projects/{custody_project_id}", "POST", {}, (200, 204))
call(f"/users/{engineer_id}/projects/{custody_project_id}/custodian", "PUT", True, (200, 204))
call("/advances", "POST", {"projectId": custody_project_id, "amount": 100000, "currency": "EGP", "receivingCustody": "office", "reference": f"PRO04B-CUST-R-{run}"})
movement = call("/site-movements", "POST", {"projectId": custody_project_id, "amount": 1000, "currency": "EGP", "movementType": "مصروفات", "description": "Historical work preservation", "expenseCategory": "تشغيل", "reference": f"PRO04B-WORK-{run}", "isPaid": False})
transfer_path = f"/projects/{custody_project_id}/custody/transfers"
call(transfer_path, "POST", {"fromCustodianId": None, "toCustodianId": engineer_id, "amount": 20000, "currency": "EGP", "transferDate": "2026-12-06", "reference": f"PRO04B-CUST-T-{run}", "shortfallEvidence": None})
account = call(f"/final-accounts/projects/{custody_project_id}")
cash = account["confirmedCashMovements"][0]
assert cash["confirmedOfficePosition"] == 80000
assert cash["engineerCustodyPositions"][str(engineer_id)] == 20000
counts_before = db_value(f'''SELECT (SELECT count(*) FROM site_movements WHERE "ProjectId" = {custody_project_id}) || '/' || (SELECT count(*) FROM custody_transfers WHERE "ProjectId" = {custody_project_id})''')
call(f"/users/{engineer_id}", "DELETE", {"reason": "open custody must block", "confirm": True}, 409)
assert any(item["id"] == engineer_id and item["isActive"] for item in call("/users")), "open-custody rejection changed active management"
call(transfer_path, "POST", {"fromCustodianId": engineer_id, "toCustodianId": None, "amount": 20000, "currency": "EGP", "transferDate": "2026-12-06", "reference": f"PRO04B-CUST-RETURN-{run}", "shortfallEvidence": None})
account = call(f"/final-accounts/projects/{custody_project_id}")
cash = account["confirmedCashMovements"][0]
assert cash["confirmedOfficePosition"] == 100000
assert cash["engineerCustodyPositions"].get(str(engineer_id), 0) == 0
call(f"/users/{engineer_id}", "DELETE", {"reason": "settled historical custody", "confirm": True})
counts_after = db_value(f'''SELECT (SELECT count(*) FROM site_movements WHERE "ProjectId" = {custody_project_id}) || '/' || (SELECT count(*) FROM custody_transfers WHERE "ProjectId" = {custody_project_id})''')
before_movements, before_transfers = map(int, counts_before.split("/"))
after_movements, after_transfers = map(int, counts_after.split("/"))
assert after_movements == before_movements and after_transfers == before_transfers + 1, (
    f"historical work or transfer records were not preserved: {counts_before} -> {counts_after}"
)
assert db_value(f'''SELECT count(*) FROM user_project_assignments WHERE "UserId" = {engineer_id} AND "ProjectId" = {custody_project_id}''') == "1", "historical assignment identity was deleted"

# Concurrent custody operations must either complete before archival or return
# controlled conflicts; an archived account may not retain custody or active
# project access.  This uses four independent authenticated requests.
concurrent_project = call("/projects", "POST", {"name": "PRO-04B concurrent custody", "code": f"PRO04B-CON-{run}", "clientName": "PRO-04B concurrency client", "projectType": "Structural", "officeSharePercentage": 0}, 201)
concurrent_project_id = concurrent_project["id"]
concurrent_engineer = create("concurrent-engineer", "engineer")
concurrent_engineer_id = concurrent_engineer["id"]
call(f"/users/{concurrent_engineer_id}/projects/{concurrent_project_id}", "POST", {}, (200, 204))
call(f"/users/{concurrent_engineer_id}/projects/{concurrent_project_id}/custodian", "PUT", True, (200, 204))
call("/advances", "POST", {"projectId": concurrent_project_id, "amount": 10000, "currency": "EGP", "receivingCustody": "office", "reference": f"PRO04B-CON-R-{run}"})
assignment_project = call("/projects", "POST", {"name": "PRO-04B concurrent assignment", "code": f"PRO04B-CON2-{run}", "clientName": "PRO-04B concurrency client", "projectType": "Structural", "officeSharePercentage": 0}, 201)
def new_admin_session():
    cookie_jar = CookieJar()
    session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(cookie_jar))
    login(ADMIN_EMAIL, ADMIN_PASSWORD, session=session, cookie_jar=cookie_jar)
    return session, cookie_jar

custody_sessions = [new_admin_session() for _ in range(4)]
concurrent_ops = [
    (f"/projects/{concurrent_project_id}/custody/transfers", "POST", {"fromCustodianId": None, "toCustodianId": concurrent_engineer_id, "amount": 1000, "currency": "EGP", "transferDate": "2026-12-06", "reference": f"PRO04B-CON-T-{run}", "shortfallEvidence": None}, *custody_sessions[0]),
    ("/advances", "POST", {"projectId": concurrent_project_id, "amount": 1000, "currency": "EGP", "receivingCustody": "engineer", "receivingCustodianId": concurrent_engineer_id, "reference": f"PRO04B-CON-E-{run}"}, *custody_sessions[1]),
    (f"/users/{concurrent_engineer_id}/projects/{assignment_project['id']}", "POST", {}, *custody_sessions[2]),
    (f"/users/{concurrent_engineer_id}", "DELETE", {"reason": "اختبار تعارض العهدة", "confirm": True}, *custody_sessions[3]),
]
with ThreadPoolExecutor(max_workers=4) as executor:
    concurrent_statuses = list(executor.map(lambda op: status_call(op[0], op[1], op[2], op[3], op[4]), concurrent_ops))
assert all(status in {200, 201, 204, 400, 403, 404, 409, 422} for status in concurrent_statuses), f"unexpected custody concurrency response: {concurrent_statuses}"
concurrent_account = call(f"/final-accounts/projects/{concurrent_project_id}")
concurrent_cash = concurrent_account["confirmedCashMovements"][0]
engineer_position = concurrent_cash["engineerCustodyPositions"].get(str(concurrent_engineer_id), 0)
immediate_state = db_value(f'''SELECT ("IsDeleted"::int || '/' || "IsActive"::int) || '/' || (SELECT count(*) FROM user_project_assignments WHERE "UserId" = {concurrent_engineer_id} AND "IsActive" = true) FROM users WHERE "Id" = {concurrent_engineer_id}''')
if concurrent_statuses[-1] == 200:
    assert immediate_state == "1/0/0" and engineer_position == 0, (
        f"archival returned success while custody/access remained: {concurrent_statuses}, {immediate_state}, {engineer_position}"
    )
if engineer_position:
    call(f"/projects/{concurrent_project_id}/custody/transfers", "POST", {"fromCustodianId": concurrent_engineer_id, "toCustodianId": None, "amount": engineer_position, "currency": "EGP", "transferDate": "2026-12-06", "reference": f"PRO04B-CON-SETTLE-{run}", "shortfallEvidence": None})
if concurrent_statuses[-1] != 200:
    call(f"/users/{concurrent_engineer_id}", "DELETE", {"reason": "تسوية تعارض العهدة", "confirm": True})
assert db_value(f'''SELECT count(*) FROM user_project_assignments WHERE "UserId" = {concurrent_engineer_id} AND "IsActive" = true''') == "0", "archived concurrent engineer retained active project access"

# Administrator protection: a non-admin cannot archive an administrator, and
# two administrators racing to archive each other cannot remove the last one.
admin_a = create("admin-a", "admin")
admin_b = create("admin-b", "admin")
admin_a_password = "PRO04B-admin-a-2026!Aa"
admin_b_password = "PRO04B-admin-b-2026!Aa"
admin_a_rotated_password = admin_a_password + "R1!"
admin_b_rotated_password = admin_b_password + "R1!"
ordinary_target = admin_a
call(f"/users/{ordinary_target['id']}", "DELETE", {"reason": "ordinary admin protection", "confirm": True}, 403, ordinary_session, ordinary_jar)
# The API deliberately rate-limits repeated login attempts.  Let the
# concurrency fixture's independent sessions age out before authenticating the
# two administrator accounts used by the last-admin race assertion.
time.sleep(65)
jar_a = CookieJar()
session_a = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar_a))
jar_b = CookieJar()
session_b = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(jar_b))
login(admin_a["email"], admin_a_password, session=session_a, cookie_jar=jar_a)
login(admin_b["email"], admin_b_password, session=session_b, cookie_jar=jar_b)
call("/account/change-password", "POST", {"currentPassword": admin_a_password, "newPassword": admin_a_rotated_password}, session=session_a, cookie_jar=jar_a)
call("/account/change-password", "POST", {"currentPassword": admin_b_password, "newPassword": admin_b_rotated_password}, session=session_b, cookie_jar=jar_b)
admin_a_password = admin_a_rotated_password
admin_b_password = admin_b_rotated_password
login(admin_a["email"], admin_a_password, session=session_a, cookie_jar=jar_a)
login(admin_b["email"], admin_b_password, session=session_b, cookie_jar=jar_b)
assert int(call("/account/me", session=session_a, cookie_jar=jar_a)["user"]["id"]) == int(admin_a["id"])
assert int(call("/account/me", session=session_b, cookie_jar=jar_b)["user"]["id"]) == int(admin_b["id"])
# Remove the bootstrap admin first, leaving exactly the two competing admins.
call(f"/users/{admin['id']}", "DELETE", {"reason": "reduce admin fixture", "confirm": True}, session=session_a, cookie_jar=jar_a)
with ThreadPoolExecutor(max_workers=2) as executor:
    admin_statuses = list(executor.map(lambda item: status_call(item[0], "DELETE", {"reason": "اختبار حماية آخر مدير", "confirm": True}, item[1], item[2]), [
        (f"/users/{admin_b['id']}", session_a, jar_a),
        (f"/users/{admin_a['id']}", session_b, jar_b),
    ]))
assert sum(status == 200 for status in admin_statuses) <= 1, f"concurrent administrator deletion removed both accounts: {admin_statuses}"
assert int(db_value('SELECT count(*) FROM users WHERE "IsActive" = true AND "IsDeleted" = false AND "Id" IN (' + str(admin_a["id"]) + ',' + str(admin_b["id"]) + ')')) >= 1, f"no surviving administrator after concurrent deletion: {admin_statuses}"

# Database evidence: all sessions are revoked and reset tokens are absent after
# archival; no credential or active identity remains for the target account.
session_state = db_value(f'''SELECT (SELECT count(*) FROM auth_sessions WHERE "UserId" = {target_id} AND "RevokedAtUtc" IS NULL) || '/' || (SELECT count(*) FROM password_reset_tokens WHERE "UserId" = {target_id})''')
assert session_state == "0/0", f"archival security artifacts remain active: {session_state}"

print("PRO-04B authenticated PostgreSQL API acceptance: PASS")
print("PASS active deletion, open/settled custody, custody concurrency, administrator protection, historical preservation, session/login invalidation, reactivation denial, identifier reuse and DB persistence")
