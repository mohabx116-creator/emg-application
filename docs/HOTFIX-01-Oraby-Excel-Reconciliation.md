# HOTFIX-01 — Authoritative Oraby Workbook Reconciliation Report (`شيت عرابي نهائي.xlsx` vs LIVE PostgreSQL)

> **Status:** STRICTLY READ-ONLY AUDIT — **NO LIVE BUSINESS DATA HAS BEEN MODIFIED.**
> **Authoritative Source:** `C:\Users\pc\Desktop\شيت عرابي نهائي.xlsx` (51,122 bytes, modified `2026-12-08 01:49:43`)
> **LIVE Database Inspected:** `srv2193601` (`emg-dep03b-postgres-1`, database `emg`, Project `84` — `تشطيب فيلا عرابي` / code `oraby`, SHA `f61c792e7bef8a59ff0a484cedd3aa5c4a455d99`)
> **Inspection Date:** `2026-12-09`

---

## 1. Executive Summary

1. **Work Totals & Owner Receipts Match 100%:**
   - Total recognized works in Excel: **`528,822.076 EGP`** (45 rows across 6 work sheets).
   - Total recognized works in LIVE PostgreSQL Project 84: **`528,822.08 EGP`** (14 active `site_movements` = `71,620.00` + 28 active `finishing_records` = `457,202.08`).
   - Total owner receipts in Excel (`دفعات تحت الحساب`): **`559,403.00 EGP`** (8 main receipts).
   - Total owner receipts in LIVE PostgreSQL Project 84 (`advance_payments`): **`559,403.00 EGP`** (8 active receipts).

2. **Root Cause of Zero Parties Showing on Project 84 in LIVE Supplier/Contractor Accounts:**
   - **0 of 14** active `site_movements` on Project 84 have `SupplierId` or `ContractorId` populated (party names were stored only in free-text `PaidTo`).
   - **0 of 28** active `finishing_records` on Project 84 have `SupplierId` or `ContractorId` populated.
   - Of the **15 distinct party names** in column D (`اسم المورد`) of `شيت عرابي نهائي.xlsx`, only **2** currently exist in LIVE `suppliers` (`ايهاب الكهربائي` `#1209` and `محمد السباك` `#187`); the other **13** do not exist in LIVE `suppliers` or `contractors` (2 of those 13 — `الأمن` 100 EGP and `عربية نقل` 500 EGP — are likely partyless fees/transport and require owner classification).
   - LIVE Project 84 currently has **0** `supplier_payments`, **0** `contractor_payments`, and **0** `site_movement_settlements`, whereas Excel records **`527,652.50 EGP`** in section-level payments (`466,852.50` in column K + `60,800.00` in `دفعات تحت الحساب` for `هلال` gypsum).

---

## 2. Section-by-Section Financial Comparison

| Excel Sheet | Excel Rows | Excel Works (EGP) | LIVE Table / Section | LIVE Active Rows | LIVE Works (EGP) | Variance | LIVE Linked Parties |
|---|---:|---:|---|---:|---:|---:|---:|
| `خاص باعمال الموقع` | 14 | 71,620.000 | `site_movements` | 14 | 71,620.00 | 0.000 | **0 / 14** |
| `اعمال الجبس` | 3 | 60,800.000 | `finishing_records` (`الجبس`) | 3 | 60,800.00 | 0.000 | **0 / 3** |
| `اعمال السباكه` | 13* | 150,986.000 | `finishing_records` (`السباكة`) | 10* | 150,986.00 | 0.000 | **0 / 10** |
| `اعمال الكهرباء` | 12 | 71,416.500 | `finishing_records` (`الكهرباء`) | 12 | 71,416.50 | 0.000 | **0 / 12** |
| `اعمال المحاره` | 1 | 9,000.000 | `finishing_records` (`المحارة`) | 1 | 9,000.00 | 0.000 | **0 / 1** |
| `اعمال ارضيات` | 2 | 164,999.576 | `finishing_records` (`الأرضيات`) | 2 | 164,999.58 | +0.004 (2dp) | **0 / 2** |
| **Total Works** | **45** | **528,822.076** | **Combined** | **42** | **528,822.08** | **+0.004** | **0 / 42** |
| `دفعات تحت الحساب` (Main Receipts) | 8 | 559,403.000 | `advance_payments` | 8 | 559,403.00 | 0.000 | N/A |

> \* In `اعمال السباكه`, 3 Excel adjustment rows (plumbing return `-7,911` and `+700` extra invoice) were netted into existing LIVE `finishing_records` (`#10368` = `31,312.00`, `#10375` = `38,474.00`), preserving the exact `150,986.00` total.

---

## 3. Complete 15-Party Discrepancy Table (Column D of Excel vs LIVE DB)

