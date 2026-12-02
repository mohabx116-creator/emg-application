# HOTFIX-03 API Contract

## Scope

Backend-only transaction lifecycle and contractor-account correction. Frontend contracts remain compatible; no production or database was accessed by this change.

## Root causes fixed

- `ContractorStatementService.GetContractorsAsync` aggregated historical statement rows but omitted posted `SiteMovement.ContractorId` rows.
- Contractor payments required a statement and had no source identity for a directly posted contractor movement, so a 20,000 EGP movement could not be settled through the contractor account without a second posting path.
- Movement correction/deletion did not treat an operational contractor payment as a financial dependency.
- Attachment upload allowed a 20 MB file but limited the complete multipart request to exactly 20 MB, rejecting valid files with multipart overhead.

## Contractor account contract

`GET /api/contractors` now includes effective posted site movements linked by `ContractorId`, scoped to the caller's assigned projects. The response keeps the existing balance shape and reports the movement as project work.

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

Exactly one source is allowed: an effective contractor statement or a direct contractor-linked site movement. The movement must be posted, belong to the same project and contractor, be an expense (not `وارد`), and not be supplier-invoiced or already statement-linked. Payments cannot exceed the source movement total; successive payments therefore produce 20,000 work, then 12,000 settled, then 8,000 outstanding.

The service deduplicates a movement when an effective contractor statement line references that same movement, using the statement source identity rather than counting both records.

## No-counterparty validation

For a no-counterparty movement, use `counterpartyType: "بدون طرف"`, `supplierId: null`, and `contractorId: null`. Supplier and contractor identifiers are mutually exclusive. Supported currencies are EGP, USD, and EUR where the endpoint already supports EUR; amount/quantity validation remains unchanged.

## Correction and cancellation

Movement correction remains project-scoped and permission-checked. A movement with effective advance allocation, settlement allocation, supplier invoice, contractor statement line, or contractor payment cannot be deleted. A linked contractor payment also prevents changing the movement's contractor, currency, or amount below the amount already paid. These failures return the existing endpoint's non-success response without mutating financial rows.

## Attachments

The per-file limit remains 20 MiB. The multipart request limit is 21 MiB to account for form boundaries and headers. Contractor-payment and contractor-statement attachments use the related project's normal attachment permission and scope checks. Uploads remain under the application `uploads` root and database failure removes the newly written file.

## Accounting invariant

Ordinary posted expense movements increase recognized project works only. Owner-direct funding remains a separate recognized funding path; direct settlement handling is not duplicated as ordinary owner funding. Contractor settlement changes the contractor outstanding balance, not project works a second time.

## Cache and permissions

Contractor reads and payment writes retain the existing authorization and project-assignment checks. Existing service/controller cache invalidation paths are unchanged; the new source identity is persisted so subsequent reads and reports can reconcile the same movement without duplicate recognition.

## Migration

`20261202130000_ContractorSiteMovementAttribution` adds nullable `contractor_payments.SiteMovementId`, an index, and a restrict foreign key to `site_movements`. It is intentionally not applied by this task.
