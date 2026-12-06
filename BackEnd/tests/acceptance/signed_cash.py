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

    # Authorized custody transfers post directly after project, endpoint and balance checks.
    # The temporary server is the sole target; the PostgreSQL container is removed in finally.
    engineer = post("/users", userName="transfer-engineer", email="transfer-engineer@example.test",
                    displayName="Transfer Engineer", password=secrets.token_urlsafe(24), role="engineer")["id"]
    post(f"/users/{engineer}/projects/{project}")
    designation = request.Request(api + f"/users/{engineer}/projects/{project}/custodian", b"true",
                                  {"Content-Type": "application/json", "X-CSRF-TOKEN": csrf}, method="PUT")
    with session.open(designation, timeout=15): pass

    reviewer_password = secrets.token_urlsafe(24)
    reviewer = post("/users", userName="transfer-reviewer", email="transfer-reviewer@example.test",
                    displayName="Transfer Reviewer", password=reviewer_password, role="admin")["id"]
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
    with session.open(api + f"/final-accounts/projects/{project}", timeout=10) as result:
        transfer_cash, = json.load(result)["confirmedCashMovements"]
    assert transfer_cash["confirmedOfficePosition"] == 90000
    positions = transfer_cash["engineerCustodyPositions"]
    assert Decimal(str(positions[str(engineer)])) == 10000
    returned = post(transfer_path, fromCustodianId=engineer, toCustodianId=None, amount=5000, currency="EGP",
                    transferDate="2026-11-30", reference="QA-TRANSFER-RETURN", shortfallEvidence=None)
    with session.open(api + f"/final-accounts/projects/{project}", timeout=10) as result:
        positions = json.load(result)["confirmedCashMovements"][0]["engineerCustodyPositions"]
    assert Decimal(str(positions[str(engineer)])) == 5000
    cleanup = post(transfer_path, fromCustodianId=engineer, toCustodianId=None, amount=5000, currency="EGP",
                   transferDate="2026-11-30", reference="QA-TRANSFER-CLEANUP", shortfallEvidence=None)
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

    # PRO-04 receipt/allocation lifecycle: exercise the real PostgreSQL API
    # without reclassifying historical rows or creating a second ledger.
    receipt_lifecycle_project = post("/projects", name="Receipt lifecycle QA", code="RECEIPT-LC", officeSharePercentage=5)["id"]
    receipt_lifecycle_advance = post("/advances", projectId=receipt_lifecycle_project, amount=200000,
                                     currency="EGP", receivingCustody="office", reference="PRO04-RCPT")
    lifecycle_movement = post("/site-movements", projectId=receipt_lifecycle_project, amount=40000,
                              currency="EGP", movementType="مصروفات", description="Receipt lifecycle spending",
                              expenseCategory="تشغيل", reference="PRO04-SPEND", isPaid=False)["id"]
    post(f"/site-movements/{lifecycle_movement}/settlements", amount=40000, currency="EGP",
         paymentSource="مكتب", reference="PRO04-SPEND-PAY")
    preview = post(f"/transactions/advance-payment/{receipt_lifecycle_advance['id']}/impact-preview",
                   values={"Amount": 180000}, reason="PRO-04 receipt correction preview")
    assert Decimal(str(preview["originalAmount"])) == Decimal("200000")
    assert Decimal(str(preview["proposedAmount"])) == Decimal("180000")
    post(f"/transactions/advance-payment/{receipt_lifecycle_advance['id']}", method="PUT",
         values={"Amount": 180000}, reason="PRO-04 receipt correction", previewStateVersion=preview["stateVersion"])
    lifecycle_summary = get(f"/final-accounts/projects/{receipt_lifecycle_project}")
    assert Decimal(str(lifecycle_summary["recognizedOwnerFunding"])) == Decimal("180000")
    assert Decimal(str(lifecycle_summary["officeCashBalance"])) == Decimal("140000")

    allocation_receipt = post("/advances", projectId=receipt_lifecycle_project, amount=100000,
                              currency="EGP", receivingCustody="office", reference="PRO04-ALLOC")
    allocation = post(f"/advances/{allocation_receipt['id']}/allocations", amount=40000,
                      accountCategory="المكتب", currency="EGP")
    allocation_path = f"/advances/{allocation_receipt['id']}/allocations/{allocation['id']}"
    post(allocation_path, method="PUT", amount=25000, accountCategory="المكتب", notes="PRO-04 allocation correction")
    post(allocation_path, method="DELETE", reason="PRO-04 allocation cancellation")
    allocation_details = get(f"/advances/{allocation_receipt['id']}")
    assert not any(item.get("id") == allocation["id"] and item.get("status") == "فعّال"
                   for item in allocation_details.get("allocations", []))
    print("PRO-04 receipt/allocation PostgreSQL lifecycle: PASS")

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
    post(item, method="DELETE", reason="QA office fee cancellation")
    fee_check(0)
    direct_fee = fee | {"fundingSource": "مالك مباشر", "reference": "QA-FEE-DIRECT"}
    item = fees_path + "/" + str(post(fees_path, **direct_fee)["id"])
    fee_check(1500, 1500)
    post(item, method="PUT", **(direct_fee | {"amount": 1000}))
    fee_check(1000, 1000)
    post(item, method="DELETE", reason="QA direct owner office fee cancellation")
    fee_check(0)


    project = post("/projects", name="Engineer custody oracle", code="ORACLE-B", officeSharePercentage=5)["id"]
    post(f"/users/{engineer}/projects/{project}")
    with session.open(request.Request(api + f"/users/{engineer}/projects/{project}/custodian", b"true",
                      {"Content-Type": "application/json", "X-CSRF-TOKEN": csrf}, method="PUT")): pass

    def balances(works, funding, office, held):
        account = get(f"/final-accounts/projects/{project}")
        cash, = account["confirmedCashMovements"]
        actual = (account["totalWorks"], account["recognizedOwnerFunding"], account["clientBalance"],
                  account["officeCashBalance"], cash["confirmedEngineerPosition"], cash["engineerCustodyPositions"][str(engineer)],
                  account["totalConfirmedProjectCash"], account["officeShareAmount"])
        expected = (works, funding, funding-works, office, held, held, office+held, Decimal(".05")*works)
        assert actual == expected, (actual, expected)
        print("Oracle B", actual)

    def transfer(sender, recipient, amount, reference):
        post(f"/projects/{project}/custody/transfers", fromCustodianId=sender, toCustodianId=recipient,
             amount=amount, currency="EGP", transferDate="2026-11-30", reference=reference)

    receipt(80000, "B-office")
    post("/advances", projectId=project, receivingCustody="engineer", receivingCustodianId=engineer,
         amount=20000, currency="EGP", reference="B-engineer")
    transfer(None, engineer, 10000, "B-transfer")
    balances(0, 100000, 70000, 30000)
    custody = dict(payingCustodianId=engineer, financedAmount=0)
    def engineer_payment(module, entity, endpoint, **fields):
        if not browser:
            post(endpoint, amount=5000, paymentSource="مهندس", reference="B-" + module, custody=custody, **fields)
            return
        config = dict(context, project=project, engineer=engineer, payment=dict(module=module, id=entity, endpoint=endpoint))
        subprocess.run(["node","tests/signed-cash-live.cjs"], cwd=frontend, input=json.dumps(config),
                       text=True, check=True, timeout=120)
    supplier = post("/suppliers", name="Oracle B supplier")["id"]
    supply = post(f"/suppliers/{supplier}/supplies", projectId=project, itemName="Materials", supplyType="خامات",
                  unit="m", quantity=1, unitPrice=30000, invoiceNumber="B-material")["id"]
    supplier_path = f"/suppliers/{supplier}/payments"
    post(supplier_path, projectId=project, supplyId=supply, amount=25000, paymentSource="مكتب", reference="B-S-office")
    engineer_payment("supplier", supplier, supplier_path, projectId=project, supplyId=supply)
    assert get(f"/final-accounts/projects/{project}")["supplierOutstanding"] == 0
    balances(30000, 100000, 45000, 25000)
    contractor = post("/contractors", name="Oracle B contractor")["id"]
    contract = post(f"/contractors/{contractor}/contracts", projectId=project, contractNumber="B-1", currency="EGP")["id"]
    item = post(f"/contractors/contracts/{contract}/items", description="Installation", unit="m", approvedQuantity=1, unitRate=5000)["id"]
    work = post("/site-movements", projectId=project, contractorId=contractor, currency="EGP", movementType="مصروفات",
                description="Installation", expenseCategory="تشغيل", unit="m", quantity=1, unitPrice=5000, isPaid=False)["id"]
    assert any(r["sourceEntityId"] == work and r["sourceEntityType"] == "site-movement" and not r["alreadyUsed"]
               for r in get(f"/contractors/contracts/{contract}/eligible-work"))
    line = dict(contractItemId=item, sourceEntityType="site-movement", sourceEntityId=work, quantity=1, unitRate=5000, sourceReference="B-install")
    statement = post("/contractors/statements/draft", projectId=project, contractorId=contractor, contractId=contract,
                     periodFrom="2026-11-01", periodTo="2026-11-30", currency="EGP", lines=[line])
    sid = statement["id"]
    for actor, action in [(post,"إرسال"), (reviewer_post,"اعتماد"), (reviewer_post,"ترحيل")]:
        actor(f"/workflow/contractor-statement/{sid}/{action}", notes="Oracle B")
    assert statement["grossAmount"] == statement["netAmount"] == 5000
    balances(35000, 100000, 45000, 25000)
    engineer_payment("contractor", contractor, f"/contractors/{contractor}/payments", projectId=project,
                     contractorStatementId=sid, currency="EGP")
    assert get(f"/contractors/statements?projectId={project}")[0]["netAmount"] == 0
    movement = post("/site-movements", projectId=project, amount=35000, currency="EGP", movementType="مصروفات",
                    description="General", expenseCategory="تشغيل", reference="B-general", isPaid=False)["id"]
    engineer_payment("site", movement, f"/site-movements/{movement}/settlements")
    post(f"/site-movements/{movement}/settlements", amount=30000, paymentSource="مالك مباشر", reference="B-owner")
    assert get(f"/site-movements/{movement}")["outstandingAmount"] == 0
    balances(70000, 130000, 45000, 15000)
    transfer(engineer, None, 5000, "B-return")
    balances(70000, 130000, 50000, 10000)
    def numeric_cells(path, sheet):
        with session.open(api + path, timeout=20) as response, ZipFile(BytesIO(response.read())) as book:
            rows = ElementTree.fromstring(book.read(f"xl/worksheets/sheet{sheet}.xml"))
            return {c.get("r"): Decimal(c.findtext("{*}v")) for c in rows.findall(".//{*}c")
                    if c.get("t") in (None, "n") and c.findtext("{*}v") is not None}

    financials = numeric_cells(f"/reports/projects/{project}.xlsx", 6)
    assert tuple(financials[k] for k in ("K9","K10","K15","I13")) == (70000,130000,60000,3500)
    legacy = post("/projects", name="Default office policy QA", code="QA-DEFAULT-OFFICE", officeSharePercentage=20)["id"]
    default_receipt = post("/advances", projectId=legacy, amount=50000, currency="EGP", reference="QA-default-office")
    assert (default_receipt["receivingCustody"], default_receipt["receivingCustodyBasis"]) == ("office", "policy_default")
    try:
        post("/advances", projectId=legacy, amount=50000, currency="EGP", reference="QA-default-office")
    except error.HTTPError as exc:
        assert exc.code in (400, 409)
    else:
        raise AssertionError("Duplicate default receipt reference accepted")
    try:
        post("/advances", projectId=legacy, amount="50000.001", currency="EGP", reference="QA-default-precision")
    except error.HTTPError as exc:
        assert exc.code == 400
    else:
        raise AssertionError("Over-precision default receipt accepted")
    post("/site-movements", projectId=legacy, amount=50000, currency="EGP", movementType="وارد",
         description="QA legacy owner payment", fundingSource="مالك مباشر")
    post("/site-movements", projectId=legacy, amount=39223, movementType="مصروفات",
         expenseCategory="تشغيل", description="QA site work")
    post(f"/suppliers/{supplier}/supplies", projectId=legacy, itemName="QA materials", supplyType="خامات",
         unit="m", quantity=1, unitPrice=15000, invoiceNumber="QA-unattributed-materials")
    summary = get(f"/final-accounts/projects/{legacy}")
    assert (summary["totalWorks"], summary["recognizedOwnerFunding"], summary["clientBalance"],
            summary["netBeforeOfficeShare"]) == (54223, 100000, 45777, 15000)
    cash, = summary["confirmedCashMovements"]
    assert (cash["unattributedReceipts"], cash["confirmedOfficePosition"], cash["confirmedEngineerPosition"],
            summary["officeCashExpectation"]) == (0, 50000, 0, 50000)
    path = f"/reports/projects/{legacy}.xlsx"
    cells = numeric_cells(path, 6)
    assert tuple(cells[k] for k in ("K9","K10","K15","H13","I13","N12","N13")) == (
        54223, 100000, 45777, Decimal(".2"), Decimal("10844.60"), 0, Decimal("10844.60"))
    with session.open(api + path, timeout=20) as response, ZipFile(BytesIO(response.read())) as book:
        sheet = ElementTree.fromstring(book.read("xl/worksheets/sheet6.xml"))
        assert sheet.find(".//{*}c[@r='J15']/{*}is/{*}t").text == "رصيد العميل"
    statement_cells = numeric_cells(f"/contractors/statements/{sid}.xlsx", 1)
    assert tuple(statement_cells[k] for k in ("D9","F9","G9","B11","B12")) == (1,5000,5000,5000,0)
    for table in ("supplier_payments", "contractor_payments", "site_movement_settlements"):
        sql = f'''SELECT count(*), sum("Amount") FROM {table} WHERE "ProjectId"={project}
                  AND "PayingCustodianId"={engineer} AND "PaymentSource"='مهندس' AND "Status"='مرحّل' '''
        count, value = docker("exec", container, "psql", "-U", "postgres", "-d", database, "-Atc", sql).split("|")
        assert (int(count), Decimal(value)) == (2 if browser else 1, 5000)

    if browser:
        # Isolated foreign-currency receipts exercise reporting filters only;
        # accepted EGP Oracle B balances remain unchanged.
        post("/advances", projectId=project, receivingCustody="office", amount=1200,
             currency="USD", reference="B-report-USD")
        post(f"/final-accounts/projects/{project}/office-fee-payments", amount=900,
             currency="EUR", paymentDate="2026-11-30", fundingSource="مكتب",
             reference="B-report-EUR")
        frontend = Path(__file__).resolve().parents[3] / "FrontEnd"
        artifact_dir = os.environ.get("EMG_QA_ARTIFACTS")
        if artifact_dir:
            Path(artifact_dir).mkdir(parents=True, exist_ok=True)
        context = dict(target=api.removesuffix("/api"), project=project,
                       cookies=[dict(name=c.name, value=c.value) for c in cookies],
                       expected={"USD": 1200, "EUR": 900})
        subprocess.run(["node", "tests/reporting-currency-live.cjs"], cwd=frontend,
                       input=json.dumps(context), text=True, check=True, timeout=180)

    def engineer_receipt(amount, ref):
        post("/advances", projectId=project, receivingCustody="engineer", receivingCustodianId=engineer,
             amount=amount, currency="EGP", reference=ref)

    def new_project(code):
        pid = post("/projects", name=code, code=code, officeSharePercentage=5)["id"]
        post(f"/users/{engineer}/projects/{pid}")
        with session.open(request.Request(api + f"/users/{engineer}/projects/{pid}/custodian", b"true",
                          {"Content-Type":"application/json","X-CSRF-TOKEN":csrf}, method="PUT")): pass
        return pid

    for alternative in ("receipt","transfer"):
        project = new_project("short-" + alternative)
        engineer_receipt(10000, "initial")
        movement = post("/site-movements", projectId=project, amount=15000, currency="EGP", movementType="مصروفات",
                        description="Credit", expenseCategory="تشغيل", isPaid=False)["id"]
        path = f"/site-movements/{movement}/settlements"
        post(path, amount=10000, paymentSource="مهندس", custody=custody, reference="partial")
        balances(15000,10000,0,0)
        try:
            post(path, amount=5000, paymentSource="مهندس", custody=custody, reference="excess")
        except error.HTTPError as exc:
            assert exc.code in (400,409)
        else:
            raise AssertionError("Empty custody accepted")
        assert get(f"/site-movements/{movement}")["outstandingAmount"] == 5000
        if alternative == "receipt":
            engineer_receipt(5000,"additional")
        else:
            receipt(5000,"office")
            transfer(None, engineer, 5000,"additional")
        post(path, amount=5000, paymentSource="مهندس", custody=custody, reference="finish")
        balances(15000,15000,0,0)

    from concurrent.futures import ThreadPoolExecutor
    from threading import Barrier
    project = new_project("race")
    engineer_receipt(5000,"race-funding")
    supply = post(f"/suppliers/{supplier}/supplies", projectId=project, itemName="Race", supplyType="خامات",
                  unit="m", quantity=1, unitPrice=4000, invoiceNumber="race")["id"]
    movement = post("/site-movements", projectId=project, amount=4000, currency="EGP", movementType="مصروفات",
                    description="Race", expenseCategory="تشغيل", isPaid=False)["id"]
    barrier = Barrier(2)
    def spend(pair):
        path, extra = pair
        barrier.wait(timeout=10)
        try:
            post(path, amount=4000, paymentSource="مهندس", custody=custody, reference="race-" + path.split("/")[-2], **extra)
            return 200
        except error.HTTPError as exc:
            return exc.code
    with ThreadPoolExecutor(2) as pool:
        results = list(pool.map(spend, [(f"/suppliers/{supplier}/payments", dict(projectId=project,supplyId=supply)),
                                       (f"/site-movements/{movement}/settlements", {})]))
    print("Concurrent supplier/site HTTP statuses", results)
    balances(8000,5000,0,1000)
    assert sorted(results) in ([200,400],[200,409]), results
    engineer_receipt(4000,"race-top-up")
    pending = post(f"/projects/{project}/custody/transfers", fromCustodianId=engineer, toCustodianId=None,
                   amount=4000, currency="EGP", transferDate="2026-11-30", reference="race-return")
    another = post("/site-movements", projectId=project, amount=4000, currency="EGP", movementType="مصروفات",
                   description="Transfer race", expenseCategory="تشغيل", isPaid=False)["id"]
    def approve():
        barrier.wait(timeout=10)
        try:
            reviewer_post(f"/workflow/custody-transfer/{pending['id']}/اعتماد")
            return 200
        except error.HTTPError as exc:
            return exc.code
    with ThreadPoolExecutor(2) as pool:
        approval = pool.submit(approve)
        payment = pool.submit(spend, (f"/site-movements/{another}/settlements", {}))
        codes = approval.result(), payment.result()
    print("Concurrent approval/site HTTP statuses", codes)
    # The transfer is already effective; its legacy approval endpoint must not
    # be required for the office balance to receive the returned custody.
    balances(12000,9000,4000,1000)
    assert codes[0] in (400, 409) and codes[1] in (200, 409), codes
    project = new_project("corrections")
    engineer_receipt(5000,"correction-funds")
    def reject(action):
        try:
            action()
        except error.HTTPError as exc:
            assert exc.code in (400,403,404,409,422), exc.code
        else:
            raise AssertionError("Invalid payment accepted")
    mid = post("/site-movements", projectId=project, amount=3000, currency="EGP", movementType="مصروفات",
               description="Correction QA", expenseCategory="تشغيل", isPaid=False)["id"]
    cmid = post("/site-movements", projectId=project, contractorId=contractor, counterpartyType="مقاول", amount=3000, currency="EGP", movementType="مصروفات",
                description="Contractor Correction QA", expenseCategory="تشغيل", isPaid=False)["id"]
    for module in ("site-settlement","contractor-payment","supplier-payment"):
        if module == "site-settlement":
            path, fields = f"/site-movements/{mid}/settlements", {}
        elif module == "contractor-payment":
            path, fields = f"/contractors/{contractor}/payments", dict(projectId=project, currency="EGP", siteMovementId=cmid)
        else:
            path, fields = supplier_path, dict(projectId=project)
        for invalid in [dict(payingCustodianId=reviewer), dict(custody, financedAmount=1)]:
            reject(lambda: post(path, amount=2000,paymentSource="مهندس",custody=invalid, **fields))
        pid = post(path, amount=2000, paymentSource="مهندس", custody=custody, **fields)["id"]
        correction = f"/transactions/{module}/{pid}"
        def correct(amount):
            try:
                post(correction, method="PUT", values=dict(Amount=amount), reason="Custody QA")
            except error.HTTPError:
                raise
        correct(1000)
        balances(6000,5000,0,4000)
        reject(lambda: correct(6000))
        post(correction, method="DELETE", reason="Custody QA cancellation")
        balances(6000,5000,0,5000)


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
