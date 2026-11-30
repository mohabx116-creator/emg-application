# ACC-P7 — Final Acceptance and Production Release Readiness

Status: **release-ready for owner review; production authorization required**

Accepted source SHA: `0564f4772528e9164197537b2355a2b8b8ced062`

This document records the final local and CI evidence without granting production
authorization. It does not reopen ACC-P1 through ACC-P6 and does not replace the
owner-controlled deployment runbooks.

## Historical acceptance

The previously accepted historical preview evidence remains **42 passed, 1
skipped**. The two approved classification artifacts could not be recovered from
either recorded audit directory or anywhere below `E:\mohabx_116`:

- `SEMANTIC_BLOCK_CLASSIFICATION.csv`
- `SOURCE_RECORD_CLASSIFICATION.csv`

Expected SHA-256 values remain the values in the ACC-P7 brief. No classification
evidence was fabricated, no original workbook was changed, and no historical
crosswalk was declared successful. This is the explicit unresolved ACC-P7 gate.

Minimum owner action: provide one approved copy of each file, preserving the
expected SHA-256 values, then run the existing
`UniversalImportCoverageCrosswalkTests` against that read-only evidence.

## Operational evidence

- `dotnet restore EMG.slnx`: passed.
- Backend Release build: passed; 3 existing compiler/analyzer warnings, 0 errors.
- Safe backend regression suite: **227 passed, 12 skipped, 0 failed**.
- The skips are fixture-gated or explicitly excluded by the safe CI filter; they
  are not reported as passes.
