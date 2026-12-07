# PRO-08 Funding and Liquidity Backend Contract

Status: backend slice implemented on `18908ccff1984be0d7a8fd8402d7868055405e59` plus the current PRO-08 changes. Frontend implementation is out of scope for Codex.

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

`AdvanceLedger.Totals[*].Liquidity` is the additive canonical liquidity projection. It contains `recognizedOwnerFunding`, `officeReceipts`, `engineerReceipts`, `unattributedReceipts`, `directOwnerSettlements`, `activeAllocations`, `unallocatedReceiptCapacity`, `recognizedWorks`, `effectiveSettlements`, `actualOutgoingPayments`, `actualRefundsToOffice`, `actualRefundsToEngineers`, `totalActualCustodyRefunds`, `netActualCustodyExpenditure`, `restrictedMaterialReservationBalance`, `officeCash`, `engineerCash`, `combinedConfirmedCustody`, `clientAccountingBalance`, `officeFeeEntitlement`, `officeFeePayments`, `outstandingSupplierObligations`, `outstandingContractorObligations`, `unrestrictedPartyCredit`, `historicalFundingUnknown` and `warnings`. `officeCash`/`engineerCash` come from `ConfirmedCashMovements`; `clientAccountingBalance` is the existing accounting balance and must not be presented as physical cash. Supplier obligations are populated from the canonical final-account reader where supported; contractor obligations and unrestricted party credit remain nullable until a shared project-level party reader is available.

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
