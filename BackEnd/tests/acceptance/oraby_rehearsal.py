"""Rehearse the reviewed project-84 replacement on an offline, disposable PostgreSQL copy.

Requires openpyxl, a restored database named oraby_rehearsal, Docker network none,
a tmpfs database directory, and the explicit emg.task=oraby-98f9 container label.
Source values are never written to the repository or printed.
"""
import argparse
from datetime import datetime
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import subprocess

import openpyxl

SOURCE = "4b79ca1488724aeedf08f5b9dc3d00ab7d39f84de8e614b3ef586c2825e6a9c8"
SECTIONS = dict(zip(
    ["خاص باعمال الموقع", "اعمال الجبس", "اعمال السباكه", "اعمال الكهرباء", "اعمال المحاره", "اعمال ارضيات"],
    ["أعمال الموقع", "الجبس", "السباكة", "الكهرباء", "المحارة", "الأرضيات"], strict=True))
TOTALS = list(map(Decimal, ["46170", "60800", "150986", "71416.50", "8000", "164999.576"]))


def source_rows(path):
    if hashlib.sha256(path.read_bytes()).hexdigest() != SOURCE:
        raise ValueError("Source fingerprint differs from the reviewed workbook")
    book = openpyxl.load_workbook(path, data_only=True)
    works, funding = [], []
    for (sheet, category), expected in zip(SECTIONS.items(), TOTALS, strict=True):
        total = Decimal(0)
        for row in book[sheet].iter_rows(min_row=10, max_col=11):
            number, date, item, party, unit, rate, previous, current, quantity, cached, paid = (c.value for c in row)
            if not isinstance(number, int) or not item:
                continue
            amount = None
            if rate is not None and quantity is not None:
                amount = Decimal(str(rate)) * Decimal(str(quantity))
                if abs(amount - Decimal(str(cached))) > Decimal(".000001"):
                    raise ValueError(f"Work calculation differs at {sheet}!{row[9].coordinate}")
                total += amount
            works.append(dict(sheet=sheet, category=category, row=row[0].row, cell=row[9].coordinate,
                              item=item, party=party or "", unit=unit or "", rate=rate, previous=previous,
                              current=current, quantity=quantity, cached=cached, paid=paid,
                              value=str(amount) if amount is not None else None,
                              date=date.isoformat() if isinstance(date, datetime) else None))
        if total != expected:
            raise ValueError(f"Unexpected section control in {sheet}")
    sheet = book["دفعات تحت الحساب"]
    categories = ["أعمال الموقع", "الجبس", "المحارة", "الأرضيات", "الكهرباء", "السباكة", "المكتب"]
    for row in sheet.iter_rows(min_row=4, max_row=23, max_col=11):
        for index in [1, 2, 3, 4, 5, 6, 7, 9]:
            cell = row[index]
            if not cell.value:
                continue
            main = index == 9
            funding.append(dict(sheet=sheet.title, row=cell.row, cell=cell.coordinate, amount=cell.value,
                                category="دفعات رئيسية" if main else categories[index-1],
                                basis="owner_confirmed_work_funding" if main else "project_allocation",
                                note=(row[10 if main else 8].value or "")))
    for basis, expected in [("project_allocation", "499202.50"), ("owner_confirmed_work_funding", "495673")]:
        if sum(Decimal(str(r["amount"])) for r in funding if r["basis"] == basis) != Decimal(expected):
            raise ValueError(f"Funding source control differs for {basis}")
    return works, funding


