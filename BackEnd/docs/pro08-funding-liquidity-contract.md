# PRO-08 Funding and Liquidity Backend Contract

Status: PRO-08 backend acceptance complete; frontend implementation is out of scope for Codex.

## Canonical endpoints

The existing funding ledger is the authoritative read model; no second ledger is introduced.

| Method | Route | Permission | Purpose |
|---|---|---|---|
| GET | `/api/advances?projectId={id}` | `advances.view` | Authorized owner receipts, with active allocation totals. |
| GET | `/api/advances/ledger?projectId={id}&currency=EGP` | `advances.view` | Funding, historical evidence, direct funding, active allocations, currency totals and warnings. |
| GET | `/api/advances/{advanceId}/allocations` | `advances.view` | Active allocations for one receipt. |
| GET | `/api/advances/{advanceId}/allocation-targets` | `advances.allocate` | Eligible project targets. |
| POST | `/api/advances/{advanceId}/allocations` | `advances.allocate` | Direct allocation; validates project, currency, receipt and target capacity. |
| PUT | `/api/advances/{advanceId}/allocations/{allocationId}` | `advances.allocate` | Correction with a non-empty reason. |
| DELETE | `/api/advances/{advanceId}/allocations/{allocationId}` | `advances.allocate` | Audited cancellation; releases attribution only. |

`currency` is optional and currently accepts `EGP` or `USD`. Invalid values return `404` from the ledger action without exposing project data. Project scope is enforced before data is returned. A missing project assignment does not authorize access through a direct ID.

`AdvanceLedger.Totals[*].Liquidity` is the additive canonical liquidity projection. It contains `recognizedOwnerFunding`, `officeReceipts`, `engineerReceipts`, `unattributedReceipts`, `directOwnerSettlements`, `activeAllocations`, `unallocatedReceiptCapacity`, `recognizedWorks`, `effectiveSettlements`, `actualOutgoingPayments`, `actualRefundsToOffice`, `actualRefundsToEngineers`, `totalActualCustodyRefunds`, `netActualCustodyExpenditure`, `restrictedMaterialReservationBalance`, `officeCash`, `engineerCash`, `combinedConfirmedCustody`, `clientAccountingBalance`, `officeFeeEntitlement`, `officeFeePayments`, `outstandingSupplierObligations`, `outstandingContractorObligations`, `unrestrictedPartyCredit`, `historicalFundingUnknown`, `warnings` and `engineerCustodyPositions`. Effective settlements, supplier/contractor liability and available credit are read through the existing supplier and contractor party readers; they are not reconstructed by summing raw payment tables. `officeFeePayments` is actual fee cash paid, while allocated office funding remains a separate funding field. `officeCash`/`engineerCash` come from `ConfirmedCashMovements`; `clientAccountingBalance` must not be presented as physical cash.

## Financial semantics

- `AdvanceSummary.Amount` is recognized receipt funding.
- `AllocatedAmount` sums only allocations with `Status == "فعّال"`.
- `UnallocatedAmount` is receipt capacity not actively attributed; it is not physical cash. `Liquidity.unallocatedReceiptCapacity` is calculated only from posted `AdvancePayment` receipts and active allocations, excluding direct-owner settlements and historical schedules.
- `DueFromPayer` is an over-allocation warning amount, not a cash balance.
- `AdvanceLedger.Totals` contains works, payments, allocated funding and cash balance by currency.
- `FundingEntries` separates ordinary receipts, historical evidence and direct-owner settlement.
- `AllocationEntries` separates active allocations from historical allocation evidence.
- Cancelled allocations remain persisted for audit and no longer reduce unallocated capacity, cash, funding or recognized cost.
- Internal custody transfers, allocations, reservation deliveries and credit consumption are not additional owner receipts.

The ledger preserves historical unknowns and warnings. It does not convert currencies or turn incomplete historical opening/closing balances into zero.

## PRO-08.4 integration notes

- `effectiveSettlements` uses the canonical supplier obligations and contractor account-source readers, including their accepted reservation, refund, credit and credit-consumption semantics. Raw supplier/contractor payment sums are not used for this field.
- `actualOutgoingPayments` remains the confirmed physical external/engineer custody outflow. Effective settlement and cash expenditure are intentionally separate.
- `outstandingSupplierObligations`, `outstandingContractorObligations` and `unrestrictedPartyCredit` are project/currency isolated. `engineerCustodyPositions` preserves the custodian-level positions from the confirmed-cash reader.
- The application DI path supplies the canonical readers. Direct unit-test construction without those readers is supported only as a zero-party fixture fallback; production/API resolution always uses the injected readers.

