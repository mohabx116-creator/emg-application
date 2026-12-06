"""PRO-04B authenticated API acceptance against disposable PostgreSQL.

This is deliberately fail-closed: the workflow must provide an API and a
database connection, and every assertion exercises the real UsersController.
"""
import json
import os
import subprocess
import time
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
            assert response.status == expected, f"{method} {path}: expected {expected}, got {response.status}"
            return json.loads(raw) if raw else None
    except error.HTTPError as exc:
        body_text = exc.read().decode(errors="replace")
        assert exc.code == expected, f"{method} {path}: expected {expected}, got {exc.code}: {body_text[:500]}"
        return json.loads(body_text) if body_text else None

def login(email, password, expected=200, session=http, cookie_jar=jar):
    cookie_jar.clear()
    session.open(API + "/account/csrf", timeout=30).close()
    call("/account/login", "POST", {"email": email, "password": password}, expected, session, cookie_jar)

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
row = subprocess.run(["psql", PG, "-Atqc", sql], check=True, capture_output=True, text=True).stdout.strip()
assert row.startswith("1/1/"), f"database archival state or credential removal was not persisted: {row!r}"

print("PRO-04B authenticated PostgreSQL API acceptance: PASS")
print("PASS active deletion, non-admin denial, self-delete denial, session/login invalidation, reactivation denial, identifier reuse and DB persistence")
