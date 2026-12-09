# ORABY-REBUILD — PHASE 1.1 PRODUCTION INVENTORY (READ-ONLY)

> **Audit Mode:** Strictly Read-Only (`SET default_transaction_read_only = on`) against LIVE PostgreSQL (`srv2193601` / `emg-dep03b-postgres-1`, DB `emg`), `/app/uploads` inside `emg-dep03b-api-1`, and `C:\Users\pc\Desktop\شيت عرابي نهائي.xlsx`. **ZERO LIVE rows or files modified.**
> **Repository SHA:** `fefbc73af75cd657828b603aa5ce9d2423fa36cd` (`main`)

---

## 1. Project 84 Current LIVE Configuration

| Field | Current LIVE Value | Target After Rebuild |
|---|---|---|
| `Id` | `84` | `84` (preserved) |
| `Code` | `oraby` | `oraby` (preserved) |
| `Name` | `تشطيب فيلا عرابي` | `تشطيب فيلا عرابي` (preserved) |
| `ProjectType` | `Finishing` | `Finishing` (preserved) |
| `Status` | `نشط` | `نشط` (preserved) |
| `ClientName` / `OwnerName` / `PayerName` | `مجدي شبكة` | `مجدي شبكة` (preserved) |
| `Location` | `جمعية عرابي` | `جمعية عرابي` (preserved) |
| `EngineerName` | `mohand7@emg.com` | `mohand7@emg.com` (preserved) |
| `OfficeSharePercentage` | **`5.00%`** | **`20.00%`** (owner-approved) |

Global LIVE control counts (must remain unchanged for all other 40 projects): `41` projects, `16` users, `139` suppliers (before adding 9 new shared material suppliers → `148`; existing `187` & `1209` remain untouched in `suppliers`), `20` contractors (before adding 4 new shared contractors → `24`), `17` attachments (before removing 7 legacy P84 attachments → `10`), `50` EF Core migrations.

---

## 2. Complete Table-by-Table LIVE Inventory for `ProjectId = 84`

| Table | Current LIVE Rows (P84) | Other Projects Rows | Rebuild Disposition | Expected Rows After Rebuild (P84) |
|---|---:|---:|---|---:|
| `site_movements` | **15** (14 active `71,620.00` + 1 cancelled `#15608` `25,000.00`; 0 party links) | 2,068 | **REPLACE** (delete all 15 incl. cancelled `#15608`; insert 14 active linked to Material Suppliers) | **14** (`71,620.00 EGP`) |
| `site_movement_settlements` (+ `allocations`) | **1** (`#5`, `25,000.00`, `ملغى`) + **1** allocation | 4 | **REPLACE** (delete cancelled `#5` & allocation; insert **2** canonical partyless office custody settlements for `عربية نقل` `500.00` and `الأمن` `100.00`, `PaymentSource = 'مكتب'`, `Status = 'مرحّل'`) | **2** (`600.00 EGP`) |
| `finishing_records` | **28** (all active `457,202.08`; 0 party links) | 76 | **REPLACE** (delete old 28; insert 28 active rows with netted plumbing R10+R11 `31,312.00` + full Supplier/Contractor links + 2 partyless rows `الأمن`/`عربية نقل`; skip 2 zero-value notes R21/R22) | **28** (`457,202.08 EGP`) |
| `supplier_payments` (Project 84) | **0** | 6 | **BUILD** (`13` site-movement payments `71,450.00` + `10` finishing material supplier payments `315,202.08`, all `PaymentSource = 'مكتب'`, `Status = 'مرحّل'`, linked via `SourceEntityType`/`SourceEntityId`) | **23** (`386,652.08 EGP`) |
| `contractor_payments` (Project 84) | **0** | 1 | **BUILD** (`3` for `هلال` `60,800.00` + `1` for `أبو سمير` `8,000.00` + `7` for `ايهاب الكهربائي` `30,000.00` + `5` for `محمد السباك` `41,600.00`, `SourceEntityType = 'finishing'`, `PaymentSource = 'مكتب'`, `Status = 'مرحّل'`) | **16** (`140,400.00 EGP`) |
| `advance_payments` | **8** (`#11811..#11818`, `559,403.00 EGP`, `office`) | 596 | **REPLACE** (delete old 8; insert 8 canonical receipts `ORABY-REBUILD-ADV-J4..J11`) | **8** (`559,403.00 EGP`) |
| `advance_allocations` | **33** (`527,652.50 EGP`, unlinked) | — | **REPLACE** (delete old 33; insert 33 section allocations matching `دفعات تحت الحساب` B4:G15 with plumbing return netted) | **33** (`527,652.50 EGP`) |
| `historical_import_batches` | **2** (`#39`, `#40`, both `SUPERSEDED`; `0` work lines, `0` settlements) | 38 | **CLEAN** (remove obsolete empty P84 batches) | **0** |
| `workflow_actions` (for P84 entities) | **2** (`#146`, `#149` for cancelled `#15608`) | — | **CLEAN** (delete obsolete P84 movement actions) | **0** |
| `attachments` (legacy P84 accounting) | **7** (`#93..#99`, `EntityType = 'project'`, `876,934 B`, `path_ref_count = 1`) | 8 | **DELETE DB ROWS & UNSHARED FILES** (post-commit only, after verified backup) | **0** |
| `attachments` (P84 execution updates) | **2** (`#108`, `#109`, `307,589 B`, `path_ref_count = 1`) | — | **PRESERVE 100%** (active execution monitoring photos) | **2** |
| `user_project_assignments` | **4** (`3:ibrahim@emg.com`, `9:mohand@emg.com` custodian, `13:msobhy@emg` active; `12` archived) | 95 | **PRESERVE 100%** | **4** |
| `project_work_categories` | **8** (`#5..#10`, `#27`, `#28`) | 20 | **PRESERVE 100%** | **8** |
| `project_execution_sections` / `weight_configurations` / `updates` / `progress_events` | **8 / 5 / 2 / 2** | 20 / 5 / 1 / 0 | **PRESERVE 100%** | **8 / 5 / 2 / 2** |