def run(container, path):
    meta = json.loads(subprocess.check_output(["docker", "inspect", container]))[0]
    if (meta["HostConfig"]["NetworkMode"] != "none" or
        meta["Config"]["Labels"].get("emg.task") != "oraby-98f9" or
        "/var/lib/postgresql/data" not in meta["HostConfig"]["Tmpfs"]):
        raise ValueError("Expected a labelled offline tmpfs rehearsal container")
    def sql(statement):
        cmd = ["docker", "exec", "-i", meta["Id"], "psql", "-XqAt", "-v", "ON_ERROR_STOP=1",
               "-U", "emg", "-d", "oraby_rehearsal"]
        return subprocess.run(cmd, input=statement.encode(), check=True, stdout=subprocess.PIPE).stdout.decode().strip()

    if sql('select current_database(), (select "Code" from projects where "Id"=84)') != "oraby_rehearsal|oraby":
        raise ValueError("Database or project identity mismatch")
    works, funding = source_rows(path)
    def data(rows):
        return "convert_from(decode('" + json.dumps(rows).encode().hex() + "','hex'),'UTF8')::jsonb"
    already = sql(f"""select count(*) from historical_import_batches where "ProjectId"=84 and "SourceSha256"='{SOURCE}'""")
    if already == "1":
        print("Source batch already applied once")
        return
    # Only this known experimental inventory can be superseded. Preserve IDs, references and dependencies.
    result = sql(rf"""
BEGIN ISOLATION LEVEL SERIALIZABLE;
SELECT pg_advisory_xact_lock(84);
DO $$ BEGIN
 IF (select count(*) from historical_import_batches where "ProjectId"=84) <> 0 OR
    (select count(*) from site_movements where "ProjectId"=84) <> 4 OR
    (select count(*) from finishing_records where "ProjectId"=84) <> 5 OR
    (select count(*) from advance_payments where "ProjectId"=84) <> 1 OR
    (select "OfficeSharePercentage" from projects where "Id"=84) <> 20 THEN
    RAISE EXCEPTION 'Rehearsal inventory differs';
 END IF;
END $$;
INSERT INTO users ("UserName","Email","DisplayName","PasswordHash","IsActive","MustChangePassword","CreatedAtUtc")
VALUES ('offline-oraby-rehearsal','offline-oraby@invalid.test','Offline rehearsal','',false,false,now()) RETURNING "Id" as actor \gset
INSERT INTO historical_import_batches ("ProjectId","SourceSha256","SourceFileName","MappingVersion","Status","SourceApprovalReference","CreatedByUserId","CreatedAtUtc","PostedAtUtc","Version")
VALUES (84,'{SOURCE}','عرابي.xlsx','oraby-reviewed-v1','POSTED','Owner confirmed J4:J8 as work funding; custody unverified; isolated rehearsal',:actor,now(),now(),1) RETURNING "Id" as batch \gset
INSERT INTO historical_import_audit_events ("BatchId","ActorUserId","Action","DetailsJson","CreatedAtUtc")
SELECT :batch,:actor,'EXPERIMENTAL_ROWS_SUPERSEDED',jsonb_build_object(
  'site',(select jsonb_agg(to_jsonb(s)) from site_movements s where "ProjectId"=84),
  'finishing',(select jsonb_agg(to_jsonb(s)) from finishing_records s where "ProjectId"=84),
  'advances',(select jsonb_agg(to_jsonb(s)) from advance_payments s where "ProjectId"=84),
  'project',(select to_jsonb(p) from projects p where "Id"=84))::text,now();
UPDATE site_movements SET "Status"='ملغى' WHERE "ProjectId"=84;
UPDATE finishing_records SET "Status"='ملغى' WHERE "ProjectId"=84;
UPDATE advance_payments SET "Status"='ملغى' WHERE "ProjectId"=84;
UPDATE projects SET "OfficeSharePercentage"=5,"ProjectType"='Finishing' WHERE "Id"=84 AND "Code"='oraby';
INSERT INTO project_work_categories ("ProjectId","Name","Classification","IsActive","CreatedByUserId","CreatedAtUtc")
SELECT 84,s,CASE WHEN s='أعمال الموقع' THEN s ELSE 'التشطيبات' END,true,:actor,now()
FROM jsonb_array_elements_text({data(list(SECTIONS.values()))}) s;
CREATE TEMP TABLE work ON COMMIT DROP AS SELECT r FROM jsonb_array_elements({data(works)}) r;
INSERT INTO historical_work_lines ("BatchId","Sheet","Cell","SourceRow","Family","Category","Basis","Amount","Currency","WorkDate","Description","Unit","Quantity","Rate","Party","SourceJson")
SELECT :batch,r->>'sheet',r->>'cell',(r->>'row')::int,CASE WHEN r->>'category'='أعمال الموقع' THEN 'site' ELSE 'finishing' END,
r->>'category','source_work_amount',round((r->>'value')::numeric,2),'EGP',(r->>'date')::timestamptz,r->>'item',r->>'unit',(r->>'quantity')::numeric,
(r->>'rate')::numeric,r->>'party',r::text FROM work WHERE r->>'value' IS NOT NULL;
INSERT INTO historical_import_records ("BatchId","DeterministicIdentity","SectionId","SheetName","SourceCoordinate","SourceCellsJson","MappingFamily","MappingVersion","BusinessEventType","OriginalAmount","Currency","SemanticValidationState","LifecycleStatus","IsSummary","IsDuplicateCandidate","EligibleForPosting","ValueFingerprint","ExclusionReason","CreatedAtUtc")
SELECT :batch,md5('{SOURCE}'||(r->>'sheet')||(r->>'cell')),r->>'category',r->>'sheet',r->>'cell',r::text,'F05_FINISHING','oraby-reviewed-v1','unpriced_work',NULL,'EGP','MISSING_RATE','REVIEW_REQUIRED',false,false,false,md5(r::text),'Missing unit rate in source',now()
FROM work WHERE r->>'value' IS NULL;
INSERT INTO historical_funding_lines ("BatchId","Sheet","Cell","SourceRow","Stream","Basis","Category","Currency","Amount","Narrative","SourceJson")
SELECT :batch,r->>'sheet',r->>'cell',(r->>'row')::int,CASE WHEN r->>'basis'='project_allocation' THEN 'allocation' ELSE 'main' END,
r->>'basis',r->>'category','EGP',(r->>'amount')::numeric,r->>'note',r::text FROM jsonb_array_elements({data(funding)}) r;
DO $$ BEGIN IF (select sum("Amount") from historical_work_lines where "BatchId"=(select "Id" from historical_import_batches where "ProjectId"=84)) <> 502372.08 THEN
 RAISE EXCEPTION 'Canonical work control differs'; END IF; END $$;
COMMIT;
SELECT "Category",sum("Amount") FROM historical_work_lines WHERE "BatchId"=:batch GROUP BY 1 ORDER BY 1;
""")
    print(result)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("container")
    parser.add_argument("workbook", type=Path)
    args = parser.parse_args()
    run(args.container, args.workbook)