| # | Excel Party Name (Col D) | Sheets | Rows | Excel Works (EGP) | Excel Col-K Paid (EGP) | LIVE Exact Match | Proposed Action (Pending Owner Approval) |
|---:|---|---|---:|---:|---:|---|---|
| 1 | `ايهاب الكهربائي` | `اعمال الكهرباء` | 7 | 30,000.00 | 30,000.00 | **EXISTS**: `suppliers.Id = 1209` (active) | Link matching `finishing_records` to `SupplierId = 1209` (or reclassify as Contractor if owner prefers) |
| 2 | `محمد السباك` | `اعمال السباكه` | 6 | 41,600.00 | 41,600.00 | **EXISTS**: `suppliers.Id = 187` (active) | Link matching `finishing_records` to `SupplierId = 187` (or reclassify as Contractor if owner prefers) |
| 3 | `احمد عودة` | `خاص باعمال الموقع` | 5 | 44,950.00 | 44,950.00 | MISSING (only partial `1303:احمد`) | Create shared Supplier `احمد عودة` & link `SM #15591, 15592, 15602, 15603, 15604` |
| 4 | `السلاب` | `اعمال ارضيات`, `اعمال السباكه` | 3 | 203,999.58 | 203,999.58 | MISSING | Create shared Supplier `السلاب` & link matching `finishing_records` |
| 5 | `السويدي` | `اعمال الكهرباء` | 3 | 13,431.50 | 13,431.50 | MISSING | Create shared Supplier `السويدي` & link matching `finishing_records` |
| 6 | `العاصمة للتوريدات` | `اعمال الكهرباء` | 1 | 5,755.00 | 5,755.00 | MISSING | Create shared Supplier `العاصمة للتوريدات` & link matching `finishing_records` |
| 7 | `حسام طوب` | `خاص باعمال الموقع` | 1 | 4,500.00 | 4,500.00 | MISSING | Create shared Supplier `حسام طوب` & link `SM #15601` |
| 8 | `حمادة سواق` | `خاص باعمال الموقع` | 1 | 3,700.00 | 3,700.00 | MISSING (partial `1217:حماده` / `CON 1040:حماده`) | Owner decision: create `حمادة سواق` or link to existing `حماده` |
| 9 | `رمضان ونش` | `خاص باعمال الموقع` | 6 | 18,300.00 | 18,300.00 | MISSING | Create shared Supplier `رمضان ونش` & link `SM #15593, 15594, 15596, 15597, 15598, 15600` |
| 10 | `شركة ال البيت` | `اعمال السباكه`, `خاص باعمال الموقع` | 5 | 69,956.00 | 69,786.00 | MISSING | Create shared Supplier `شركة ال البيت` & link `SM #15595` + matching plumbing `finishing_records` (170 EGP unpaid) |
| 11 | `ميجا وات للتوريدات` | `اعمال الكهرباء` | 1 | 22,230.00 | 22,230.00 | MISSING | Create shared Supplier `ميجا وات للتوريدات` & link matching `finishing_records` |
| 12 | `هلال` | `اعمال الجبس` | 3 | 60,800.00 | 0.00* | MISSING | Owner decision: Supplier or Contractor `هلال` & link `FR #10365, 10366, 10367` (*60,800 paid in `دفعات تحت الحساب`) |
| 13 | `أبو سمير` | `اعمال المحاره` | 1 | 9,000.00 | 8,000.00 | MISSING (partial `1212:سمير`) | Owner decision: Supplier or Contractor `أبو سمير` & link plastering `finishing_record` (1,000 EGP unpaid) |
| 14 | `الأمن` | `اعمال السباكه` | 1 | 100.00 | 100.00 | MISSING | **Owner decision:** Keep as partyless gate-permit expense (`FR #10374`) or create party? |
| 15 | `عربية نقل` | `اعمال السباكه` | 1 | 500.00 | 500.00 | MISSING | **Owner decision:** Keep as partyless transport fee (`FR #10370`) or create party? |

---

## 4. Proposed Idempotent, Reversible LIVE Data Correction Plan (NOT EXECUTED)

> **STOP GATE:** No LIVE data mutation will be executed until explicit owner approval of the party classifications above (Supplier vs Contractor vs Partyless, and whether to backfill settlements).

1. **Pre-Mutation Encrypted Backup:** Run `/opt/emg/backup/emg-backup-run.sh` (`BACKUP_CATEGORY=manual`), verify SHA-256 on VPS and off-host under `E:\mohabx_116\EMG-backups\manual\`.
2. **Idempotent SQL Transaction (`BEGIN; ... COMMIT;`):**
   - Insert only the owner-approved missing shared `suppliers` / `contractors` (checked by normalized name so re-running never duplicates).
   - Update `SupplierId` / `ContractorId` on the exact 14 active `site_movements` and 28 active `finishing_records` of Project 84 using explicit primary-key IDs (`WHERE "Id" = ... AND "ProjectId" = 84 AND "SupplierId" IS NULL AND "ContractorId" IS NULL`), logging before/after values into a reversible rollback SQL script saved alongside the backup.
   - Optionally (only if explicitly approved by owner): record the corresponding party settlements (`527,652.50 EGP`) so outstanding balances match Excel (`شركة ال البيت` = `170 EGP`, `أبو سمير` = `1,000 EGP`, all others `0 EGP`).
3. **Reversibility:** Every `UPDATE` is strictly keyed by primary key and reversible via the generated rollback SQL (`SET "SupplierId" = NULL, "ContractorId" = NULL`) or full encrypted backup restore.
4. **Post-Mutation Verification:** Verify `GET /api/suppliers/accounts?projectId=84` and `GET /api/contractors/accounts?projectId=84` match Excel totals to the piaster (`528,822.08 EGP`), and verify Project 84 finishing Excel export remains reconciled.
