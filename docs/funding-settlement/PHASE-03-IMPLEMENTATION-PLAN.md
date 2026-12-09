# PHASE 3 — IMPLEMENTATION PLAN, MIGRATION ASSESSMENT & TEST MATRIX

> **Status:** Proposal Only (**AUDIT ONLY — NO CODE OR SCHEMA CHANGES APPLIED YET**).
> **Agent Ownership (`AGENTS.md`):** **Codex** owns all Backend, EF Core migration, API contracts, accounting logic, concurrency, and integration tests; **Antigravity** owns Frontend UI/UX (`Advances`, `AdvanceDetails`, `FundingAllocationDialog`, Arabic RTL presentation, responsive browser acceptance).
> **Strict Exclusion:** Zero changes to `SupplierMaterialReservations`, reservation deliveries, refunds, approvals, APIs, or UI.

---

## 1. Migration Assessment — Is an Additive Migration Truly Necessary?

**VERDICT: YES — One minimal, strictly additive, 100% backward-compatible Migration (#51) is genuinely required.**

### Why Existing 50-Migration Schema Is Insufficient
1. `supplier_payments`, `contractor_payments`, and `site_movement_settlements` currently have **no `AdvancePaymentId` column**, making direct receipt-to-payment foreign-key traceability impossible.
2. `advance_allocations` currently has `SupplierPaymentId` but **lacks `ContractorPaymentId` and `SiteMovementSettlementId`**, so contractor and partyless settlements cannot be linked to `advance_allocations`.
3. `site_movement_settlements` lacks `SourceEntityType` / `SourceEntityId` (unlike `supplier_payments`, `contractor_payments`, and `advance_allocations` Migration #50), preventing line-level XLSX projection of partyless specialized expenses (like Oraby EGP 600).

### Proposed Minimal Additive Migration #51 (`AddReceiptSettlementLinks`)
All columns are **nullable**, zero existing rows are altered, zero destructive DDL:
1. `supplier_payments`: add `"AdvancePaymentId" integer NULL` + FK to `advance_payments("Id") ON DELETE RESTRICT` + index.
2. `contractor_payments`: add `"AdvancePaymentId" integer NULL` + FK to `advance_payments("Id") ON DELETE RESTRICT` + index.
3. `site_movement_settlements`: add `"AdvancePaymentId" integer NULL` + FK to `advance_payments("Id") ON DELETE RESTRICT`, plus nullable `"SourceEntityType" varchar(40) NULL` & `"SourceEntityId" integer NULL` + composite index.
4. `advance_allocations`: add `"ContractorPaymentId" integer NULL` (FK to `contractor_payments`) and `"SiteMovementSettlementId" integer NULL` (FK to `site_movement_settlements`) + indexes.

- **Backward Compatibility:** Safe during rolling upgrade (`DEP-08.3` Migration Mode); all historical rows (including Oraby Project 84) retain `NULL` cleanly without altering any historical balance.

---

## 2. Minimal Implementation Scope & Affected Files

### Backend (Codex Ownership)
1. **Entities & EF Configuration:**
   - `BackEnd/src/EMG.Domain/Entities/SupplierPayment.cs` (`AdvancePaymentId`)
   - `BackEnd/src/EMG.Domain/Entities/ContractorPayment.cs` (`AdvancePaymentId`)
   - `BackEnd/src/EMG.Domain/Entities/SiteMovementSettlement.cs` (`AdvancePaymentId`, `SourceEntityType`, `SourceEntityId`)
   - `BackEnd/src/EMG.Domain/Entities/AdvanceAllocation.cs` (`ContractorPaymentId`, `SiteMovementSettlementId`)
   - `BackEnd/src/EMG.Infrastructure/Db/EmgDbContext.cs` + new Migration #51
2. **Receipt-Funded Atomic Settlement Endpoint & Service:**
   - `BackEnd/src/EMG.WebApi/Modules/Advances/Controllers/AdvancesController.cs` — add `POST /api/advances/{advanceId:int}/settlements` (permission: `advances.allocate` + party payment permission or unified settlement grant) and `GET /api/advances/{advanceId:int}/settlement-targets` (returns all unpaid Supplier, Contractor, and Partyless obligations in the receipt's project & currency with exact remaining balance).
   - `BackEnd/src/EMG.WebApi/Modules/Advances/Services/AdvancesService.cs` + `AdvancesService.Targets.cs` — implement `SettleFromAdvanceAsync` inside a single `SERIALIZABLE` / row-locked transaction that atomically inserts the actual payment (`SupplierPayment` / `ContractorPayment` / `SiteMovementSettlement`) + paired `AdvanceAllocation` + `WorkflowAction` + `SecurityAuditLog`. Prevent creating unlinked earmark-only allocations for unpaid party obligations when the settlement flow is used.
3. **Fix Pre-Existing `AdvancesService.Ledger.cs` Bug:**
   - `BackEnd/src/EMG.WebApi/Modules/Advances/Services/AdvancesService.Ledger.cs` — include supplier-linked `site_movements` in `ReadCanonicalPartyLiquidityAsync` so `effectiveSettlements` and `outstandingSupplierObligations` match `FinalAccountsService` and `PartyAccountsController` 100%.
4. **Atomic Cancellation & Reversal Symmetry:**
   - `BackEnd/src/EMG.WebApi/Modules/Transactions/Services/TransactionCorrectionService.AtomicCancel.cs` & `AdvancesService.CancelAllocationAsync` — cancelling a receipt-funded settlement (or its parent work) cancels BOTH the payment row and its paired `AdvanceAllocation` atomically, restoring receipt balance, party liability, and custody cash without fabricating cash.
5. **XLSX Reporting (Optional 6-line Enhancement):**
   - `BackEnd/src/EMG.WebApi/Modules/Reports/Services/ReportsService.FinishingProjection.cs` — map `site_movement_settlements` with `SourceEntityType = 'finishing'` directly into `finishingMap` (Column K).

### Frontend (Antigravity Ownership — Preserving Approved Berry Visual Identity)
1. `FrontEnd/src/api/emg.ts` — add typed client functions for `getAdvanceSettlementTargets` and `settleFromEmgAdvance`.
2. `FrontEnd/src/ui-component/emg/FundingAllocationDialog.tsx` — convert/upgrade the dialog into a plain-Arabic **"تسوية التزام من الدفعة"** flow: pick an owner receipt (showing exact remaining cash), pick an unpaid Supplier/Contractor/Partyless obligation (showing exact remaining balance), enter partial or full amount, and submit one atomic settlement.
3. `FrontEnd/src/Modules/EMG/AdvanceDetails/index.tsx` & `FrontEnd/src/Modules/EMG/Advances/index.tsx` — show each receipt's actual linked settlements (`SupplierPayment` / `ContractorPayment` / `SiteMovementSettlement`) with clickable links and remaining unspent receipt balance; remove misleading "reservation" wording for ordinary party settlements.
4. `FrontEnd/src/Modules/EMG/Advances/FundingLiquidityOverview.tsx` — keep existing approved layout; ensure labels clearly distinguish `رصيد الدفعة غير المصروف` from `حجوزات الخامات المقيدة` (material reservations untouched).

---

## 3. Mandatory Test Matrix (PostgreSQL 16 + API + XLSX + Browser)

| # | Scenario | Expected Verification Assertion |
|---:|---|---|
| 1 | **500,000 EGP 3-Receipt / 4-Party Scenario** (R1 200k, R2 150k, R3 150k → Sup A 100k, Sup B 80k, Con A 120k, Con B 70k in 7 steps) | All 4 parties remaining = `0`; `R1=0, R2=10k, R3=120k`; `OfficeCash=130k`; `TotalWorks=370k`; `TotalFunding=500k`; `ClientBalance=+130k`; zero duplicate recognition; zero reserved party balance. |
| 2 | **Partial Settlement Only** (R1 200k settles 30k of Sup A 100k, stops) | Sup A remaining = `70k`; R1 remaining = `170k`; `OfficeCash=170k`; no artificial 30k reservation. |
| 3 | **Multi-Receipt Settlement of One Obligation** (Sup A 100k settled by R1 30k + R2 40k + R3 30k) | 3 distinct `SupplierPayment` rows with `AdvancePaymentId = R1, R2, R3`; Sup A remaining = `0`; all 3 traceable in statement & XLSX. |
| 4 | **Overpayment & Over-Allocation Rejection** (Attempt `amount > obligation.remaining` or `amount > receipt.remaining`) | Rejected with actionable Arabic `400`; zero DB mutation. |
| 5 | **Currency Mismatch Rejection** (USD receipt settling EGP obligation) | Rejected with `400`; USD and EGP ledgers remain strictly separated. |
| 6 | **Direct-Owner Payment Isolation** (`PaymentSource = 'مالك مباشر'`) | Increases `TotalIncoming` and reduces party liability; `AdvancePaymentId = NULL`; `OfficeCash` and `EngineerCash` unchanged. |
| 7 | **Engineer Custody Receipt Settlement** (Receipt with `ReceivingCustody = 'engineer'`) | Creates payment with `PaymentSource = 'مهندس'`, `PayingCustodianId = R.ReceivingCustodianId`; reduces that engineer's custody; rejects if insufficient. |
| 8 | **Reversal / Atomic Cancellation** (Cancel `SP#3` 40k from R2, or cancel parent work) | Both `SP#3` and paired `AdvanceAllocation` become `ملغى`; R2 remaining restores by `+40k`; Sup A remaining restores by `+40k`; `OfficeCash` restores by `+40k`; R2 receipt itself remains `مرحّل`. |
| 9 | **Concurrency Stress (PG16 Parallel Requests)** (2 concurrent requests trying to spend the last 50k of R1 or settle the last 50k of Sup A) | Exactly 1 succeeds (`200`), 1 fails cleanly (`400`/`409`); zero negative receipt balance, zero overpayment. |
| 10 | **Idempotency / Duplicate Reference Guard** | Repeated request with same reference rejected cleanly without duplicating payment or allocation. |
| 11 | **Permissions & Project Scoping** | Cross-project receipt/obligation pairing rejected; unauthorized user receives `403`. |
| 12 | **XLSX Export Parity** | `/api/reports/projects/{id}.xlsx`, Supplier XLSX, and Contractor XLSX show exact Column K settlements, zero `#REF!`, zero stale caches. |
| 13 | **Material Reservation Regression Guard** | Existing `SupplierMaterialReservations` create, deliver, refund, and cancel tests remain 100% green and untouched. |

---

## 4. Deployment & Rollback Considerations (`DEP-08.3` Migration Mode)

- **Deployment:** Requires `DEP-08.3` Migration Mode (pre-deployment encrypted backup + off-host SHA-256 → one-shot Migration #51 without recreating PostgreSQL → immutable Backend & Frontend image rollout `--no-deps --no-build --pull never` → post-deployment backup → manual owner browser acceptance).
- **Rollback:** Application-only rollback to the prior immutable image digests is technically backward-compatible because Migration #51 adds only nullable columns/indexes; however, if new receipt-funded settlements have already been written, rollback requires explicit owner review and authorization (never auto-downgrade or auto-restore PostgreSQL).
