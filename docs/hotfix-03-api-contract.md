# HOTFIX-03 API Contract

## Scope

Backend-only transaction lifecycle and contractor-account correction. Production was not accessed. Acceptance used a disposable PostgreSQL 16 database on a loopback port.

## Root causes fixed

- `ContractorStatementService.GetContractorsAsync` aggregated historical statement rows but omitted posted `SiteMovement.ContractorId` rows.
- Contractor payments required a statement and had no source identity for a directly posted contractor movement, so a 20,000 EGP movement could not be settled through the contractor account without a second posting path.
- Movement correction/deletion did not treat an operational contractor payment as a financial dependency.
- Attachment upload allowed a 20 MB file but limited the complete multipart request to exactly 20 MB, rejecting valid files with multipart overhead.

## Contractor account contract

`GET /api/contractors` preserves `historicalBalances` for historical rows. Operational and statement rows are returned once under `accountSources`, with `sourceType`, `sourceId`, `obligation`, `paid`, `outstanding`, `statementId`, and `movementId`. `accountBalances` is an operational aggregate by project and currency. Historical operational links suppress the duplicate operational source while preserving the historical evidence.

`POST /api/contractors/{contractorId}/payments` accepts the existing payload plus optional `siteMovementId`:

```json
{
  "projectId": 17,
  "contractorStatementId": null,
  "siteMovementId": 481,
  "amount": 12000,
  "currency": "EGP",
  "paymentMethod": "نقدي",
  "paymentSource": "مكتب",
  "reference": "CM-481-01"
}
```

Exactly one source is allowed: an effective contractor statement or a direct contractor-linked site movement. A supplied `siteMovementId` that does not resolve to an eligible movement is rejected. The movement must be posted, belong to the same project and contractor, use the same currency, be an expense, and avoid supplier invoice or settlement ownership. Payments cannot exceed the source movement total. The response from `GET /api/contractors/payments` and the create-payment response include `siteMovementId`.

The service deduplicates a movement when an effective contractor statement line references that same movement. A statement may represent the unpaid remainder of a partially paid movement. A fully paid movement cannot be posted through a second statement path. Statement deductions reduce the canonical obligation and do not create another work row.

## No-counterparty validation

For a no-counterparty movement, use `counterpartyType: "بدون طرف"`, `supplierId: null`, and `contractorId: null`. Supplier and contractor identifiers are mutually exclusive. Site movements accept EGP and USD. Contractor statements and contractor payments accept EGP, USD, and EUR. Invalid counterparties, missing projects, unsupported currencies, and denied project access receive distinct Arabic validation responses.

## Correction and cancellation

Movement correction remains project-scoped and permission-checked. Both `DELETE /api/site-movements/{id}` and `DELETE /api/transactions/site-movement/{id}` use the same dependency checks. A movement with an effective advance allocation, supplier invoice, or historical link remains protected. Operational contractor and settlement links use a financial reversal path that marks the movement cancelled, keeps attachments, workflow history, and security audit evidence, and removes it from posted balances. Amount, currency, counterparty, measurement, and payment corrections are limited by allocations, settlements, contractor payments, supplier invoices, and statement links. Contractor payment correction and cancellation use the same source limits and statement synchronization.

## Attachments

The per-file limit remains 20 MiB. The multipart request limit is 21 MiB to account for form boundaries and headers. Contractor-payment and contractor-statement attachments use the related project's normal attachment permission and scope checks. Uploads remain under the application `uploads` root and database failure removes the newly written file.

## Accounting invariant

Ordinary posted expense movements increase recognized project works only. Owner-direct funding remains a separate recognized funding path; direct settlement handling is not duplicated as ordinary owner funding. Contractor settlement changes the contractor outstanding balance, not project works a second time.

## Cache and permissions

Contractor reads and payment writes retain the existing authorization and project-assignment checks. The persisted source identity lets subsequent reads and reports reconcile the same movement without duplicate recognition. Project and source advisory locks serialize custody, movement, statement, and contractor-payment operations.

## Migration

`20261202130000_ContractorSiteMovementAttribution` adds nullable `contractor_payments.SiteMovementId`, an index, a restrict foreign key to `site_movements`, and a generated migration Designer. Disposable PostgreSQL verification listed it as pending, upgraded from `20261201120411_ProjectTypes`, preserved an existing payment row, confirmed the index and foreign key, and reported no pending model changes.

## Acceptance evidence

`BackEnd/tests/hotfix03-acceptance.mjs` runs the disposable PostgreSQL upgrade and authenticated HTTP acceptance flow. The tested scenario began with 100,000 EGP funding and 60,000 EGP works. The contractor movement produced 80,000 EGP works, 100,000 EGP funding, and a 20,000 EGP client balance. A 12,000 EGP office payment produced 12,000 EGP paid and 8,000 EGP outstanding. The same flow verified source validation, statement linkage, deductions, concurrency, correction and reversal, attachment upload/download, and Structural, Finishing, and legacy account checks.
