# EMG — PHASE 03 LAPTOP HANDOFF DOCUMENT

> **Purpose:** Complete, self-contained continuity handoff for continuing EMG Contracting ERP development from the authorized Windows laptop (`D:\mohabx116\EMG-application`) without losing any project history, accounting decisions, or operational guardrails.
> **Baseline Date:** `2026-12-09`
> **Mandatory Reading Before Any Work:**
> 1. `AGENTS.md`
> 2. `.agents/skills/emg-development-standards/SKILL.md`
> 3. `docs/EMG-ChatGPT-Handoff.md`
> 4. `docs/RELEASE-01-Deployment-Readiness-Plan.md`
> 5. `docs/funding-settlement/PHASE-03-CURRENT-STATE-AUDIT.md`
> 6. `docs/funding-settlement/PHASE-03-ACCOUNTING-RULES.md`
> 7. `docs/funding-settlement/PHASE-03-IMPLEMENTATION-PLAN.md`

---

## A. Project Identity & Canonical Repository

- **Project:** EMG Contracting ERP (construction & finishing company accounting/operations system grounded in original site-work Excel workbooks `أعمال المواقع`).
- **Canonical Repository:** `git@github.com:mohabx116-creator/emg-application.git` (`https://github.com/mohabx116-creator/emg-application`), branch `main` ONLY.
- **Authorized Workspaces (`AGENTS.md`):**
  - Main PC: `E:\mohabx_116\EMG-application`
  - Laptop: `D:\mohabx116\EMG-application`
  - **Rule:** Never create extra clones, worktrees, RC copies, or alternate branches. GitHub `main` is the single source of truth between devices.
- **Production Environment:** `https://emg-juzor.online` (`srv2193601`, Compose project `emg-dep03b`, PostgreSQL 16 DB `emg`, Caddy/HTTPS, GHCR immutable images). Never run synthetic tests against production.

---

## B. Current Project Status (2026-12-09)

- **Deployed Production Application SHA:** `2852c88241cace6f3ff06e0663384a56308c15e3` (`HOTFIX-02`, 50-migration baseline ending at `20261209000550_AddAdvanceAllocationSourceLink`, 9/14 roadmap phases deployed = **64.29%**).
- **Latest Documentation Commit Before Handoff:** `e4c306179702375f09e3bdf71dc5405198d3af38` (`docs: add Phase 3 accounting rules, current state audit, and implementation plan for owner funding settlement`).
- **Production Deployment Status:** Healthy (`HTTPS /api/health=200`, `/api/account/csrf=200`, `0` restarts, `0` errors; manual owner browser acceptance pending on HOTFIX-02 & Project 84 live review).
- **ORABY-REBUILD PHASE 2 Status:** **COMPLETED & VERIFIED ON LIVE PRODUCTION (2026-12-09)** for **Project 84 (`oraby`) ONLY** (zero deployment, zero schema change):
  - `OfficeSharePercentage = 20.00%`; Works = `528,822.08 EGP` (`14` `site_movements = 71,620.00` + `28` `finishing_records = 457,202.08`); Owner Receipts = `559,403.00 EGP` (`8` `advance_payments`, `office` custody); Active Allocations = `527,652.50 EGP` (`33`); Office Custody = `31,750.92 EGP` (`0.00` discrepancy); Client Balance = `+30,580.92 EGP`; Office Share (20%) = `105,764.42 EGP`.
  - `9` Material Suppliers (`Id 1373..1381`, `شركة ال البيت` remaining `170.00 EGP`, others `0.00`); `4` Contractors (`Id 1055..1058`, `أبو سمير` remaining `1,000.00 EGP`, `هلال`/`ايهاب الكهربائي`/`محمد السباك` `0.00`); `2` Partyless Expenses (`الأمن 100` + `عربية نقل 500` via `site_movement_settlements`).
  - Existing shared suppliers `187` & `1209` preserved untouched for other projects; `7` exclusive legacy P84 attachments (`#93..#99`) cleaned post-commit; `#108`, `#109`, and all 40 other projects untouched.
  - Verified encrypted backups: pre-rebuild `emg-20261209T132932+0200` and post-rebuild `emg-20261209T133933+0200` (VPS + off-host SHA-256 verified).
- **PHASE 03 Audit Status:** **COMPLETED & READY FOR IMPLEMENTATION** (`docs/funding-settlement/PHASE-03-*.md`).
- **Exact Next Task:** **PHASE 03 Implementation** (Owner Funding & Party Settlement Redesign) on the laptop — **NOT YET STARTED**.

---

## C. PHASE 03 Mandatory Accounting Requirements

