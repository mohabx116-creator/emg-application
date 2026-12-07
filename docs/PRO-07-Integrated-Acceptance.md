# PRO-07 Integrated Acceptance

## Current checkpoint

The accepted integrated baseline is `b18b2cdf0d029aeaf6fa490a3d909ebfd838adc8`.
This checkpoint adds the authorized reservation project filter and preserves the
existing PRO-07.2 frontend contract.

## Reservation filter

`GET /api/suppliers/{supplierId}/reservations?projectId={projectId}` filters in
the database query after applying the effective `suppliers.view` project scope.
Direct reservation reads use the same scope. Omitting the query parameter keeps
the existing response shape.

## Evidence

The D2 disposable PostgreSQL/API campaign passed monetary and fixed-quantity
funding, deliveries, refund, fixed-price rejection, delivery reversal and actual
XLSX reservation fields. The existing PRO-07.2 browser and the four baseline CI
workflows passed on the accepted integrated baseline. Final CI for this
checkpoint is required before deployment readiness is declared.

No production data, original workbooks or historical financial records were used.
The private original-workbook corpus remains incomplete; no complete workbook
parity claim is made.

## PRO-07.3-B evidence closure

On a fresh disposable PostgreSQL database and Release API, the command

```text
docker run ... python /tests/supplier_material_reservations_http.py
```

passed the authenticated monetary reservation, two deliveries, unused refund,
fixed contractual price, delivery reversal and project-account XLSX checks.
The Release backend build and frontend production build also completed. The
four required workflows passed on the integrated SHA
`7466e8d0c1eb49a3f551d8836bbbcc5b27f1fa5f`.

## Remaining blocker

PRO-07.3-C adds the reservation-specific receiving gate. Delivery creation now
uses `للمراجعة` for both the delivery and linked supplier supply, calculates
pending monetary/quantity allocations under a serializable project lock, and
does not post financial effects. Separate approve/reject endpoints use the
canonical supplier approval permission and write the decision, reservation
consumption, supply status and workflow/event history atomically. Refunds and
closure are blocked by unresolved pending allocations, while posted delivery
reversal remains audited and does not fabricate cash.

The existing D2 script must be run with two eligible authenticated users for
the approval phase because self-approval is rejected. Its earlier immediate-
posting assertions are no longer valid and are intentionally not reused as
PRO-07.3-C acceptance evidence.

The C3 acceptance script provisions synthetic creator, accountant-approver and
restricted users through the supported administrator API, assigns them only to
the synthetic project, and then exercises independent sessions for the
monetary and fixed-quantity oracles, pending allocation fields, approval,
rejection, refund, reversal and XLSX checks. Generated passwords exist only in
process memory and are never committed.
