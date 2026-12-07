# Supplier Material Reservations Contract

Reservation funding is a custody-funded supplier payment marked
`SourceEntityType = supplier-reservation`. It is excluded from effective supplier
settlement and exposed separately as a restricted balance. A delivered supply
consumes that balance and becomes one ordinary supplier obligation; delivery does
not create another payment.

Endpoints (all require authentication and effective project scope):

- `GET /api/suppliers/{supplierId}/reservations`
- `GET /api/suppliers/{supplierId}/reservations/{reservationId}`
- `POST /api/suppliers/{supplierId}/reservations` (`suppliers.payments-create`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/deliveries` (`suppliers.supplies-create`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/refund` (`transactions.cancel`)
- `POST /api/suppliers/{supplierId}/reservations/{reservationId}/cancel` (`transactions.cancel`)

The current supplier payment contract supports EGP. Fixed-quantity reservations
must retain their original unit price. Unused balance must be refunded before a
reservation can be closed. Refunds preserve the original payment and record the
actual recipient through the canonical financial-resolution model.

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