1. Owner funding receipts (`advance_payments`) belong to the project (`ProjectId`, `Currency`).
2. Distributing/allocating owner funding to a supplier, contractor, or partyless operational obligation MUST execute an **actual partial or full settlement** in one atomic `SERIALIZABLE` / row-locked transaction — NOT a reservation/earmark.
3. A single owner receipt can settle multiple suppliers, contractors, and operational obligations ($\sum A_i \le R.\text{Amount}$).
4. A single party/obligation can be settled across multiple separate owner receipts ($\sum A_j \le O.\text{Remaining}$).
5. Every actual settlement immediately reduces the party/obligation outstanding liability, reduces the receipt's unspent balance, and reduces Office/Engineer custody cash by the exact same amount $A$.
6. **Zero artificial party-reserved balances** may remain assigned to any supplier or contractor after a partial or full settlement.
7. Exact bidirectional foreign-key traceability between funding receipts (`advance_payments`) and generated payments (`supplier_payments`, `contractor_payments`, `site_movement_settlements`) plus paired `advance_allocations`.
8. Preserve exact Office vs Engineer custody enforcement (`PaymentCustodyGuard` + `CustodyPositionReader`).
9. Preserve **direct-owner payments** (`PaymentSource = 'مالك مباشر'`, `AdvancePaymentId = NULL`) — they increase owner funding and reduce party liability directly without altering Office or Engineer custody.
10. Prevent duplicate recognition of receipts, expenses, payments, or allocations (single recognition invariant).
11. Atomic cancellation / reversal symmetry: cancelling a receipt-funded settlement (or its parent work) cancels BOTH the payment row and its paired `AdvanceAllocation`, restoring receipt capacity, party liability, and custody cash while preserving the parent `AdvancePayment` receipt.
12. Strict currency separation (`EGP` vs `USD`) and strict project isolation.

---

## D. STRICT EXCLUSION — Material Reservations

**OUT OF SCOPE — DO NOT MODIFY:**
- `SupplierMaterialReservations` and `SupplierMaterialReservationDeliveries`
- Material reservation funding (`SourceEntityType = 'supplier-reservation'`)
- Material delivery, reservation refunds, reservation balances, approval/rejection, reversal
- All existing reservation APIs, UI, and accounting logic
- Do NOT introduce any new reservation mechanism for ordinary supplier/contractor liabilities.

---

## E. Proposed Migration #51 — **NOT IMPLEMENTED YET**

- **Proposed Name:** `AddReceiptSettlementLinks` (**STATUS: DESIGNED IN AUDIT ONLY — NOT CREATED, NOT APPLIED**).
- **Strictly Additive & Nullable DDL:**
  1. `supplier_payments`: add `"AdvancePaymentId" integer NULL` + FK to `advance_payments("Id") ON DELETE RESTRICT` + index.
  2. `contractor_payments`: add `"AdvancePaymentId" integer NULL` + FK to `advance_payments("Id") ON DELETE RESTRICT` + index.
  3. `site_movement_settlements`: add `"AdvancePaymentId" integer NULL` + FK to `advance_payments("Id") ON DELETE RESTRICT` + index; plus `"SourceEntityType" varchar(40) NULL` & `"SourceEntityId" integer NULL` + composite index.
  4. `advance_allocations`: add `"ContractorPaymentId" integer NULL` (FK to `contractor_payments`) and `"SiteMovementSettlementId" integer NULL` (FK to `site_movement_settlements`) + indexes.
- **Backward Compatibility:** Zero destructive operations; all historical rows retain `NULL` cleanly.

---

## F. Backend vs Frontend Implementation Responsibilities (`AGENTS.md`)

- **Codex (Backend / Technical / Accounting):**
  - Migration #51 (`AddReceiptSettlementLinks`) + entities (`SupplierPayment`, `ContractorPayment`, `SiteMovementSettlement`, `AdvanceAllocation`) + `EmgDbContext`.
  - `AdvancesController` + `AdvancesService`: `GET /api/advances/{id}/settlement-targets` & `POST /api/advances/{id}/settlements` (atomic `SERIALIZABLE` receipt-funded settlement).
  - Fix pre-existing bug in `AdvancesService.Ledger.cs` (`ReadCanonicalPartyLiquidityAsync` omitting supplier-linked `site_movements`).
  - Extend `TransactionCorrectionService.AtomicCancel.cs` & `AdvancesService.CancelAllocationAsync` for paired payment + allocation cancellation symmetry.
  - Optional 6-line enhancement in `ReportsService.FinishingProjection.cs` for `site_movement_settlements` with `SourceEntityType = 'finishing'`.
  - All xUnit + disposable PostgreSQL 16 integration, concurrency, and XLSX tests.
- **Antigravity (Frontend / UI / UX — Preserve Approved Berry Identity & Floating Customization Gear):**
  - `FrontEnd/src/api/emg.ts`: typed client helpers for settlement targets & receipt-funded settlements.
  - `FrontEnd/src/ui-component/emg/FundingAllocationDialog.tsx`: plain-Arabic `"تسوية التزام من الدفعة"` flow supporting partial/full settlement from an owner receipt.
  - `FrontEnd/src/Modules/EMG/AdvanceDetails/index.tsx`, `Advances/index.tsx`, `FundingLiquidityOverview.tsx`: show linked actual settlements, unspent receipt balance, and clear distinction from material reservations; responsive desktop/mobile RTL verification.

