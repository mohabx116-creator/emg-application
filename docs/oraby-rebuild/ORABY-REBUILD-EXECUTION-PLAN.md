# ORABY-REBUILD — PHASE 2 EXECUTION PLAN & COMPLETION RECORD (EXECUTED 2026-12-09)

> **Execution Status:** **COMPLETED & VERIFIED ON LIVE PRODUCTION (`srv2193601` / `emg-dep03b`, DB `emg`)** on `2026-12-09` under explicit owner authorization for Project 84 only.
> **Schema Impact:** **Zero new EF Core migrations** (50-migration baseline unchanged; zero application release required).
> **Pre-Rebuild Encrypted Backup:** `emg-20261209T132932+0200` (VPS + off-host `E:\mohabx_116\EMG-backups\manual\emg-20261209T132932+0200`, all 4 SHA-256 verified).
> **Post-Rebuild Encrypted Backup:** `emg-20261209T133933+0200` (VPS + off-host `E:\mohabx_116\EMG-backups\manual\emg-20261209T133933+0200`, all 4 SHA-256 verified).
> **SQL & Source Hashes:** `شيت عرابي نهائي.xlsx` SHA-256 `CF888F6F37631E018CB066E8B1B1509852E47FE4435B8268AA24F55D81E35918`; `oraby_rebuild.sql` SHA-256 `A7ED8A902AB8A3477197AE22F426F280517D3E690E479B9119F99BF50A16AB45`.
> **Executed LIVE Result:** `ALL_PRE_COMMIT_ASSERTIONS_PASSED=true` → `COMMIT` → `POST_COMMIT_DB_REFS_FOR_7_FILES=0` → 7 exclusive legacy files removed (`16` files preserved in `/app/uploads`) → `HTTPS_HEALTH=200`, `CSRF=200`, `ANON_FA84=401`, `0` API errors, `0` restarts, all 40 other projects & 16 users & shared suppliers `187`/`1209` 100% untouched.
> **LIVE Created Party IDs:** Suppliers `1373..1381` (9 material suppliers); Contractors `1055..1058` (`1055: أبو سمير`, `1056: هلال`, `1057: ايهاب الكهربائي`, `1058: محمد السباك`).

## 1. Pre-Execution Safety Gates
1. Verify production health (`https://emg-juzor.online/api/health = 200`) and confirm `ProjectId = 84` (`Code = 'oraby'`).
2. Create encrypted manual backup (`BACKUP_CATEGORY=manual /opt/emg/backup/emg-backup-run.sh`), verify `COMPLETE` & `SHA256SUMS` on `srv2193601`, copy off-host to `E:\mohabx_116\EMG-backups\manual\<backup_id>`, and verify all local SHA-256 checksums.
3. Capture pre-rebuild control counts for all OTHER 40 projects (`WHERE "ProjectId" != 84`), all users (`16`), and existing shared suppliers `187` (`محمد السباك`) & `1209` (`ايهاب الكهربائي`).

## 2. Single Atomic Serializable Transaction (`BEGIN ISOLATION LEVEL SERIALIZABLE; ... COMMIT;`)
1. **Project 84 Configuration Update:**
   - `UPDATE projects SET "OfficeSharePercentage" = 20.00 WHERE "Id" = 84;`
2. **Idempotent Shared Party Upsert (Zero Duplication, Zero Mutation/Deletion of Shared Suppliers `187`/`1209`):**
   - Preserve existing `suppliers.Id = 187` (`محمد السباك`) and `suppliers.Id = 1209` (`ايهاب الكهربائي`) completely untouched in `suppliers` for their other projects.
   - Insert **4 Contractors** (`أبو سمير`, `هلال`, `ايهاب الكهربائي`, `محمد السباك`) into `contractors` guarded by `WHERE NOT EXISTS (SELECT 1 FROM contractors WHERE btrim("Name") = ...)`.
   - Insert **9 Material/Service Suppliers** (`احمد عودة`, `السلاب`, `السويدي`, `العاصمة للتوريدات`, `ميجا وات للتوريدات`, `شركة ال البيت`, `حسام طوب`, `رمضان ونش`, `حمادة سواق`) into `suppliers` guarded by `WHERE NOT EXISTS (SELECT 1 FROM suppliers WHERE btrim("Name") = ...)`.
3. **Clean Removal of Old Project 84 Accounting Data ONLY:**
   - Delete `site_movement_settlement_allocations` & `site_movement_settlements` where `ProjectId = 84` (removes cancelled `#5` and its allocation).
   - Delete `supplier_payments` and `contractor_payments` where `ProjectId = 84`.
   - Delete `advance_allocations` linked to `advance_payments` where `ProjectId = 84`.
   - Delete `advance_payments` where `ProjectId = 84`.
   - Delete `workflow_actions` referencing Project 84 `site-movement` / `finishing` / `advance` rows (`#146`, `#149`).
   - Delete `site_movements` (15 rows incl. cancelled `#15608`) and `finishing_records` (28 rows) where `ProjectId = 84`.
   - Delete obsolete empty `historical_import_batches` (`#39`, `#40`) where `ProjectId = 84`.
   - Delete ONLY the 7 legacy accounting `attachments` (`Id IN (93,94,95,96,97,98,99) AND "EntityType" = 'project' AND "EntityId" = 84`). Preserve `#108`, `#109` (`execution-update`) and all other projects' attachments.
