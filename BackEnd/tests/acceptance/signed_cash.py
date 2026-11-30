"""Run the signed EGP cash regression against a new local disposable PostgreSQL server."""
import os
from pathlib import Path
import secrets
import socket
import subprocess
import tempfile
import time

import json
from http.cookiejar import CookieJar
from urllib import request, error
from decimal import Decimal
from io import BytesIO
from xml.etree import ElementTree
from zipfile import ZipFile


def docker(*args):
    return subprocess.check_output(["docker", *args], text=True).strip()


def verify(api, container, database):
    cookies = CookieJar()
    session = request.build_opener(request.ProxyHandler({}), request.HTTPCookieProcessor(cookies))
    session.open(api + "/account/csrf", timeout=10).close()
    csrf = next(c.value for c in cookies if c.name == "emg_csrf")

    def post(path, **payload):
        req = request.Request(api + path, json.dumps(payload).encode(), {"Content-Type": "application/json", "X-CSRF-TOKEN": csrf})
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
        post("/advances", projectId=project, amount=amount, currency="EGP", receivingCustody="office", reference=reference)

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
    receipt(30000, "R2")
    check(50000, 30000)
    post(settlement, amount=20000, currency="EGP", paymentSource="مكتب", reference="P2")
    check(50000, 50000)


def main():
    dll = Path(__file__).resolve().parents[2] / "src/EMG.WebApi/bin/Debug/net10.0/EMG.WebApi.dll"
    if not dll.is_file():
        raise SystemExit("Build EMG.WebApi in Debug before running this test")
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
                verify(origin + "/api", container, database)
            finally:
                server.terminate()
                server.wait(timeout=20)
    finally:
        docker("stop", container)


if __name__ == "__main__":
    main()
