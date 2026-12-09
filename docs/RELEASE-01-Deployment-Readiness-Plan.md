# RELEASE-01 — Production Deployment Readiness & Rollout Record (REV-01..REV-05 + PRO-08)

> **Status:** **DEPLOYED TO PRODUCTION (`srv2193601` / `https://emg-juzor.online`) — MANUAL OWNER BROWSER ACCEPTANCE PENDING (`DEP-08.3` Routine Mode).**
> - **Deployed Application SHA:** `f61c792e7bef8a59ff0a484cedd3aa5c4a455d99` (`main`)
> - **CI Workflows (all 4 SUCCESS on `f61c792`):** `EMG CI` (`48210093785`), `EMG Reporting Acceptance` (`48210093719`), `Project Execution Monitoring Acceptance` (`48210093985`), `Unified Operation Entry PostgreSQL Acceptance` (`48210094925`).
> - **`build-images.yml` Run:** `48216087032` (`SUCCESS`)
>   - **Backend (`linux/amd64`, OCI rev `f61c792`):** `ghcr.io/mohabx116-creator/emg-application/backend@sha256:79d273085edea3ee71ff92fc46517ff6d27eabb07d0519f1577929dc6d69af0b`
>   - **Frontend (`linux/amd64`, OCI rev `f61c792`):** `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:365186010cb31575325b7f0cfd68401fc658b3d639e09c3977c8ee3be9788bce`
> - **Pre-Deployment Encrypted Backup (VPS + Off-host SHA-256 verified):** `emg-20261209T045206+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T045206+0200`)
> - **Migration #50:** `20261209000550_AddAdvanceAllocationSourceLink` applied atomically without recreating PostgreSQL (`50` migrations verified, `DATABASE_APPLY_MIGRATIONS=false`, `SECURITY_BOOTSTRAP_ADMIN_ENABLED=false`).
> - **Post-Deployment Automated Checks:** `HTTPS /` `200`, `/api/health` `200` (`{"status":"ok","service":"EMG.Api"}`), `/api/account/csrf` `200`, anonymous `/api/account/me` `401`, `robots.txt` `200`, `sitemap.xml` `200`, `0` restarts, PostgreSQL container unchanged, control counts preserved (`41` projects, `16` users, `6` supplier payments, `1` contractor payment, `34` advance allocations).
> - **Rollback Override Preserved:** `/opt/emg/deploy-state/emg-dep03b-images.override.yml.rollback-20261209T025653+0000`
> - **Post-Deployment Encrypted Backup:** `emg-20261209T045740+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T045740+0200`)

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

---

## HOTFIX-01 Production Deployment Record (`2026-12-09`)

- **Deployed Application SHA:** `830c80a76ca6c100960000fc74699a06d6610947` (`main`, zero schema/migration changes — remains on 50-migration baseline).
- **Verified CI Runs (4/4 SUCCESS):**
  - `EMG CI`: `48253649952`
  - `EMG Reporting Acceptance`: `48253649810`
  - `Project Execution Monitoring Acceptance`: `48253649944`
  - `Unified Operation Entry PostgreSQL Acceptance`: `48253649999`
- **Immutable GHCR Images (`build-images.yml` Run `48260777962`, `linux/amd64`, OCI revision `830c80a76ca6c100960000fc74699a06d6610947`):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:af77b4bb537c5ab44924f3f973e899a8dcfeddca8fff2b13e05b35977c2ed345`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:5bf2682c70e68003403d652f478f78e1cbcad7cfd71c6cc982d360d580c57e0b`
- **Verified Encrypted Backups (VPS + off-host SHA-256 verified):**
  - Pre-deployment: `emg-20261209T102647+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T102647+0200`)
  - Post-deployment: `emg-20261209T104155+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T104155+0200`)
- **Application-Only Rollout (`DEP-08.3`):** Replaced `api` and `frontend` only (`--no-deps --no-build --pull never`); PostgreSQL untouched (`50` migrations, `41` projects, `16` users, `6` roles, `40` historical batches, `139` suppliers, `20` contractors); `Database__ApplyMigrations=false`, `Security__BootstrapAdmin__Enabled=false`; rollback override preserved at `/opt/emg/deploy-state/emg-dep03b-images.override.yml.bak-f61c792-20261209T083927`.
- **Read-Only Oraby Reconciliation:** Documented in `docs/HOTFIX-01-Oraby-Excel-Reconciliation.md` (**no LIVE business data modified**; awaits separate owner approval).

---

## HOTFIX-02 Production Deployment Record (`2026-12-09`)

- **Deployed Application SHA:** `2852c88241cace6f3ff06e0663384a56308c15e3` (`main`, zero schema/migration changes — remains on 50-migration baseline).
- **Verified CI Runs (4/4 SUCCESS):**
  - `EMG CI`: `48271821615`
  - `EMG Reporting Acceptance`: `48271821619`
  - `Project Execution Monitoring Acceptance`: `48271821764`
  - `Unified Operation Entry PostgreSQL Acceptance`: `48271821574`
- **Immutable GHCR Images (`build-images.yml` Run `48274159915`, `linux/amd64`, OCI revision `2852c88241cace6f3ff06e0663384a56308c15e3`):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:7258eb7ba70add136837a011cf4f6224ef1ad880679bc2627ec26db91e28cc59`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:437d1650684b340eae3abb5d05496b442fdebc17f352787fe3065b60d993f84e`
- **Verified Encrypted Backups (VPS + off-host SHA-256 verified):**
  - Pre-deployment: `emg-20261209T114709+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T114709+0200`)
  - Post-deployment: `emg-20261209T115340+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T115340+0200`)
- **Application-Only Rollout (`DEP-08.3`):** Replaced `api` and `frontend` only (`--no-deps --no-build --pull never`); PostgreSQL untouched (`50` migrations, `41` projects, `16` users, `6` roles, `40` historical batches, `139` suppliers, `20` contractors); `Database__ApplyMigrations=false`, `Security__BootstrapAdmin__Enabled=false`; rollback override preserved at `/opt/emg/deploy-state/emg-dep03b-images.override.yml.bak-830c80a-*`.
- **Comprehensive Read-Only Oraby Reconciliation:** Documented in `docs/HOTFIX-02-Oraby-Excel-Reconciliation.md` (**no LIVE business data modified**; awaits separate owner approval).