4. **Canonical Rebuild from `شيت عرابي نهائي.xlsx` (Deterministic Idempotency Keys):**
   - Insert **8 `advance_payments`** (`559,403.00 EGP`, `ReceivingCustody = 'office'`, `Status = 'مرحّل'`, references `ORABY-REBUILD-ADV-J4..J11`).
   - Insert **33 `advance_allocations`** (`527,652.50 EGP`, `Status = 'فعّال'`) preserving exact section allocations from `دفعات تحت الحساب`.
   - Insert **14 `site_movements`** (`71,620.00 EGP`, `MovementType = 'مصروفات'`, `Status = 'مرحّل'`, `CounterpartyType = 'مورد'`, linked to Material Suppliers, `IsPaid = true` for 13 settled rows and `false` for `شركة ال البيت` `170.00`).
   - Insert **28 `finishing_records`** (`457,202.08 EGP`, `Status = 'مرحّل'`):
     - `10` rows linked to Material Suppliers (`شركة ال البيت` 2 rows netted to `69,786.00`, `السلاب` 3 rows `203,999.58`, `العاصمة للتوريدات` `5,755.00`, `ميجا وات للتوريدات` `22,230.00`, `السويدي` 3 rows `13,431.50` = `315,202.08 EGP`).
     - `16` rows linked to Contractors (`هلال` 3 rows `60,800.00`, `أبو سمير` 1 row `9,000.00`, `ايهاب الكهربائي` 7 rows `30,000.00`, `محمد السباك` 5 rows `41,600.00` = `141,400.00 EGP`).
     - `2` partyless rows (`عربية نقل` `500.00`, `الأمن` `100.00` = `600.00 EGP`, `SupplierId = NULL, ContractorId = NULL`).
   - Insert **23 `supplier_payments`** (`386,652.08 EGP`, `PaymentSource = 'مكتب'`, `Status = 'مرحّل'`):
     - `13` linked to `site_movements` (`71,450.00 EGP`, `SourceEntityType = 'site-movement'`), leaving only `شركة ال البيت` `170.00 EGP` unpaid.
     - `10` linked to `finishing_records` (`315,202.08 EGP`, `SourceEntityType = 'finishing'`).
   - Insert **16 `contractor_payments`** (`140,400.00 EGP`, `SourceEntityType = 'finishing'`, `PaymentSource = 'مكتب'`, `Status = 'مرحّل'`):
     - `3` for `هلال` (`60,800.00`), `1` for `أبو سمير` (`8,000.00`, leaving `1,000.00` unpaid), `7` for `ايهاب الكهربائي` (`30,000.00`), `5` for `محمد السباك` (`41,600.00`).
   - Insert **2 `site_movement_settlements`** (`600.00 EGP`, `PaymentSource = 'مكتب'`, `Status = 'مرحّل'`, `Currency = 'EGP'`) for the two partyless expenses:
     - `ORABY-REBUILD-PARTYLESS-PLUMB-R12`: `500.00 EGP` (`2026-11-03`, `عربية نقل — حساب نقل مرتجع خامات سباكة`).
     - `ORABY-REBUILD-PARTYLESS-PLUMB-R16`: `100.00 EGP` (`2026-11-14`, `الأمن — تصريح دخول خزانات الدفن جروهي`).
     - **Accounting Reconciliation Effect:** `CustodyPositionReader` and `AdvancesService.GetLedgerAsync` automatically include `site_movement_settlements` (`PaymentSource = 'مكتب'`), reconciling `ActualOutgoingPayments = 527,652.08 EGP` and `OfficeCash = 31,750.92 EGP` (`559,403.00 - 527,652.08`) with **zero** fabricated suppliers/contractors and **zero** schema changes.
   - **Optional Future Additive Enhancement (Not Required for Phase 2):** If the owner later wants the two partyless EGP 600 settlements projected directly into Column K of `اعمال السباكه` inside `84.xlsx` rather than `تسويات غير منسوبة`, Codex can add nullable `SourceEntityType` / `SourceEntityId` columns to `site_movement_settlements` (mirroring Migration #50 on `advance_allocations`) and a 6-line branch in `ReportsService.FinishingProjection.cs`.
   - **Idempotency Guarantee:** Re-running the entire rebuild script performs the same atomic replace scoped strictly to `ProjectId = 84` with `WHERE NOT EXISTS` party upsert — producing identical counts, identical balances, zero duplicate parties, and zero duplicate rows.

## 3. Storage File Cleanup (Post-Commit Only)
- Remove ONLY the 7 verified unshared files under `/app/uploads/` corresponding to deleted `attachments` `#93..#99` (`path_ref_count = 1`), preserving `#108`, `#109`, all user profile images, and all other projects' files.

## 4. Post-Execution Verification & Post-Rebuild Backup
- Verify `final-accounts/projects/84`, `advances/ledger?projectId=84`, `suppliers/accounts?projectId=84`, `contractors/accounts?projectId=84`, and all 4 `.xlsx` exports.
- Verify all other 40 projects' control counts, 16 users, `suppliers.Id = 187 / 1209`, and 4 `user_project_assignments` on Project 84 are 100% unchanged.
- Take encrypted post-rebuild backup + off-host SHA-256 verification.
