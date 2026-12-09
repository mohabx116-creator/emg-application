# HOTFIX-02 — Comprehensive Oraby Final Excel Reconciliation & Idempotent Import Plan

> **Mode:** STRICTLY READ-ONLY AUDIT — **NO LIVE BUSINESS DATA HAS BEEN MODIFIED.**
> **Authoritative Business Source:** `C:\Users\pc\Desktop\شيت عرابي نهائي.xlsx` (51,122 bytes, modified `2026-12-08 01:49:43`)
> **LIVE Database Inspected:** `srv2193601` (`emg-dep03b-postgres-1`, DB `emg`, Project `84` — `تشطيب فيلا عرابي` / `oraby`)

## 1. Executive Reconciliation Summary

| Dimension | Authoritative Excel Value | Current LIVE DB Value | Difference | Status / Action Required |
|---|---:|---:|---:|---|
| Recognized Works (`خاص باعمال الموقع`) | `71,620.000 EGP` (14 rows) | `71,620.00 EGP` (14 `site_movements`) | `0.00` | Amounts match; **0/14 linked to `SupplierId`/`ContractorId`** |
| Recognized Works (5 Finishing Sheets) | `457,202.076 EGP` (31 rows) | `457,202.08 EGP` (28 `finishing_records`) | `+0.004` (2dp) | Amounts match (3 plumbing return/extra rows netted into 2 rows); **0/28 linked to `SupplierId`/`ContractorId`** |
| **Total Recognized Works** | **`528,822.076 EGP`** | **`528,822.08 EGP`** | **`+0.004`** | **Numeric parity confirmed** |
| Main Owner Receipts (`دفعات تحت الحساب`) | `559,403.00 EGP` (8 receipts) | `559,403.00 EGP` (8 `advance_payments`) | `0.00` | **Numeric parity confirmed** |
| Section-Level Paid / Allocated | `527,652.50 EGP` | `0.00 EGP` in `supplier_payments` / `contractor_payments` / `site_movement_settlements` | `-527,652.50` | **Party settlements not yet backfilled** (owner decision required) |
| Active Linked Parties on Project 84 | **15 distinct names** (Col D) | **0 linked** (2 exist globally: `1209:ايهاب الكهربائي`, `187:محمد السباك`; 13 missing) | `-15` | **Causes empty Supplier/Contractor Accounts on Project 84** |
| Currency Separation | 100% `EGP` (no USD rows) | 100% `EGP` | `0` | Verified |
| Cancelled LIVE Operations (Preserved) | N/A | 1 cancelled `site_movement` (`#15608`, `25,000 EGP`, `ملغى`) | N/A | Preserve as cancelled audit history; never delete |

## 2. Complete 15-Party Audit & Conflict/Duplicate Risk Matrix

| # | Excel Col-D Name | Sheets | Rows | Works (EGP) | Col-K Paid (EGP) | LIVE Match | Conflict / Duplicate Risk | Proposed Classification (Owner Decision) |
|---:|---|---|---:|---:|---:|---|---|---|
| 1 | `أبو سمير` | اعمال المحاره | 1 | 9,000.00 | 8,000.00 | MISSING | Partial overlap: SUP#1212 `سمير` | Confirm Contractor vs Supplier |
| 2 | `احمد عودة` | خاص باعمال الموقع | 5 | 44,950.00 | 44,950.00 | MISSING | Partial overlap: SUP#1303 `احمد` | Shared Supplier |
| 3 | `الأمن` | اعمال السباكه | 1 | 100.00 | 100.00 | MISSING | None (new entity) | Partyless expense (or Supplier if desired) |
| 4 | `السلاب` | اعمال ارضيات, اعمال السباكه | 3 | 203,999.58 | 203,999.58 | MISSING | None (new entity) | Shared Supplier |
| 5 | `السويدي` | اعمال الكهرباء | 3 | 13,431.50 | 13,431.50 | MISSING | None (new entity) | Shared Supplier |
| 6 | `العاصمة للتوريدات` | اعمال الكهرباء | 1 | 5,755.00 | 5,755.00 | MISSING | Partial overlap: SUP#1279 `توريدات` | Shared Supplier |
| 7 | `ايهاب الكهربائي` | اعمال الكهرباء | 7 | 30,000.00 | 30,000.00 | SUP#1209 `ايهاب الكهربائي` | Low (exact reuse) | Confirm Contractor vs Supplier |
| 8 | `حسام طوب` | خاص باعمال الموقع | 1 | 4,500.00 | 4,500.00 | MISSING | None (new entity) | Shared Supplier |
| 9 | `حمادة سواق` | خاص باعمال الموقع | 1 | 3,700.00 | 3,700.00 | MISSING | Partial overlap: SUP#1217 `حماده`, SUP#1253 `ماده`, CON#1040 `حماده` | Shared Supplier |
| 10 | `رمضان ونش` | خاص باعمال الموقع | 6 | 18,300.00 | 18,300.00 | MISSING | None (new entity) | Shared Supplier |
| 11 | `شركة ال البيت` | اعمال السباكه, خاص باعمال الموقع | 5 | 69,956.00 | 69,786.00 | MISSING | None (new entity) | Shared Supplier |
| 12 | `عربية نقل` | اعمال السباكه | 1 | 500.00 | 500.00 | MISSING | Partial overlap: SUP#1194 `عرب`, SUP#1246 `نقل` | Partyless expense (or Supplier if desired) |
| 13 | `محمد السباك` | اعمال السباكه | 6 | 41,600.00 | 41,600.00 | SUP#187 `محمد السباك` | Low (exact reuse) | Confirm Contractor vs Supplier |
| 14 | `ميجا وات للتوريدات` | اعمال الكهرباء | 1 | 22,230.00 | 22,230.00 | MISSING | Partial overlap: SUP#1279 `توريدات` | Shared Supplier |
| 15 | `هلال` | اعمال الجبس | 3 | 60,800.00 | 0.00 | MISSING | None (new entity) | Confirm Contractor vs Supplier |

