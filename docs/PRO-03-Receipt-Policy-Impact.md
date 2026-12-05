# PRO-03 Receipt Policy — Read-only Impact Note

## Scope

This note records the development-time impact of the default office-receipt policy. It is not a historical posting approval and contains no production data. Existing historical rows with a null receiver remain unchanged and continue to be reported as `historical_unattributed` until their source evidence is reviewed.

## Classification contract

| Source condition | Custody result | Funding effect | Evidence basis |
| --- | --- | --- | --- |
| New owner receipt with no alternative receiver | Office | One owner receipt | `policy_default` |
| New owner receipt explicitly received by an engineer | Designated engineer | One owner receipt | `explicit` |
| Office-to-engineer custody transfer | Transfer only | No new funding | Transfer record |
| Direct owner supplier/contractor settlement | Direct settlement | No custody cash | Payment source/reference |
| Funding allocation | Allocation only | No new funding or payment | Allocation record |
| Legacy receipt with null receiver | Unknown recipient | Existing funding preserved; custody remains unresolved | Historical source review required |

## Isolated reconciliation

The focused regression fixture records a new 100.00 EGP receipt without a receiver and a legacy 25.00 EGP receipt with no receiver:

| Measure | Expected | Actual | Explanation |
| --- | ---: | ---: | --- |
| Recognized receipt total | 125.00 | 125.00 | Both posted receipts remain funding once |
| Confirmed office custody | 100.00 | 100.00 | New receipt uses the office default |
| Unattributed historical receipt | 25.00 | 25.00 | Legacy null receiver is not silently reclassified |
| Recognized works | 0.00 | 0.00 | No work or allocation was created |
| Duplicate allocation/payment | 0 | 0 | No allocation was created by receipt creation |

The explicit engineer-recipient regression remains covered by `AdvanceAllocationTargetsTests`; it preserves the engineer custodian and recognizes the receipt once.

## Historical production impact

No production database or `emg_restore` was accessed for this change. Consequently, no project/currency row-level historical reclassification is authorized or claimed here. Before any historical correction, an owner-approved read-only extract must populate the same columns: project, currency, source reference, prior receiver classification, proposed office/engineer custody, direct-owner settlements, custody before/after, owner funding before/after, works before/after, and explanation. A custody-only reclassification must reconcile funding and works to identical totals.

## Diagnostics

Existing final-account diagnostics remain visible in the authorized financial report details view. Historical uncertainty, missing source evidence, and actionable cash inconsistencies remain warnings; they are not converted to zero values or hidden from the dashboard/report consumers.