- Accepted reporting workflow: [46472405117](https://github.com/mohabx116-creator/emg-application/actions/runs/46472405117).
- Exact-SHA CI workflow: [46472405078](https://github.com/mohabx116-creator/emg-application/actions/runs/46472405078).
- Reporting evidence includes authenticated desktop/mobile browser checks,
  EGP/USD/EUR isolation, invalid-currency 400 behavior, XLSX parity, Oracle B,
  negative balances, office-fee separation and project-scope checks.

The local frontend `npm ci` retry was blocked by Windows `EPERM` while replacing
the locked `FrontEnd/node_modules/@esbuild/win32-x64/esbuild.exe`; consequently
the local `npm run build` retry is not claimed as passed. The exact accepted SHA
has a successful CI frontend build in the links above. No source files were
changed to work around the local lock.

## Migration manifest

The final model contains 38 ordered migrations. The idempotent SQL script was
generated outside the repository at `94,639` bytes using an explicit non-default
RC design-time endpoint; it was not executed against any database.

| Order | Migration | Expected change | Risk / validation |
|---:|---|---|---|
| 1–6 | `20261107161437_InitialProjects` through `20261107165511_SiteMovements` | Initial projects, security, suppliers, supplier payments, attachments and site movements | Baseline schema; validate table/index presence and migration history |
| 7 | `20261107174102_SiteExpenseFields` | Site movement expense fields | Additive columns; validate nullable/default behavior |
| 8–15 | `20261107174543_Excavation` through `20261107181014_Notifications` | Work categories, advances, workflow audit, attendance and notifications | Additive tables/indexes; validate foreign keys |
| 16 | `20261108123824_ProfileAndRolePermissionScopes` | Permission/profile scope SQL | Authorization-sensitive; validate scoped role rows and no bootstrap admin |
| 17–21 | `20261108131050_SecurityAuditLogs` through `20261114201348_AuthSessions` | Security audit, allocation/work categories, supplier workflow and sessions | Authentication/authorization; validate login, CSRF and audit writes |
| 22–25 | `20261122005527_HistoricalImportStaging` through `20261122100016_ContractorStatementFoundationFollowup` | Historical staging and contractor statement foundation | Historical compatibility; validate no historical writes during preflight |
| 26 | `20261126153411_SupplierInvoiceAggregate` | Supplier invoice aggregate and FK | Supplier totals; validate invoice/payment reconciliation |
| 27 | `20261126194940_HistoricalOperationalReadiness` | Historical operational-readiness structures | Readiness metadata only; validate provenance constraints |
| 28 | `20261126200039_DirectOwnerContractorPayments` | Direct-owner contractor payment support | Funding attribution; validate no duplicate owner funding |
| 29 | `20261127000500_AdvancePaymentCurrency` | Advance payment currency support | Currency isolation; validate EGP/USD/EUR separation |
| 30–32 | `20261127020000_HistoricalFundingSchedules` through `20261127040000_HistoricalAccountSettlements` | Historical funding, work ledger and account settlement structures | Historical provenance; validate read-only baseline controls |
| 33 | `20261129185131_SiteMovementSettlements` | Structured site settlements | Settlement aggregation/correction; validate outstanding and concurrency |
| 34 | `20261129212410_ContractorPaymentLifecycle` | Contractor payment lifecycle | Statement/payment workflow; validate approval and idempotency |
| 35 | `20261129231808_ProjectCustodyDesignation` | Project-scoped custody designation | Permission boundary; validate active eligible users only |
| 36 | `20261129232240_AdvanceReceivingCustody` | Custody attribution for advance receipts | Currency/project custody; validate constraints and FK |
| 37 | `20261130075833_ProjectCustodyTransfers` | Custody transfer ledger | Atomic balance movement; validate concurrency and audit history |
| 38 | `20261130081901_CustodyPaymentAttribution` | Paying-custody attribution | Supplier/contractor/site payment provenance; validate available balance |
| 39 | `20261130083429_OfficeFeePayments` | Office-fee payment recognition | Accrued vs paid vs outstanding; validate no funding duplication |

The source directory contains 38 migration files (the final count includes the
initial migration; the numbered ranges above intentionally group adjacent
entries). Production must compare this complete identifier manifest with
`__EFMigrationsHistory`, not with a migration count. The previous “31 applied”
observation is historical evidence only and is not current production evidence.

Required order is the identifier order above. Required validation is:

```sql
select "MigrationId", "ProductVersion"
from "__EFMigrationsHistory"
order by "MigrationId";
select current_database(), current_user, inet_server_addr(), inet_server_port(), version();
```

Production must use `DATABASE_APPLY_MIGRATIONS=false`; migrations, if approved,
must be applied explicitly and verified before image replacement. Application
rollback is not a database rollback.

## Immutable release package

The accepted source revision is available. The final immutable backend/frontend
GHCR digests and OCI revision labels are **not locally evidenced in this
workspace** and must be captured from the image-publication workflow for this
exact SHA before deployment. Do not substitute mutable tags or invent digests.

The release manifest must contain:

```text
source_sha=0564f4772528e9164197537b2355a2b8b8ced062
backend_image=ghcr.io/mohabx116-creator/emg-application/backend@sha256:<owner-approved-digest>
frontend_image=ghcr.io/mohabx116-creator/emg-application/frontend@sha256:<owner-approved-digest>
backend_oci_revision=0564f4772528e9164197537b2355a2b8b8ced062
frontend_oci_revision=0564f4772528e9164197537b2355a2b8b8ced062
```

The deployment script must verify both digests, both OCI revisions, Linux/amd64
architecture, the existing Compose project and persistent volume identities.

## Backup and recovery readiness

Use `docs/DEP-06-Backup-Recovery.md` and require one fresh verified recovery set
containing the encrypted PostgreSQL dump, uploads archive, Data Protection keys,
deployment metadata, `SHA256SUMS` and `COMPLETE`. The owner-controlled recovery
identity must remain off-host. A rehearsal must use disposable PostgreSQL 16 and
synthetic files only; it must verify checksums, decryption, `pg_restore`, schema,
uploads, keys and API health without targeting live production.

## Owner-authorized production checklist

1. Obtain explicit owner authorization and a maintenance/write-quiescence window.
2. Run read-only preflight: image/container digests, source labels, database identity, complete migration history, volumes, Caddy/HTTPS, storage and memory.
3. Verify the exact release manifest and the accepted SHA.
4. Create and independently verify the fresh recovery set.
5. Apply only explicitly approved migrations, with `DATABASE_APPLY_MIGRATIONS=false` for application startup.
6. Verify database identity, migration history and historical financial controls.
7. Deploy immutable backend/frontend images using `deploy-approved-images.sh`.
8. Verify health, authentication, HTTP 401 protection, authorized `/api/account/me`, robots/sitemap preservation, reports and XLSX parity.
9. If required, use `rollback-approved-images.sh`; do not downgrade the database automatically.
10. Obtain owner acceptance and record the deployed digests and smoke-test evidence.

No step above was executed during ACC-P7. No production database, Caddy config,
container, backup set or live customer data was accessed or changed.

## Final status

ACC-P7 is **release-ready with two explicit blockers**:

1. Historical classification files/crosswalk evidence are unavailable.
2. Immutable image digests for the exact accepted SHA require the image-publication
   workflow or owner-provided registry evidence.

Production deployment and final 100% acceptance remain pending explicit owner
authorization, current read-only production preflight, verified recovery backup,
and final owner acceptance.