---

## 3. Shared Parties Cross-Project Usage Audit & Corrected Classification (Phase 1.1)

All `20` existing LIVE `contractors` (`Id = 1001..1050`) were inspected read-only: **0 matches** for `أبو سمير`, `هلال`, `ايهاب الكهربائي`, or `محمد السباك`.
Existing shared `suppliers.Id = 187` (`محمد السباك`, `3` `historical_work_lines` in other projects) and `suppliers.Id = 1209` (`ايهاب الكهربائي`, `47` `historical_work_lines` in other projects) are **PRESERVED UNTOUCHED in `suppliers`** (never deleted or silently converted).

| # | Excel Name | Classification (Phase 1.1) | LIVE Cross-Project Status | Rebuild Action | Works (EGP) | Settled (EGP) | Remaining (EGP) |
|---:|---|---|---|---|---:|---:|---:|
| 1 | `أبو سمير` | **Contractor** (Plastering — Owner-approved) | Not in `contractors` | Insert into `contractors` | `9,000.00` | `8,000.00` | **`1,000.00`** |
| 2 | `هلال` | **Contractor** (Gypsum — Owner-approved) | Not in `contractors` | Insert into `contractors` | `60,800.00` | `60,800.00` | `0.00` |
| 3 | `ايهاب الكهربائي` | **Contractor** (Electrical Works — Owner-approved) | Not in `contractors`; `suppliers.Id=1209` has 47 other-project rows (UNTOUCHED) | Insert into `contractors` | `30,000.00` | `30,000.00` | `0.00` |
| 4 | `محمد السباك` | **Contractor** (Plumbing Works — Owner-approved) | Not in `contractors`; `suppliers.Id=187` has 3 other-project rows (UNTOUCHED) | Insert into `contractors` | `41,600.00` | `41,600.00` | `0.00` |
| 5 | `احمد عودة` | **Supplier** (Sand & cement) | Not in `suppliers` | Insert into `suppliers` | `44,950.00` | `44,950.00` | `0.00` |
| 6 | `السلاب` | **Supplier** (Ceramic, porcelain, Grohe) | Not in `suppliers` | Insert into `suppliers` | `203,999.58` | `203,999.58` | `0.00` |
| 7 | `السويدي` | **Supplier** (Electrical cables) | Not in `suppliers` | Insert into `suppliers` | `13,431.50` | `13,431.50` | `0.00` |
| 8 | `العاصمة للتوريدات` | **Supplier** (Electrical supplies) | Not in `suppliers` | Insert into `suppliers` | `5,755.00` | `5,755.00` | `0.00` |
| 9 | `ميجا وات للتوريدات` | **Supplier** (LED & lighting) | Not in `suppliers` | Insert into `suppliers` | `22,230.00` | `22,230.00` | `0.00` |
| 10 | `شركة ال البيت` | **Supplier** (Plumbing & mesh) | Not in `suppliers` | Insert into `suppliers` | `69,956.00` | `69,786.00` | **`170.00`** |
| 11 | `حسام طوب` | **Supplier** (Bricks) | Not in `suppliers` | Insert into `suppliers` | `4,500.00` | `4,500.00` | `0.00` |
| 12 | `رمضان ونش` | **Supplier** (Winch hoisting & site labor) | Not in `suppliers` | Insert into `suppliers` | `18,300.00` | `18,300.00` | `0.00` |
| 13 | `حمادة سواق` | **Supplier** (Freight transport) | Not in `suppliers` (`suppliers.Id=1217` `حماده` untouched) | Insert into `suppliers` | `3,700.00` | `3,700.00` | `0.00` |
| 14 | `الأمن` | **Partyless Expense** | Gate entry permit fee (`100.00 EGP`) | `finishing_records` (`NULL` party) + `site_movement_settlements` (`مكتب` `100.00`) | `100.00` | `100.00` | `0.00` |
| 15 | `عربية نقل` | **Partyless Expense** | One-off return freight fee (`500.00 EGP`) | `finishing_records` (`NULL` party) + `site_movement_settlements` (`مكتب` `500.00`) | `500.00` | `500.00` | `0.00` |
| | **TOTAL** | **4 Contractors + 9 Suppliers + 2 Partyless** | (`187` & `1209` untouched in `suppliers`) | | **`528,822.08`** | **`527,652.08`** | **`1,170.00`** |

