# RELEASE-01 — Production Deployment Readiness Plan (REV-01..REV-05 + PRO-08)

> **Status:** PREPARATION ONLY — **NO PRODUCTION ACCESS, NO MIGRATION, AND NO DEPLOYMENT PERFORMED.**
> Execution requires explicit owner authorization immediately before commit/push, CI image build, additive migration #50, and application rollout per `docs/DEP-08.3-Deployment-Runbook.md`.

## 1. Release Scope & Baseline

- **Target Release:** Integrated Accounting Stabilization (`REV-01` through `REV-05`) + Funding & Liquidity Workspace (`PRO-08`).
- **Application Candidate SHA:** `1a39319c0cfba7daea152411efa138e69e11dd8b` on `main` (following integrated release `48ddfdc550638b5cb85942fb91b33ff7f8bcb632`; subsequent docs-only commits do not replace the application candidate).
- **Pre-Release Local Recovery Backup:** `E:\mohabx_116\EMG-backups\release-01-20261209\` (`emg-repo.bundle`, `working-tree.patch`, `untracked-implementation.zip`, `SHA256-MANIFEST.txt`).
- **Current Production Baseline:**
  - Host: `srv2193601` (`2.24.154.82`, SSH port `2222`, Compose project `emg-dep03b`, DB `emg`).
  - Running revision: restored Oraby checkpoint `42c2e82547107eea739ac191bc9a3a2e790abd03` (`41` projects, `16` users, `17` attachments, `23` uploads).
  - Migration baseline: **49 migrations**, ending at `20261207085215_SupplierMaterialReservations`.
  - Automatic startup migrations remain **strictly disabled** (`DATABASE_APPLY_MIGRATIONS=false`).
  - Admin bootstrap remains **strictly disabled** (`SECURITY_BOOTSTRAP_ADMIN_ENABLED=false`).

## 2. Additive Migration #50 Compatibility Review

- **Migration ID:** `20261209000550_AddAdvanceAllocationSourceLink`
- **File:** `BackEnd/src/EMG.Infrastructure/Db/Migrations/20261209000550_AddAdvanceAllocationSourceLink.cs`
- **DDL Operations (strictly additive & nullable):**
  1. `ALTER TABLE advance_allocations ADD COLUMN "SourceEntityId" integer NULL;`
  2. `ALTER TABLE advance_allocations ADD COLUMN "SourceEntityType" character varying(40) NULL;`
  3. `CREATE INDEX "IX_advance_allocations_SourceEntityType_SourceEntityId" ON advance_allocations ("SourceEntityType", "SourceEntityId");`
- **Compatibility:**
  - Zero destructive operations; zero existing rows modified or backfilled.
  - Existing historical allocations retain `NULL` source attribution cleanly.
  - Verified on fresh disposable PostgreSQL 16 across the complete 50-migration chain (`InitialProjects` → `AddAdvanceAllocationSourceLink`).
  - **Backward-compatible with existing application code** during the brief window between applying migration #50 and replacing API/Frontend containers, because both new columns are nullable and ignored by the 49-migration API binary.

## 3. Required CI & Immutable Image Gates (Before Deployment)

1. Application candidate `1a39319c0cfba7daea152411efa138e69e11dd8b` is pushed on `origin/main` (excluding `.codex-prod02-stamp.txt` and `docs/EMG-comprehensive-system-audit-20261209.zip`).
2. Confirm all four required GitHub Actions workflows pass green on candidate SHA `1a39319c0cfba7daea152411efa138e69e11dd8b`:
   - `EMG CI` (run `48208543101`)
   - `Reporting Acceptance` (run `48208543461`)
   - `Execution Monitoring Acceptance` (run `48208543180`)
   - `Unified Operation Entry PostgreSQL Acceptance` (run `48208543249`)
3. Dispatch `build-images.yml` with `source_ref=1a39319c0cfba7daea152411efa138e69e11dd8b` and verify immutable `linux/amd64` GHCR Backend & Frontend digests (`@sha256:...`), confirming:
   - `org.opencontainers.image.revision` matches `1a39319c0cfba7daea152411efa138e69e11dd8b`.
   - Backend image contains migration `20261209000550_AddAdvanceAllocationSourceLink`.

## 4. Authorized Production Rollout Sequence (`DEP-08.3` Migration Mode)

1. **Preflight (read-only):** Connect via verified SSH port `2222` (`%USERPROFILE%\.ssh\emg_hostinger`, strict host-key verification); verify hostname, running digests, Compose override `/opt/emg/deploy-state/emg-dep03b-images.override.yml`, 49 migrations in `"__EFMigrationsHistory"`, and business control counts.
2. **Pre-Deployment Encrypted Backup:** Execute the established encrypted backup procedure on `srv2193601`, verify `COMPLETE` and `SHA256SUMS`, copy to `E:\mohabx_116\EMG-backups\manual\<timestamp>\`, and verify all local SHA-256 checksums before any mutation.
3. **Isolated Additive Migration #50 Execution:** Apply `20261209000550_AddAdvanceAllocationSourceLink` once using an isolated one-shot migration invocation against the running PostgreSQL service (never recreating PostgreSQL or Caddy, and keeping `DATABASE_APPLY_MIGRATIONS=false` in `.env`). Verify `"__EFMigrationsHistory"` count = `50` and unchanged business control counts.
4. **Application-Only Image Replacement:** Update only Backend and Frontend immutable digests in `/opt/emg/deploy-state/emg-dep03b-images.override.yml` (retaining timestamped rollback copy of previous digests) and recreate ONLY `api` and `frontend` via Compose `--no-deps --no-build --pull never`.
5. **Post-Deployment Automated Checks:** Verify running digests/OCI revisions, `GET /api/health` (`200`), `GET /api/account/csrf` (`200`), anonymous `GET /api/account/me` (`401`), HTTPS/Caddy, `robots.txt`/`sitemap.xml`, 0 container restarts, 50 migrations, and preserved business control counts.
6. **Post-Deployment Encrypted Backup:** Create and off-host verify the post-deployment encrypted backup.
7. **Manual Owner Browser Acceptance (Required):** Mark authenticated acceptance `MANUAL OWNER ACCEPTANCE PENDING` until the owner verifies login, `/emg/advances`, operation entry/inline party creation, settlement/allocation, atomic cancellation, and Excel exports on `https://emg-juzor.online`.

## 5. Recovery & Rollback Policy

- **Application-only rollback:** Restore the timestamped previous `/opt/emg/deploy-state/emg-dep03b-images.override.yml` and recreate only `api` and `frontend` with `--no-deps --no-build --pull never`. While migration #50 adds only nullable columns and an index (technically backward-compatible with the 49-migration API image), any application rollback after new writes to `SourceEntityType`/`SourceEntityId` requires semantic review and explicit owner authorization.
- **No automatic database downgrade or restore:** Never run `dotnet ef database update <previous>` or restore a DB dump automatically. Any database restore requires separate explicit owner authorization and verified encrypted backup validation.