## 3. Exact Row-by-Row Mapping (Site Movements: 14 Excel Rows ↔ 14 LIVE `site_movements`)

| Excel Row | Date | Excel Description | Excel Party (Col D) | Excel Total | LIVE `site_movements.Id` | LIVE `PaidTo` | LIVE `SupplierId`/`ContractorId` | Proposed Update |
|---:|---|---|---|---:|---:|---|---|---|
| R10 | 2026-11-03 | توريد 5 نقلة رمل | `احمد عودة` | 8,000.00 | `#15591` | `احمد عودة` | `NULL / NULL` | Link `SupplierId` -> `احمد عودة` |
| R11 | 2026-11-03 | توريد 2 طن اسمنت المصريين | `احمد عودة` | 9,000.00 | `#15592` | `احمد عودة` | `NULL / NULL` | Link `SupplierId` -> `احمد عودة` |
| R12 | 2026-11-08 | توريد 5 عمال لازالة الرتش | `رمضان ونش` | 2,500.00 | `#15593` | `رمضان ونش` | `NULL / NULL` | Link `SupplierId` -> `رمضان ونش` |
| R13 | 2026-11-08 | توريد عمال لازالة الرتش | `رمضان ونش` | 1,000.00 | `#15594` | `رمضان ونش` | `NULL / NULL` | Link `SupplierId` -> `رمضان ونش` |
| R14 | 2026-11-15 | لفة سلك شبك لزوم المحارة | `شركة ال البيت` | 170.00 | `#15595` | `شركة ال البيت` | `NULL / NULL` | Link `SupplierId` -> `شركة ال البيت` |
| R15 | 2026-11-07 | توريد ونش لتشوين السيراميك | `رمضان ونش` | 6,100.00 | `#15596` | `رمضان ونش` | `NULL / NULL` | Link `SupplierId` -> `رمضان ونش` |
| R16 | 2026-11-07 | توريد ونش لتشوين الرمل | `رمضان ونش` | 7,500.00 | `#15597` | `رمضان ونش` | `NULL / NULL` | Link `SupplierId` -> `رمضان ونش` |
| R17 | 2026-11-07 | توريد ونش لتشوين الاسمنت | `رمضان ونش` | 1,000.00 | `#15598` | `رمضان ونش` | `NULL / NULL` | Link `SupplierId` -> `رمضان ونش` |
| R18 | 2026-11-06 | نقل وتوريد السيراميك والبورسلين للموقع | `حمادة سواق` | 3,700.00 | `#15599` | `حمادة سواق` | `NULL / NULL` | Link `SupplierId` -> `حمادة سواق` |
| R19 | 2026-11-08 | اكرامية لعمال الونش | `رمضان ونش` | 200.00 | `#15600` | `رمضان ونش` | `NULL / NULL` | Link `SupplierId` -> `رمضان ونش` |
| R20 | 2026-11-26 | نقله طوب لزوم بناء خزانات الدفن | `حسام طوب` | 4,500.00 | `#15601` | `حسام طوب` | `NULL / NULL` | Link `SupplierId` -> `حسام طوب` |
| R21 | 2026-12-02 | توريد 1 طن اسمنت المصريين لزوم المحارة | `احمد عودة` | 4,500.00 | `#15602` | `احمد عودة` | `NULL / NULL` | Link `SupplierId` -> `احمد عودة` |
| R22 | 2026-12-02 | توريد 4.5 طن اسمنت المصريين لزوم السيراميك | `احمد عودة` | 20,250.00 | `#15603` | `احمد عودة` | `NULL / NULL` | Link `SupplierId` -> `احمد عودة` |
| R23 | 2026-03-12 | توريد 2 نقلة رمل | `احمد عودة` | 3,200.00 | `#15604` | `احمد عودة` | `NULL / NULL` | Link `SupplierId` -> `احمد عودة` |

