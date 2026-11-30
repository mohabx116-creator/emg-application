"""Run the signed EGP cash regression against a new local disposable PostgreSQL server."""
import os
from pathlib import Path
import secrets
import socket
import subprocess
import tempfile
import time
import argparse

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
        req = request.Request(api + quote(path, safe="/?=&"), json.dumps(payload).encode(), {"Content-Type": "application/json", "X-CSRF-TOKEN": csrf}, method=method)
        with session.open(req, timeout=15) as result:
            content = result.read()
            return json.loads(content) if content else None

    password = os.environ["Security__BootstrapAdmin__Password"]
    email = os.environ["Security__BootstrapAdmin__Email"]
    post("/account/login", email=email, password=password)
    changed = secrets.token_urlsafe(32)
    post("/account/change-password", currentPassword=password, newPassword=changed)
    post("/account/login", email=email, password=changed)
    project = post("/projects", name="Signed balance QA", code="SHORT", officeSharePercentage=5)["id"]

    def receipt(amount, reference):
        return post("/advances", projectId=project, amount=amount, currency="EGP", receivingCustody="office", reference=reference)

    def check(funding, paid):
        with session.open(f"{api}/final-accounts/projects/{project}", timeout=10) as result:
            summary = json.load(result)
        cash, = summary["confirmedCashMovements"]
        actual = (summary["totalWorks"], summary["recognizedOwnerFunding"], summary["clientBalance"],
                  cash["recordedExternalPayments"], cash["attributedReceiptsLessExternalPayments"])
        expected = (50000, funding, funding - 50000, paid, funding - paid)
        if actual != expected:
            raise AssertionError(f"got {actual}, expected {expected}")
        with session.open(f"{api}/site-movements/{movement}", timeout=10) as result:
            assert json.load(result)["outstandingAmount"] == 50000 - paid
        query = """SELECT (SELECT sum("TotalAmount") FROM site_movements),
            (SELECT sum("Amount") FROM advance_payments),
            (SELECT sum("Amount") FROM site_movement_settlements),
            (SELECT sum("Amount") FROM site_movement_settlement_allocations)"""
        observed = docker("exec", container, "psql", "-U", "postgres", "-d", database, "-Atc", query)
        assert tuple(map(Decimal, observed.split("|"))) == (50000, funding, paid, paid)
        with session.open(f"{api}/reports/projects/{project}.xlsx", timeout=20) as result, ZipFile(BytesIO(result.read())) as workbook:
            cells = ElementTree.fromstring(workbook.read("xl/worksheets/sheet6.xml"))
            values = {c.get("r"): Decimal(c.findtext("{*}v")) for c in cells.findall(".//{*}c")
                      if c.get("t") in (None, "n") and c.findtext("{*}v") is not None}
            assert tuple(values[a] for a in ("K9", "K10", "K15", "I13")) == (50000, funding, funding - 50000, 2500)
        print("works, funding, client balance, paid, signed position:", actual)

    receipt(20000, "R1")
    movement = post("/site-movements", projectId=project, amount=50000, currency="EGP", movementType="مصروفات",
                    description="Signed balance QA", expenseCategory="تشغيل", reference="W1", isPaid=False)["id"]
    settlement = f"/site-movements/{movement}/settlements"
    post(settlement, amount=30000, currency="EGP", paymentSource="مكتب", reference="P1")
    check(20000, 30000)
    if browser:
        engineer = post("/users", userName="engineer", email="engineer@example.test", displayName="Custody QA",
                        password=secrets.token_urlsafe(32), role="engineer")["id"]
        post(f"/users/{engineer}/projects/{project}")
        frontend = Path(__file__).resolve().parents[3] / "FrontEnd"
        context = dict(target=api.removesuffix("/api"), project=project, engineer=engineer,
                       cookies=[dict(name=c.name, value=c.value) for c in cookies])
        subprocess.run(["node", "tests/signed-cash-live.cjs"], cwd=frontend, input=json.dumps(context),
                       text=True, check=True, timeout=120)
    receipt(30000, "R2")
    check(50000, 30000)
    post(settlement, amount=20000, currency="EGP", paymentSource="مكتب", reference="P2")
    check(50000, 50000)

    project = post("/projects", name="Office funding QA", code="OFFICE", officeSharePercentage=5)["id"]
    advance = receipt(100000, "OFF-R1")

    # A transfer changes custody only after an independent reviewer approves it.
    # The temporary server is the sole target; the PostgreSQL container is removed in finally.
    engineer = post("/users", userName="transfer-engineer", email="transfer-engineer@example.test",
                    displayName="Transfer Engineer", password=secrets.token_urlsafe(24), role="engineer")["id"]
    reviewer_password = secrets.token_urlsafe(24)
    reviewer = post("/users", userName="transfer-reviewer", email="transfer-reviewer@example.test",
                    displayName="Transfer Reviewer", password=reviewer_password, role="admin")["id"]
    post(f"/users/{engineer}/projects/{project}")
    designation = request.Request(api + f"/users/{engineer}/projects/{project}/custodian", b"true",
                                  {"Content-Type": "application/json", "X-CSRF-TOKEN": csrf}, method="PUT")
    with session.open(designation, timeout=15): pass

    reviewer_cookies = CookieJar()
    reviewer_session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(reviewer_cookies))
    reviewer_session.open(api + "/account/csrf", timeout=10).close()
    reviewer_csrf = next(c.value for c in reviewer_cookies if c.name == "emg_csrf")
    def reviewer_post(path, method="POST", **payload):
        req = request.Request(api + quote(path, safe="/?=&"), json.dumps(payload).encode(), {"Content-Type": "application/json", "X-CSRF-TOKEN": reviewer_csrf}, method=method)
        with reviewer_session.open(req, timeout=15) as result:
            content = result.read()
            return json.loads(content) if content else None
    reviewer_post("/account/login", email="transfer-reviewer@example.test", password=reviewer_password)
    reviewer_changed = secrets.token_urlsafe(32)
    reviewer_post("/account/change-password", currentPassword=reviewer_password, newPassword=reviewer_changed)
    reviewer_post("/account/login", email="transfer-reviewer@example.test", password=reviewer_changed)

    transfer_path = f"/projects/{project}/custody/transfers"
    transfer = post(transfer_path, fromCustodianId=None, toCustodianId=engineer, amount=10000, currency="EGP",
                    transferDate="2026-11-30", reference="QA-TRANSFER-OUT", shortfallEvidence=None)
    try:
        post(f"/workflow/custody-transfer/{transfer['id']}/اعتماد")
        raise AssertionError("self-approval of custody transfer was accepted")
    except error.HTTPError as response:
        assert response.code == 403
    reviewer_post(f"/workflow/custody-transfer/{transfer['id']}/اعتماد")
    with session.open(api + f"/final-accounts/projects/{project}", timeout=10) as result:
        transfer_cash, = json.load(result)["confirmedCashMovements"]
    assert transfer_cash["confirmedOfficePosition"] == 90000
    positions = transfer_cash["engineerCustodyPositions"]
    assert Decimal(str(positions[str(engineer)])) == 10000
    returned = post(transfer_path, fromCustodianId=engineer, toCustodianId=None, amount=5000, currency="EGP",
                    transferDate="2026-11-30", reference="QA-TRANSFER-RETURN", shortfallEvidence=None)
    reviewer_post(f"/workflow/custody-transfer/{returned['id']}/اعتماد")
    with session.open(api + f"/final-accounts/projects/{project}", timeout=10) as result:
        positions = json.load(result)["confirmedCashMovements"][0]["engineerCustodyPositions"]
    assert Decimal(str(positions[str(engineer)])) == 5000
    cleanup = post(transfer_path, fromCustodianId=engineer, toCustodianId=None, amount=5000, currency="EGP",
                   transferDate="2026-11-30", reference="QA-TRANSFER-CLEANUP", shortfallEvidence=None)
    reviewer_post(f"/workflow/custody-transfer/{cleanup['id']}/اعتماد")
    def office_check(works, funding, position, liability):
        with session.open(f"{api}/final-accounts/projects/{project}", timeout=10) as result:
            account = json.load(result)
        cash, = account["confirmedCashMovements"]
        expected = (works, funding, funding - works, position, 0, liability, works * Decimal("0.05"))
        actual = (account["totalWorks"], account["recognizedOwnerFunding"], account["clientBalance"],
                  cash["attributedReceiptsLessExternalPayments"], cash["engineerReceipts"], account["supplierOutstanding"],
                  account["officeShareAmount"])
        if actual != expected:
            raise AssertionError(f"office oracle: got {actual}, expected {expected}")
        print("works, funding, client balance, position, engineer receipts, supplier due, accrued fee:", actual)

    office_check(0, 100000, 100000, 0)
    supplier = post("/suppliers", name="QA supplier")["id"]
    supply = post(f"/suppliers/{supplier}/supplies", projectId=project, itemName="QA materials",
                  supplyType="خامات", unit="m", quantity=1, unitPrice=40000, invoiceNumber="SUP-1")["id"]
    movement = post("/site-movements", projectId=project, amount=30000, currency="EGP", movementType="مصروفات",
                    description="Office oracle QA", expenseCategory="تشغيل", reference="OFF-W1", isPaid=False)["id"]
    office_check(70000, 100000, 100000, 40000)
    post(f"/suppliers/{supplier}/payments", projectId=project, supplyId=supply, amount=40000,
         paymentSource="مكتب", reference="SUP-P1")
    office_check(70000, 100000, 60000, 0)
    post(f"/site-movements/{movement}/settlements", amount=30000, paymentSource="مالك مباشر", reference="OFF-P2")
    office_check(70000, 130000, 60000, 0)
    post(f"/advances/{advance['id']}/allocations", amount=2000, accountCategory="المكتب", currency="EGP")
    summary_path = f"/final-accounts/projects/{project}"
    fees_path = summary_path + "/office-fee-payments"

    def fee_check(paid, direct=0):
        with session.open(api + summary_path, timeout=10) as response:
            account = json.load(response)
        fields = ("totalWorks", "recognizedOwnerFunding", "officeAllocatedFunding", "officeActualPayments",
                  "officeOutstandingAfterActual", "officeCashBalance", "ownerPaymentsIncludingFees")
        actual = tuple(account[k] for k in fields)
        expected = (70000, 130000, 2000, paid, 3500-paid, 60000-paid+direct, 130000+direct)
        assert actual == expected, (actual, expected)
        with session.open(f"{api}/reports/projects/{project}.xlsx", timeout=20) as response, ZipFile(BytesIO(response.read())) as book:
            sheet = ElementTree.fromstring(book.read("xl/worksheets/sheet6.xml"))
            numeric = {c.get("r"): Decimal(c.findtext("{*}v")) for c in sheet.findall(".//{*}c")
                       if c.get("t") in (None, "n") and c.findtext("{*}v") is not None}
            assert tuple(numeric[k] for k in ("K9", "K10", "K15", "N12", "N13")) == (70000, 130000, 60000, paid, 3500-paid)
            assert numeric["N14"] == 130000 + direct
        print("Office fee oracle", actual)

    fee_check(0)
    fee = dict(amount=1500, currency="EGP", paymentDate="2026-11-30", fundingSource="مكتب", reference="QA-FEE-1")
    payment = post(fees_path, **fee)
    fee_check(1500)
    item = f"{fees_path}/{payment['id']}"
    for amount in (1000, 4000):
        post(item, method="PUT", **(fee | {"amount": amount}))
        fee_check(amount)
    post(item, method="DELETE")
    fee_check(0)
    direct_fee = fee | {"fundingSource": "مالك مباشر", "reference": "QA-FEE-DIRECT"}
    item = fees_path + "/" + str(post(fees_path, **direct_fee)["id"])
    fee_check(1500, 1500)
    post(item, method="PUT", **(direct_fee | {"amount": 1000}))
    fee_check(1000, 1000)
    post(item, method="DELETE")
    fee_check(0)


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
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            port = listener.getsockname()[1]
        origin = f"http://127.0.0.1:{port}"
        os.environ.update({
            "ASPNETCORE_ENVIRONMENT": "Development", "DOTNET_ENVIRONMENT": "Development",
            "ASPNETCORE_URLS": origin, "Database__ApplyMigrations": "true",
            "ConnectionStrings__EmgDb": f"Host=127.0.0.1;Port={db_port};Database={identity};Username=postgres;Password={os.environ['POSTGRES_PASSWORD']}",
            "Security__BootstrapAdmin__Enabled": "true", "Security__BootstrapAdmin__UserName": "qa-admin",
            "Security__BootstrapAdmin__DisplayName": "QA", "Security__BootstrapAdmin__Email": "qa@example.test",
            "Security__BootstrapAdmin__Password": secrets.token_urlsafe(32),
        })
        with tempfile.TemporaryDirectory() as temp:
            server = subprocess.Popen(["dotnet", str(dll)], cwd=temp, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
            try:
                for _ in range(100):
                    if server.poll() is not None:
                        raise RuntimeError("QA server exited during startup")
                    try:
                        with request.urlopen(origin + "/api/health", timeout=1):
                            break
                    except error.URLError:
                        pass
                    time.sleep(0.3)
                else:
                    raise RuntimeError("QA health check timed out")
                verify(origin + "/api", container, database, options.browser)
            finally:
                server.terminate()
                server.wait(timeout=20)
    finally:
        docker("stop", container)


if __name__ == "__main__":
    main()
