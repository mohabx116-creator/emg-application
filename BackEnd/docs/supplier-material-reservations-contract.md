# Supplier Material Reservations Contract

Reservation funding is a custody-funded supplier payment marked
`SourceEntityType = supplier-reservation`. It is excluded from effective supplier
settlement and exposed separately as a restricted balance. A delivered supply
consumes that balance and becomes one ordinary supplier obligation; delivery does
not create another payment.

Endpoints (all require authentication and effective project scope):

- `GET /api/suppliers/{supplierId}/reservations[?projectId={projectId}]`
- `GET /api/suppliers/{supplierId}/reservations/{reservationId}`
- `POST /api/suppliers/{supplierId}/reservations` (`suppliers.payments-create`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/deliveries` (`suppliers.supplies-create`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/refund` (`transactions.cancel`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/cancel` (`transactions.cancel`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/deliveries/{deliveryId}/reverse` (`transactions.cancel`)

The current supplier payment contract supports EGP. Fixed-quantity reservations
must retain their original unit price. Unused balance must be refunded before a
reservation can be closed. Refunds preserve the original payment and record the
actual recipient through the canonical financial-resolution model.

When `projectId` is supplied, filtering is performed inside the authorized
database query. Omitted `projectId` preserves the existing unfiltered response
shape while returning only projects visible through the effective
`suppliers.view` scope. A direct reservation ID is subject to the same scope.

```json
{
  "id": 12, "supplierId": 7, "projectId": 41, "currency": "EGP",
  "mode": "fixed-quantity", "reservationNumber": "RES-41-001",
  "materialName": "رمل", "unit": "م3", "originalFundedAmount": 50000,
  "remainingFundedAmount": 30000, "reservedQuantity": 100,
  "receivedQuantity": 40, "fixedUnitPrice": 500, "status": "فعّال",
  "deliveries": [{ "id": 3, "supplierSupplyId": 88, "amount": 20000,
    "quantity": 40, "unitPrice": 500, "status": "مرحّل" }]
}
```

`remainingFundedAmount` and `reservedQuantity` are restricted reservation
balances, not unrestricted credit, receivables, owner funding or additional cash.
Historical records are not inferred or reclassified by this feature.

## Direct delivery posting

An authorized delivery submission is posted atomically. The linked supplier
supply and delivery are created as `مرحّل`, the restricted funded balance and
fixed quantity are consumed immediately, and the ordinary supplier obligation
is recognized once. There is no separate technical or financial approval
endpoint, review queue, amount cap, or self-approval step. The serializable
project lock prevents concurrent deliveries from over-consuming money or
quantity. Legacy rows that are still `للمراجعة` remain historical, visible and
unposted; they are not silently approved by this change.

`pendingAllocatedAmount` and `pendingAllocatedQuantity` continue to describe
such legacy rows only. New delivery responses have zero pending allocation and
show the consumed reservation balance directly.

Delivery reversal is an audited status transition. It restores the restricted
reservation balance and quantity, cancels the linked supply, and creates no cash
refund or new payment. Repeated reversal is rejected. Funding and consumption
actions are available only in the project-specific supplier account; Level 1 and
Level 2 account views are read-only.

The repeatable authenticated acceptance script uses the bootstrap administrator
only to provision synthetic users and project assignments inside disposable QA.
It then uses independent generated creator, accountant-approver and restricted
sessions; no owner credentials or committed secrets are required.

## Acceptance evidence

`BackEnd/tests/acceptance/supplier_material_reservations_http.py` was executed
against a fresh disposable PostgreSQL database and the Release API with real
CSRF/session authentication. It passed monetary funding and two deliveries,
unused refund, fixed-price enforcement, delivery reversal and the project XLSX
reservation-field check. The temporary database, API process and container were
removed after execution. The four required GitHub workflows also passed on the
implementation SHA before this final D2 documentation/fix commit.