## 4. Exact Finishing Records Affected (`28` Active LIVE `finishing_records` on Project 84)

All 28 active `finishing_records` (`#10365` through `#10394`, excluding netted/removed IDs) match the exact section totals (`457,202.08 EGP`) and currently have `SupplierId = NULL` and `ContractorId = NULL`:
- `الجبس` (`#10365..#10367`, 3 rows, `60,800.00 EGP`) → `هلال`
- `السباكة` (`#10368, #10370..#10378`, 10 rows, `150,986.00 EGP`) → `شركة ال البيت`, `عربية نقل`, `محمد السباك`, `السلاب`, `الأمن`
- `الكهرباء` (12 rows, `71,416.50 EGP`) → `ايهاب الكهربائي`, `ميجا وات للتوريدات`, `السويدي`, `العاصمة للتوريدات`
- `المحارة` (1 row, `9,000.00 EGP`) → `أبو سمير`
- `الأرضيات` (2 rows, `164,999.58 EGP`) → `السلاب`

## 5. Idempotent, Reversible Reconciliation & Import Design (PENDING OWNER APPROVAL)

> **STOP GATE:** Zero LIVE rows have been inserted, updated, or deleted. Execution requires explicit owner sign-off on the party classifications and settlement backfill policy below.

1. **Encrypted Pre-Mutation Backup:** Run `BACKUP_CATEGORY=manual /opt/emg/backup/emg-backup-run.sh` and verify SHA-256 on VPS and off-host (`E:\mohabx_116\EMG-backups\manual\`).
2. **Idempotent Party Upsert (Single Serializable Transaction):**
   - Reuse existing `suppliers.Id = 1209` (`ايهاب الكهربائي`) and `suppliers.Id = 187` (`محمد السباك`) without duplication.
   - Insert only owner-approved missing shared `suppliers`/`contractors` guarded by `WHERE NOT EXISTS (SELECT 1 FROM ... WHERE lower(trim("Name")) = ...)` so repeated runs produce zero duplicates.
3. **Primary-Key-Scoped Link Updates (Audited & Reversible):**
   - Update only the exact 14 `site_movements` and 28 `finishing_records` on `ProjectId = 84` using explicit `WHERE "Id" = <id> AND "ProjectId" = 84 AND "SupplierId" IS NULL AND "ContractorId" IS NULL`.
   - Never overwrite any record that already has a non-null `SupplierId` or `ContractorId`, and never touch cancelled `#15608` or any newer operational records.
   - Generate an exact rollback SQL file (`SET "SupplierId" = NULL, "ContractorId" = NULL WHERE "Id" IN (...)`) alongside the backup.
4. **Optional Settlement Backfill (Only if Owner Approves):**
   - If approved, record exact idempotent `supplier_payments`/`contractor_payments` (tagged with deterministic reference keys `ORABY-EXCEL-R<row>`) totaling `527,652.50 EGP` against Office Custody (`559,403.00` receipts -> `31,750.50` office custody remaining), leaving exact Excel unpaid balances: `شركة ال البيت = 170.00 EGP`, `أبو سمير = 1,000.00 EGP`, all other parties `0.00 EGP`.
5. **Post-Execution Reconciliation Verification:**
   - Verify `GET /api/suppliers/accounts?projectId=84` + `GET /api/contractors/accounts?projectId=84` reconcile to `528,822.08 EGP` works and zero duplicate parties.
   - Verify Project 84 finishing XLSX export and `GET /api/final-accounts/projects/84` preserve exact totals.