---

## G. Planned Accounting Acceptance Test Matrix (13 Scenarios)

1. **500,000 EGP 3-Receipt / 4-Party Scenario** (`R1 200k + R2 150k + R3 150k` settling `Sup A 100k`, `Sup B 80k`, `Con A 120k`, `Con B 70k` in 7 steps → all 4 remaining = `0`, `R1=0 / R2=10k / R3=120k`, `OfficeCash=130k`, `ClientBalance=+130k`, zero duplicate recognition, zero reserved balance).
2. Partial settlement only (leaves remaining obligation & remaining receipt cash cleanly).
3. Multi-receipt settlement of one obligation (traceable `AdvancePaymentId` per payment).
4. Overpayment & over-allocation rejection (`400` in Arabic, zero mutation).
5. Currency mismatch rejection (`USD` vs `EGP`).
6. Direct-owner payment isolation (`PaymentSource = 'مالك مباشر'`, custody unchanged).
7. Engineer custody receipt settlement (deducts exact custodian's balance, blocks insufficient custody).
8. Reversal / atomic cancellation symmetry (restores receipt capacity, party liability, and custody while keeping parent receipt `مرحّل`).
9. PostgreSQL 16 concurrency stress (parallel requests for last remaining balance → exactly 1 succeeds, 1 rejects cleanly).
10. Idempotency / duplicate reference protection.
11. Permissions & project isolation (`403` / cross-project rejection).
12. XLSX export parity (`/api/reports/projects/{id}.xlsx`, Supplier & Contractor XLSX, zero `#REF!`).
13. `SupplierMaterialReservations` regression guard (100% untouched and green).

---

## H. CI, Testing, Backup, GHCR, DEP-08.3 Deployment & Rollback

- **4 Mandatory GitHub Actions Workflows:** `EMG CI` (`ci.yml`), `EMG Reporting Acceptance` (`reporting-acceptance.yml`), `Project Execution Monitoring Acceptance` (`execution-monitoring-acceptance.yml`), `Unified Operation Entry PostgreSQL Acceptance` (`unified-operation-entry-postgres.yml`).
- **Immutable Images:** Built via `build-images.yml` (`linux/amd64`, GHCR digest `@sha256:...` matching accepted commit SHA).
- **Production Deployment (`docs/DEP-08.3-Deployment-Runbook.md` + `.agents/skills/emg-production-deployment/SKILL.md`):**
  - Requires explicit owner authorization immediately before execution.
  - Because PHASE 03 adds Migration #51, deployment MUST use **`DEP-08.3` Migration Mode**: pre-deployment encrypted backup (`BACKUP_CATEGORY=manual /opt/emg/backup/emg-backup-run.sh`) + off-host SHA-256 verification → one-shot Migration #51 without recreating PostgreSQL → application-only image replacement (`--no-deps --no-build --pull never`) → health/CSRF/401/log verification → post-deployment encrypted backup → manual owner browser acceptance.
  - **Rollback:** Application-only rollback via preserved timestamped override; never auto-downgrade or auto-restore PostgreSQL without explicit owner authorization.

---

## I. Known Accounting Issues & Audit Risks

1. **Pre-existing `AdvancesService.Ledger.cs` bug:** `ReadCanonicalPartyLiquidityAsync` omits `site_movements` with `SupplierId != null`, causing `effectiveSettlements` and `outstandingSupplierObligations` in `GET /api/advances/ledger` to under-report supplier site movements (must be fixed in PHASE 03).
2. **`PaymentCustodyGuard.cs` office-source behavior:** Currently returns early for `PaymentSource != 'مهندس'`; under PHASE 03, receipt-backed settlements enforce `amount <= receipt.Remaining`, preventing overspending a receipt.
3. **Legacy `AdvanceAllocations` coexistence:** Existing historical allocations (including Oraby Project 84's 33 section allocations) have `NULL` payment FKs and must continue contributing to `IncomingByCategory` without double-counting cash.
4. **Strict guardrail:** Never alter `SupplierMaterialReservations` or `SourceEntityType = 'supplier-reservation'`.

---

## J. Exact Next Actions for the Laptop Developer

1. Complete laptop environment setup using `docs/EMG-LAPTOP-SETUP.md`.
2. Sync `D:\mohabx116\EMG-application` cleanly to `origin/main` (fast-forward only) and verify HEAD SHA matches this handoff checkpoint.
3. Read `AGENTS.md`, `.agents/skills/emg-development-standards/SKILL.md`, and the three `docs/funding-settlement/PHASE-03-*.md` files.
4. Start **PHASE 03 Backend implementation (Codex)** first: Migration #51 → `AdvancesService` settlement endpoints & atomic cancellation → `AdvancesService.Ledger.cs` fix → all 13 PG16 tests + safe regression suite.
5. Implement **PHASE 03 Frontend UI (Antigravity)** against the verified Backend contract, verify responsive desktop/mobile RTL + XLSX exports, run all 4 CI workflows to green, and stop for owner authorization before any production deployment.