## PRO-08.5 acceptance status

- Release build: PASS (six pre-existing compiler warnings, zero errors).
- Focused allocation, target, project-accounting and site-settlement regressions: 15/15 PASS.
- The ledger now adds posted standalone site settlements once to canonical effective settlements, coalesces empty eligible-receipt capacity to `0`, and caches each project/currency party read within a ledger request.
- The required real HTTP/XLSX campaign was not completed in this workstation because the acceptance runner requires Python and neither `python` nor the `py` launcher is installed; the Windows Store `python.exe` alias only returned the installation prompt. No financial acceptance result is inferred from the successful build/unit tests.
- Superseding execution evidence: `signed_cash.py` completed with `PRO-08 SIGNED CASH ACCEPTANCE: PASS` and exit code `0`. The disposable reservation harness `BackEnd/tests/acceptance/run_pro08_reservation_qa.ps1` completed with `PRO-08 RESERVATION ACCEPTANCE: PASS`; its exact XLSX numeric values included restricted funding `2,000,000`, consumed `700,000`, remaining `1,300,000`, and the monetary/refund, fixed-quantity/reversal and concurrency assertions passed. The earlier missing-Python note is retained as historical execution context only.
- Final integrated party/project execution: `party_project_accounts.py` completed through the same Release API/PostgreSQL harness. It passed EGP/USD isolation, 100-project pagination and stable totals, assigned/unassigned project and direct-ID scope, invoice component non-duplication, dated balances, contractor deductions, project-specific XLSX typed-cell checks, and the direct PRO-08 liquidity assertion: Project A funding `200,000`, effective settlements `20,000`, actual outgoing `20,000`, unallocated receipt capacity `200,000`, with `engineerCustodyPositions` present.
- Final performance gate: the authenticated 100-project disposable PostgreSQL run passed functionally after batched canonical reads. Warm median timings were one project `193.14ms`, ten repeated project reads `221.62ms`, one hundred repeated project reads `204.88ms`, unfiltered portfolio `3,958.25ms`, EGP `4,134.72ms`, and USD `3,941.89ms`. The fixture exposed `100` authorized associated projects and the portfolio response remained currency-separated. Temporary EF Core command logging recorded `57,609` commands including startup and fixture setup, down from `95,500` before batching; this diagnostic count was QA-only and was not enabled in production.
- The optimization removed repeated per-project supplier/contractor canonical reads and grouped allocation, receipt-funding, reservation and site-settlement queries by project/currency. Financial values, authorization and currency isolation remained unchanged. Portfolio warm latency stabilized around 4 seconds on this Windows disposable environment; the owner-approved gate accepts this result as non-excessive after the query reduction and correctness checks.
- The performance script also asserted the PRO-08 project liquidity projection directly: recognized funding `200,000`, effective settlements `20,000`, actual outgoing payments `20,000`, unallocated receipt capacity `200,000`, and the engineer-custody-position projection field. Existing signed-cash, reservation, allocation concurrency/idempotency, XLSX and financial regression evidence remains valid and was not duplicated.

## Mutation rules and errors

All allocation mutations require the existing action permission, effective project assignment, active posted receipt, supported currency, positive `decimal(18,2)` amount and target capacity. PostgreSQL row/advisory locks serialize competing receipt and target allocations. Expected invalid or stale operations return the existing controlled `400`/`404` responses; no new approval or review workflow is introduced.

Example response fragment:

```json
{
  "id": 17,
  "projectId": 3,
  "amount": 1000000,
  "currency": "EGP",
  "allocatedAmount": 300000,
  "unallocatedAmount": 700000,
  "dueFromPayer": 0,
  "balanceStatus": "مسجلة",
  "status": "مرحّل"
}
```

The UI must label allocation as `تخصيص تمويلي` and physical cash as `الرصيد النقدي الفعلي`. It must not calculate either value independently or display allocation as a payment.

## Reused canonical readers

The implementation reuses `HistoricalFundingBasis`, `CustodyPositionReader`, `CustodyTransferReader`, `FinalAccountsService`, `AdvancesService.Ledger`, supplier/contractor settlement readers and the existing reservation financial rules. Material reservation balances remain restricted balances and are not subtracted from office cash a second time.

No PRO-08 migration was required for this slice.
