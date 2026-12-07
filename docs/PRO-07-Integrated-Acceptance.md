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
