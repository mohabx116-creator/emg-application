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

| # | Exact migration identifier | Expected change | Risk / validation |
|---:|---|---|---|
| 1 | `20261107161437_InitialProjects` | Initial project schema | Baseline tables/indexes |
| 2 | `20261107162900_SecurityFoundation` | Security foundation | Validate authentication tables |
| 3 | `20261107163958_SuppliersFoundation` | Supplier foundation | Validate supplier relationships |
| 4 | `20261107164653_SupplierPayments` | Supplier payments | Validate payment totals |
| 5 | `20261107164935_Attachments` | Attachments | Validate file references |
| 6 | `20261107165511_SiteMovements` | Site movements | Validate movement ledger |
| 7 | `20261107174102_SiteExpenseFields` | Site expense fields | Validate additive fields |
| 8 | `20261107174543_Excavation` | Excavation work | Validate work indexes |
| 9 | `20261107174817_Concrete` | Concrete work | Validate work indexes |
| 10 | `20261107175050_Steel` | Steel work | Validate work indexes |
| 11 | `20261107175406_Finishing` | Finishing work | Validate work indexes |
| 12 | `20261107175737_Advances` | Advances | Validate advance ledger |
| 13 | `20261107180549_WorkflowAudit` | Workflow audit | Validate audit history |
| 14 | `20261107181014_Attendance` | Attendance | Validate attendance records |
| 15 | `20261107182045_Notifications` | Notifications | Validate notification references |
| 16 | `20261108123824_ProfileAndRolePermissionScopes` | Profile and permission scopes | Authorization-sensitive; validate scope rows |
| 17 | `20261108131050_SecurityAuditLogs` | Security audit logs | Validate security history |
| 18 | `20261108204539_AdvanceAllocationAccountCategory` | Advance allocation categories | Validate category links |
| 19 | `20261108210702_WorkAccountCategories` | Work account categories | Validate category links |
| 20 | `20261110114518_SupplierWorkflow` | Supplier workflow | Validate approval transitions |
| 21 | `20261114201348_AuthSessions` | Authentication sessions | Validate login and CSRF |
| 22 | `20261122005527_HistoricalImportStaging` | Historical import staging | No historical writes during preflight |
| 23 | `20261122095415_ContractorStatementFoundation` | Contractor statements | Validate statement foundation |
| 24 | `20261122100016_ContractorStatementFoundationFollowup` | Contractor statement follow-up | Validate statement compatibility |
| 25 | `20261126153411_SupplierInvoiceAggregate` | Supplier invoice aggregate | Validate invoice/payment reconciliation |
| 26 | `20261126194940_HistoricalOperationalReadiness` | Historical operational readiness | Validate provenance constraints |
| 27 | `20261126200039_DirectOwnerContractorPayments` | Direct-owner contractor payments | Validate no duplicate owner funding |
| 28 | `20261127000500_AdvancePaymentCurrency` | Advance payment currency | Validate EGP/USD/EUR isolation |
| 29 | `20261127020000_HistoricalFundingSchedules` | Historical funding schedules | Validate read-only baseline controls |
| 30 | `20261127030000_HistoricalWorkLedger` | Historical work ledger | Validate provenance and totals |
| 31 | `20261127040000_HistoricalAccountSettlements` | Historical account settlements | Validate settlement provenance |
| 32 | `20261129185131_SiteMovementSettlements` | Structured site settlements | Validate outstanding/correction/concurrency |
| 33 | `20261129212410_ContractorPaymentLifecycle` | Contractor payment lifecycle | Validate approval and idempotency |
| 34 | `20261129231808_ProjectCustodyDesignation` | Project custody designation | Validate active eligible users only |
| 35 | `20261129232240_AdvanceReceivingCustody` | Advance receiving custody | Validate project/currency constraints |
| 36 | `20261130075833_ProjectCustodyTransfers` | Project custody transfers | Validate atomic balances and audit history |
| 37 | `20261130081901_CustodyPaymentAttribution` | Custody payment attribution | Validate available balance and provenance |
| 38 | `20261130083429_OfficeFeePayments` | Office-fee payments | Validate accrued/paid/outstanding separation |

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

**Rehearsal status:** pending. No backup/restore rehearsal was executed during
ACC-P7; production backup execution and restoration remain separately
owner-authorized operations.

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
