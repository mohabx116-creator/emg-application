"""Run the signed EGP cash regression against a new local disposable PostgreSQL server."""
import os
from pathlib import Path
import secrets
import socket
import subprocess
import tempfile
import time
import argparse
import re

import json
from http.cookiejar import CookieJar
from urllib import request, error
from urllib.parse import quote
from decimal import Decimal
from io import BytesIO
from xml.etree import ElementTree
from zipfile import ZipFile


def docker(*args):
    return subprocess.check_output(["docker", *args], text=True).strip()


def verify(api, container, database, browser):
    cookies = CookieJar()
    session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(cookies))
    session.open(api + "/account/csrf", timeout=10).close()
    csrf = next(c.value for c in cookies if c.name == "emg_csrf")

    def post(path, method="POST", **payload):
        if path == "/projects" and method == "POST":
            payload.setdefault("projectType", "Structural")
            payload.setdefault("clientName", "QA client")
        req = request.Request(api + quote(path, safe="/?=&"), json.dumps(payload).encode(), {"Content-Type": "application/json", "X-CSRF-TOKEN": csrf}, method=method)
        with session.open(req, timeout=15) as result:
            content = result.read()
            return json.loads(content) if content else None

    def get(path):
        with session.open(api + path, timeout=20) as response:
            return json.load(response, parse_float=Decimal)

    password = os.environ["Security__BootstrapAdmin__Password"]
    email = os.environ["Security__BootstrapAdmin__Email"]
    post("/account/login", email=email, password=password)
    changed = secrets.token_urlsafe(32)
    post("/account/change-password", currentPassword=password, newPassword=changed)
    post("/account/login", email=email, password=changed)
    project = post("/projects", name="Signed balance QA", code="SHORT", officeSharePercentage=5)["id"]

    def receipt(amount, reference, currency="EGP"):
        return post("/advances", projectId=project, amount=amount, currency=currency, reference=reference)

    def reject(status, path, method="POST", **payload):
        try:
            post(path, method=method, **payload)
        except error.HTTPError as exc:
            body = json.load(exc)
            assert exc.code == status, (method, path, exc.code, body)
            print(f"{method} {path}: HTTP {exc.code} {json.dumps(body, ensure_ascii=False)}")
            return body
        raise AssertionError(f"{method} {path} unexpectedly succeeded")

    def numeric_cells(path, sheet):
        with session.open(api + path, timeout=20) as response, ZipFile(BytesIO(response.read())) as book:
            rows = ElementTree.fromstring(book.read(f"xl/worksheets/sheet{sheet}.xml"))
            return {c.get("r"): Decimal(c.findtext("{*}v")) for c in rows.findall(".//{*}c")
                    if c.get("t") in (None, "n") and c.findtext("{*}v") is not None}

    def check(works, funding, paid, direct=0, fees=0, liabilities=0):
        summary = get(f"/final-accounts/projects/{project}")
        egp = next(row for row in summary["currencies"] if row["currency"] == "EGP")
        fields = ("works", "actualOwnerReceipts", "actualOfficeSpending", "directOwnerPayments",
                  "availableProjectLiquidity", "remainingOwnerFundingForWorks", "outstandingPartyLiabilities",
                  "officeFee", "officeActualPayments", "officeOutstandingAfterActual")
        entitlement = Decimal(works) * Decimal(".05")
        expected = (works, funding, paid, direct, funding-paid, works-funding-direct, liabilities,
                    entitlement, fees, entitlement-fees)
        actual = tuple(egp[field] for field in fields)
        assert actual == expected, dict(zip(fields, zip(expected, actual)))
        return summary

    def settle(path, amount, reference):
        return post(path, amount=amount, currency="EGP", paymentSource="مكتب", reference=reference)

    def persisted_shortfall():
        query = """SELECT (SELECT sum("TotalAmount") FROM site_movements),
            (SELECT sum("Amount") FROM advance_payments),
            (SELECT coalesce(sum("Amount"), 0) FROM site_movement_settlements),
            (SELECT coalesce(sum("Amount"), 0) FROM site_movement_settlement_allocations)"""
        return tuple(map(Decimal, docker("exec", container, "psql", "-U", "postgres",
                                        "-d", database, "-Atc", query).split("|")))

    first_receipt = receipt(20000, "R1")
    assert (first_receipt["receivingCustody"], first_receipt["receivingCustodyBasis"]) == ("office", "policy_default")
    movement = post("/site-movements", projectId=project, amount=50000, currency="EGP", movementType="مصروفات",
                    description="Signed balance QA", expenseCategory="تشغيل", reference="W1", isPaid=False)["id"]
    settlement = f"/site-movements/{movement}/settlements"
    body = reject(409, settlement, amount=30000, currency="EGP", paymentSource="مكتب", reference="P1")
    assert "20,000.00 EGP" in body["message"] and "30,000.00 EGP" in body["message"]
    assert persisted_shortfall() == (50000, 20000, 0, 0)
    assert get(f"/site-movements/{movement}")["outstandingAmount"] == 50000

    def check_signed(funding, paid):
        summary = get(f"/final-accounts/projects/{project}")
        cash, = summary["confirmedCashMovements"]
        assert (summary["totalWorks"], summary["recognizedOwnerFunding"], summary["clientBalance"],
                cash["recordedExternalPayments"], cash["attributedReceiptsLessExternalPayments"]) == (
                    50000, funding, funding-50000, paid, funding-paid)
        assert get(f"/site-movements/{movement}")["outstandingAmount"] == 50000-paid
        assert persisted_shortfall() == (50000, funding, paid, paid)
        cells = numeric_cells(f"/reports/projects/{project}.xlsx", 6)
        assert tuple(cells[k] for k in ("K9", "K10", "K15", "I13")) == (50000, funding, funding-50000, 2500)

    check_signed(20000, 0)
    frontend = Path(__file__).resolve().parents[3] / "FrontEnd"
    def browser_config():
        return dict(target=api.removesuffix("/api"), project=project,
                    cookies=[dict(name=c.name, value=c.value) for c in cookies])

    if browser:
        subprocess.run(["node", "tests/signed-cash-live.cjs"], cwd=frontend, input=json.dumps(browser_config()),
                       text=True, check=True, timeout=120)

    receipt(30000, "R2")
    settle(settlement, 30000, "P1")
    check_signed(50000, 30000)
    settle(settlement, 20000, "P2")
    check_signed(50000, 50000)

    reject(410, f"/projects/{project}/custody/transfers", amount=1000, currency="EGP",
           transferDate="2026-11-30", reference="RETIRED-TRANSFER")
    allocation_path = f"/advances/{first_receipt['id']}/allocations"
    reject(410, allocation_path, amount=1000, accountCategory="المكتب", currency="EGP")
    assert get(allocation_path) == []
    check_signed(50000, 50000)

    project = post("/projects", name="Receipt lifecycle QA", code="RECEIPT-LC", officeSharePercentage=5)["id"]
    advance = receipt(200000, "PRO04-RCPT")
    supplier = post("/suppliers", name="Reporting QA supplier")["id"]
    supply = post(f"/suppliers/{supplier}/supplies", projectId=project, itemName="QA materials",
                  supplyType="خامات", unit="m", quantity=1, unitPrice=40000, invoiceNumber="SUP-1")["id"]
    supplier_path = f"/suppliers/{supplier}/payments"
    check(40000, 200000, 0, liabilities=40000)
    post(supplier_path, projectId=project, supplyId=supply, amount=40000,
         paymentSource="مكتب", reference="SUP-P1")
    check(40000, 200000, 40000)

    advance_path = f"/transactions/advance-payment/{advance['id']}"
    preview = post(advance_path + "/impact-preview", values={"Amount": 180000}, reason="Receipt correction preview")
    assert (preview["originalAmount"], preview["proposedAmount"]) == (200000, 180000)
    post(advance_path, method="PUT", values={"Amount": 180000}, reason="Receipt correction",
         previewStateVersion=preview["stateVersion"])
    check(40000, 180000, 40000)

    post("/operations", projectId=project, targetSection="الخرسانة", description="Original owner-paid work",
         valuationBasis="direct_amount", amount=30000, currency="EGP", paymentState="paid_by_owner")
    check(70000, 180000, 40000, direct=30000)

    fees_path = f"/final-accounts/projects/{project}/office-fee-payments"
    fee = dict(amount=1500, currency="EGP", fundingSource="مكتب", paymentDate="2026-11-30", reference="QA-FEE-1")
    item = fees_path + "/" + str(post(fees_path, **fee)["id"])
    for amount in (1500, 1000, 4000):
        if amount != 1500:
            post(item, method="PUT", **(fee | {"amount": amount}))
        check(70000, 180000, 40000, direct=30000, fees=amount)
        cells = numeric_cells(f"/reports/projects/{project}.xlsx", 6)
        assert tuple(cells[k] for k in ("K9", "I13", "N12", "N13")) == (70000, 3500, amount, 3500-amount)
    post(item, method="DELETE", reason="QA office fee cancellation")
    check(70000, 180000, 40000, direct=30000)

    # Concurrent supplier and site payments share the same project/currency pool.
    from concurrent.futures import ThreadPoolExecutor
    from threading import Barrier
    project = post("/projects", name="Pooled liquidity race", code="RACE", officeSharePercentage=5)["id"]
    receipt(5000, "race-funding")
    supply = post(f"/suppliers/{supplier}/supplies", projectId=project, itemName="Race materials",
                  supplyType="خامات", unit="m", quantity=1, unitPrice=4000, invoiceNumber="race")["id"]
    movement = post("/site-movements", projectId=project, amount=4000, currency="EGP", movementType="مصروفات",
                    description="Race work", expenseCategory="تشغيل", isPaid=False)["id"]
    barrier = Barrier(2)
    attempts = [(supplier_path, dict(projectId=project, supplyId=supply, reference="race-supplier")),
                (f"/site-movements/{movement}/settlements", dict(reference="race-site"))]
    def spend(attempt):
        path, fields = attempt
        barrier.wait(timeout=10)
        try:
            post(path, amount=4000, currency="EGP", paymentSource="مكتب", **fields)
            return True
        except error.HTTPError as exc:
            body = json.load(exc)
            assert exc.code in (400, 409), (exc.code, body)
            return False

    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(spend, attempts))
    assert results.count(True) == 1, results
    check(8000, 5000, 4000, liabilities=0 if results[0] else 4000)
    receipt(4000, "race-top-up")
    path, fields = attempts[results.index(False)]
    post(path, amount=4000, currency="EGP", paymentSource="مكتب", **fields)
    check(8000, 9000, 8000)

    if browser:
        receipt(1200, "report-USD", currency="USD")
        post(f"/final-accounts/projects/{project}/office-fee-payments", amount=900,
             currency="EUR", fundingSource="مكتب", paymentDate="2026-11-30", reference="report-EUR")
        subprocess.run(["node", "tests/reporting-currency-live.cjs"], cwd=frontend,
                       input=json.dumps(dict(browser_config(), expected={"USD": 1200, "EUR": 900})),
                       text=True, check=True, timeout=240)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--configuration", choices=("Debug", "Release"), default="Debug")
    parser.add_argument("--browser", action="store_true")
    options = parser.parse_args()
    config = options.configuration
    dll = Path(__file__).resolve().parents[2] / f"src/EMG.WebApi/bin/{config}/net10.0/EMG.WebApi.dll"
    if not dll.is_file():
        raise SystemExit(f"Build EMG.WebApi in {config} before running this test")
    database = "emg_accp4_signed_qa"
    os.environ["POSTGRES_PASSWORD"] = secrets.token_urlsafe(32)
    container = docker("run", "--rm", "-d", "--tmpfs", "/var/lib/postgresql/data", "-e", "POSTGRES_PASSWORD",
                       "-e", "POSTGRES_DB=" + database, "-p", "127.0.0.1::5432", "postgres:16.16-alpine")
    try:
        db_port = docker("port", container, "5432/tcp").split(":")[-1]
        for _ in range(40):
            if subprocess.run(["docker", "exec", container, "pg_isready", "-q", "-h", "127.0.0.1"]).returncode == 0:
                break
            time.sleep(0.5)
        identity = docker("exec", container, "psql", "-U", "postgres", "-d", database, "-Atc", "select current_database()")
        if identity != database or db_port == "5432":
            raise RuntimeError("Disposable QA database identity mismatch")
        print(f"QA database {identity} on 127.0.0.1:{db_port}")
        os.environ.update({
            "ASPNETCORE_ENVIRONMENT": "Development", "DOTNET_ENVIRONMENT": "Development",
            "ASPNETCORE_URLS": "http://127.0.0.1:0", "Database__ApplyMigrations": "true",
            "ConnectionStrings__EmgDb": f"Host=127.0.0.1;Port={db_port};Database={identity};Username=postgres;Password={os.environ['POSTGRES_PASSWORD']}",
            "Security__BootstrapAdmin__Enabled": "true", "Security__BootstrapAdmin__UserName": "qa-admin",
            "Security__BootstrapAdmin__DisplayName": "QA", "Security__BootstrapAdmin__Email": "qa@example.test",
            "Security__BootstrapAdmin__Password": secrets.token_urlsafe(32),
        })
        with tempfile.TemporaryDirectory() as temp:
            server_log = Path(temp) / "server.log"
            with server_log.open("w", encoding="utf-8") as log:
                server = subprocess.Popen(["dotnet", str(dll)], cwd=temp, stdout=log, stderr=subprocess.STDOUT)
            try:
                origin = None
                health_session = request.build_opener(request.ProxyHandler({}))
                for _ in range(100):
                    if server.poll() is not None:
                        raise RuntimeError(f"QA server exited during startup:\n{server_log.read_text(encoding='utf-8', errors='replace')}")
                    log_text = server_log.read_text(encoding="utf-8", errors="replace")
                    match = re.search(r"Now listening on: (http://127\.0\.0\.1:\d+)", log_text)
                    if match:
                        origin = match.group(1)
                        break
                    time.sleep(0.3)
                if origin is None:
                    raise RuntimeError(f"QA server did not announce a listening address:\n{server_log.read_text(encoding='utf-8', errors='replace')}")
                for _ in range(100):
                    if server.poll() is not None:
                        raise RuntimeError(f"QA server exited after binding:\n{server_log.read_text(encoding='utf-8', errors='replace')}")
                    try:
                        with health_session.open(origin + "/api/health", timeout=1):
                            break
                    except (error.URLError, OSError):
                        pass
                    time.sleep(0.3)
                else:
                    raise RuntimeError(f"QA health check timed out; server output:\n{server_log.read_text(encoding='utf-8', errors='replace')}")
                verify(origin + "/api", container, database, options.browser)
                print("PRO-08 SIGNED CASH ACCEPTANCE: PASS", flush=True)
            finally:
                server.terminate()
                server.wait(timeout=20)
    finally:
        docker("stop", container)


if __name__ == "__main__":
    main()