---

## 4. Attachments & Storage Files Audit (`17` DB Rows / `23` Files in `/app/uploads`)

- **7 Legacy Project 84 Accounting Attachments to DELETE (DB rows + physical files; `path_ref_count = 1`, NOT shared with any other project; `876,934` bytes total):** `#93..#99`.
- **2 Active Project 84 Execution-Update Attachments to PRESERVE 100%:** `#108`, `#109` (`307,589` bytes).
- **8 Other-Project DB Attachments + 4 User Profile Photos + 2 Out-of-Scope Files to PRESERVE 100%.**

---

## 5. Eight-Sheet Excel Formula & `#REF!` Audit (`شيت عرابي نهائي.xlsx`)

- **7 Operational/Funding Sheets:** `0` broken formulas (`635` valid formulas).
- **Sheet 8 (`كشف حساب نهائي`):** `8` direct `#REF!` (`F9:I9`, `F10:I10`) + `3` cascading `#REF!` (`K9`, `K10`, `I13`), with `K9`/`K10` omitting `J`.
- **Recalculated Authoritative Figures (Phase 1.1 — 100% Reconciled):**
  - **Total Works:** **`528,822.08 EGP`** (`71,620.00` Site + `457,202.08` Finishing)
  - **Total Owner Receipts:** **`559,403.00 EGP`** (`8` receipts, `office` custody)
  - **Total Active Allocations:** **`527,652.50 EGP`** (`33` allocations)
  - **Total Actual Outgoing Office Payments:** **`527,652.08 EGP`** (`386,652.08` Suppliers + `140,400.00` Contractors + `600.00` Partyless Office Custody Settlements)
  - **Office Custody Position (`ConfirmedOfficePosition` / `OfficeCash`):** **`31,750.92 EGP`** (`559,403.00 - 527,652.08` — **EGP 0.00 custody discrepancy!**)
  - **Remaining Party Liabilities:** **`1,170.00 EGP`** (`SupplierOutstanding = 170.00` for `شركة ال البيت`; `ContractorOutstanding = 1,000.00` for `أبو سمير`)
  - **Client Balance (`Funding - Works`):** **`+30,580.92 EGP`**
  - **Office Share (20%):** **`105,764.42 EGP`** (Paid `0.00`, Remaining `105,764.42 EGP`)
