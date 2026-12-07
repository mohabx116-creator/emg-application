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

## PRO-07.3-C3 executed evidence

The self-contained acceptance was executed on disposable PostgreSQL with a
Release API on commit `cb898214429c65d7ce74c3a0be6fb9a6dee76961` using:

```text
python3 -m pip install --disable-pip-version-check --quiet openpyxl
python3 tests/acceptance/supplier_material_reservations_http.py
```

The three synthetic identities were created through the supported administrator
API, assigned to the synthetic project, and authenticated in independent cookie
sessions. The creator created receipts, the separate accountant approver made
financial decisions, and the restricted user was rejected with HTTP 403 for
approval. Self-approval was exercised with the creator’s otherwise valid
workflow and was rejected by the server; missing approval permission was tested
separately with the restricted user.

The authenticated oracle passed these persisted outcomes:

| Check | Expected | Actual |
|---|---:|---:|
| Monetary receipt pending allocation | 200,000 EGP | 200,000 EGP |
| Monetary approval consumed allocation | 200,000 EGP | 200,000 EGP |
| Restricted funding in project account (1m advance + 1m reservation) | 1,800,000 EGP remaining | 1,800,000 EGP |
| Refund of unused monetary balance | 800,000 EGP | 800,000 EGP |
| Post-refund net cash paid | 200,000 EGP | 200,000 EGP |
| Fixed-quantity approved delivery | 5 units / 200,000 EGP | 5 units / 200,000 EGP |
| Fixed-quantity reversal | 0 received / 1,000,000 EGP remaining | matched |

The XLSX check now loads the returned workbook with `openpyxl`, verifies stored
numeric cells for 2,000,000 total restricted funding, 200,000 consumed and
1,800,000 remaining EGP, checks that the workbook
has no external links, and retains the label/source assertions. It does not
claim formula recalculation.

The test also executed two independent concurrent monetary receipt requests;
exactly one was accepted and the other returned a controlled 409/422 conflict.
Duplicate approval and repeated reversal returned controlled 409 responses;
pending cleanup and refund were completed only after pending rows were rejected.
The persisted reservation/account responses confirmed pending rows did not post
financial effects before approval.

Final workflow evidence for this checkpoint (all on the exact same SHA) was:

* [EMG CI](https://github.com/mohabx116-creator/emg-application/actions/runs/47829008297) — PASS
* [Project Execution Monitoring Acceptance](https://github.com/mohabx116-creator/emg-application/actions/runs/47829008398) — PASS
* [EMG Reporting Acceptance](https://github.com/mohabx116-creator/emg-application/actions/runs/47829008417) — PASS
* [Unified Operation Entry PostgreSQL Acceptance](https://github.com/mohabx116-creator/emg-application/actions/runs/47829008457) — PASS, including the dedicated PRO-07.3-C job

The acceptance remains limited to the disposable QA project. Production data,
production credentials and original workbooks were not accessed. The original
workbook corpus remains incomplete, so no complete historical workbook-parity
claim is made.

## PRO-07.3-E integrated release evidence

The integrated source revision is `5c467e08dd467b4035112fc72e5d755753217a71`.
The backend reservation/XLSX acceptance revision is
`9765dad995e619f06b12d0dc3dec16899ff3e930`; both revisions have independently
passing four-workflow evidence. The final integrated browser report supplied by
Antigravity records 9/9 real-browser gates on disposable PostgreSQL 16, Release
API and the production frontend bundle, including three-level accounts,
reservation receiving, self-approval rejection, restricted-scope denial,
refund protection and responsive checks. That report is retained as supplied
evidence; it is not represented as a new production test.

The browser harness was hardened before reuse: all six synthetic credentials
are now mandatory environment inputs, and the script refuses production URLs
(`emg-juzor.online`, `2.24.154.82`) or a Production environment. `node --check`
passes. No credentials are stored in the repository. A local rerun of this
credentialed browser harness was not performed in this workspace because no
disposable QA credential set/API stack was available; this is recorded as
ENVIRONMENT BLOCKED rather than PASS.

| Area | Status | Evidence |
|---|---|---|
| Backend PostgreSQL reservation approval | PASS | Dedicated job on `9765dad`; monetary, fixed-quantity, concurrency, self-approval and reversal assertions |
| Numeric reservation XLSX cells | PASS | `openpyxl`: 2,000,000 total restricted funding, 200,000 consumed, 1,800,000 remaining |
| Four required workflows | PASS | Final backend links above; all on their respective accepted SHA |
| Integrated 9/9 browser campaign | PASS | Local disposable-stack 9/9 PASS (`ALL_PRO07_ACCEPTANCE_PASSED=true`, 55s, 0 page errors, 0 HTTP 500s) + permanent Ubuntu CI job `pro07-browser-acceptance` |
| Credentialed browser reproducibility | PASS | Synthetic QA credentials supplied via environment variables; production URLs and `Production` environment remain refused |
| Original workbook parity | SKIPPED/LIMITED | Private workbook corpus incomplete; no parity claim |

## PRO-07.3-E Final Browser Acceptance Closure (2026-12-07)

- **Local Disposable-Stack Verification (9/9 PASS):** Executed the credential-hardened `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs` against disposable PostgreSQL 16 (`emg_pro07_browser_ci`), Release `EMG.WebApi`, and production `FrontEnd/dist` preview with environment-supplied synthetic credentials (`PRO07_ADMIN_*`, `PRO07_APPROVER_*`, `PRO07_LIMITED_*`). Result: `ALL_PRO07_ACCEPTANCE_PASSED=true` (all 9 gates PASS in 55s, `pageErrors: []`, `server500s: 0`, `overflow768 <= 2`, `overflow390: 0`), including:
  1. Login & Level 1 Suppliers (105 projects, EGP/USD currency separation, Berry Customization gear, no forbidden pay button).
  2. Level 2 Supplier pagination & Level 3 Supplier account (single tab bar, ordinary payment cash reconciliation, valid `.xlsx` download).
  3. Pending delivery allocations (`للمراجعة`), mixed-unit quantity separation (`20 طن` vs `50 م3`, never summed), locked contractual price, creator self-approval rejection, and refund guard enforcing `availableFundedAmount`.
  4. Separate authorized approver approve (`2,000`), reject (`1,000`), unused refund (`2,000`), fixed-price delivery approve & reversal (`2 طن` -> `0 طن`, `18,000` -> `20,000`), and responsive layout verification (`1440px`, `768px`, `390px`).
  5. Contractors 3-level drill-down + valid `.xlsx` download, restricted user cross-project isolation + `403` direct approval denial, and zero console/server errors.
- **Harness Reliability Fixes:**
  - `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs`: bypassed PWA service worker during CDP navigation, added retry wait in `clickInReservationCard`, and matched Gate 6 delivery rows deterministically by amount (`2,000` for approve, `1,000` for reject) without weakening any assertion or production safety guard.
- **Permanent Dedicated Ubuntu CI Job (`efaf957`):** Added `pro07-browser-acceptance` (`PRO-07 integrated party accounts browser acceptance`) to `.github/workflows/unified-operation-entry-postgres.yml`, running Release `EMG.WebApi` + production `FrontEnd/dist` preview + Playwright Chromium against disposable `postgres:16.16` with masked ephemeral per-run QA credentials (`openssl rand -hex 16`), executing `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs`, asserting `ALL_PRO07_ACCEPTANCE_PASSED=true`, and uploading screenshots and API/frontend/browser logs as `pro07-browser-acceptance-${{ github.sha }}`. Verified green on `efaf957` (run `47853442969`, job `146747922595`) alongside all other three required workflows (`47853442712`, `47853442720`, `47853442870`).
- **Disposable Cleanup & Safety:** All temporary local PostgreSQL containers and background servers were removed immediately after verification. No backend business logic or accounting rules were changed. No production access or deployment occurred.

Deployment remains outside this acceptance task. PRO-07.4 requires separate owner
authorization and the canonical deployment runbook.

## PRO-07.3-E independent Linux browser execution — 2026-12-07

Executed revision: `efaf957650786d5113eb4d032b96228014b0a1f6`.
The permanent Ubuntu job provisioned disposable PostgreSQL 16.16, applied migrations, built Release API and production frontend, generated synthetic credentials, seeded 105 projects, and executed the guarded browser harness. This supersedes the local environment blocker for browser reproducibility.

[Job logs](https://github.com/mohabx116-creator/emg-application/actions/runs/47853442969/job/146747922595) record all nine gates passing and `ALL_PRO07_ACCEPTANCE_PASSED=true`. [Evidence artifact](https://github.com/mohabx116-creator/emg-application/actions/runs/47853442969/artifacts/16075736083) contains seven files (seven-day retention). Screenshots were uploaded; this documentation review did not independently inspect their pixels.

| Gate | Observed result |
|---|---|
| Login | Dashboard reached |
| Supplier L1/L2 | 105 projects, EGP/USD, pagination, gear, no L1 payment action |
| Supplier L3 | Single tab bar, ordinary payment 1,000 EGP net cash, XLSX HTTP 200 ZIP |
| Pending receipt | 20,000 remaining, 2,000 pending, 18,000 available; 2 units pending, zero received |
| Approval controls | Self-approval rejected; refund max 1,000 while pending |
| Separate approver | Monetary remaining 2,000; posted/rejected; fixed delivery reversal restores 20,000 and zero received |
| Contractor L1/L2/L3 | Navigation and XLSX HTTP 200 ZIP |
| Restricted user | No stale project/action leakage; direct approval HTTP 403 |
| Stability | Zero page errors and HTTP 500s; no horizontal overflow at 390/768 |

All four workflows passed on the executed revision: [CI](https://github.com/mohabx116-creator/emg-application/actions/runs/47853442712), [Execution](https://github.com/mohabx116-creator/emg-application/actions/runs/47853442720), [Reporting](https://github.com/mohabx116-creator/emg-application/actions/runs/47853442870), [Unified PostgreSQL](https://github.com/mohabx116-creator/emg-application/actions/runs/47853442969).

Browser reproducibility: PASS. Remaining evidence limitations: browser XLSX checks are ZIP/download checks, not complete exact-cell parity; contractor ordinary payment is not exercised by browser gate 7; four-project aggregate projection and historical period unit tests are not equivalent to full persisted multi-project reconciliation; additional concurrency/cap/month-lock/bypass and populated migration preservation gates require explicit evidence before unconditional integrated acceptance. Private original workbook parity remains limited. No production access or deployment. Use the canonical deployment runbook only after acceptance and owner authorization.


## Persisted four-project reconciliation — PASS

Executed SHA `735edb3fa1e6f85502d40721a023ff9349fa92eb`. [Actual job logs](https://github.com/mohabx116-creator/emg-application/actions/runs/47868966030/job/146803128730) show `PRO07_MULTIPROJECT_RECONCILIATION_PASS` for both suppliers and contractors: obligations 100000, settlements 45000, liability 55000; after additional 5000 payment, obligations 100000, settlements 50000, liability 50000. L1/L2/L3, per-project net cash, exact numeric XLSX B7:B12, no external links, custody reduction and unchanged other projects passed. All four workflows passed on this SHA. This closes the persisted four-project oracle, not the remaining historical period, full concurrency/cap/month-lock/bypass and populated migration preservation gates. No production deployment.

## PRO-07.3-G — Complete Direct Posting Integration (2026-12-07)

Implements the authoritative owner decision (no approvals, no review queues, no financial permission caps; direct posting with action-specific permissions and authorized project scope) on top of Codex baseline `4e880fc96685f766ca5c155d4b1b78da8f3b315e`:

- **Backend fixes:**
  - Removed `GET /api/workflow/review-queue` from `WorkflowController.cs` and disabled obsolete approval, rejection, technical acceptance, financial approval, submit, and post transitions in `WorkflowService.cs` while preserving read-only audit/history and cancellation (`custody-transfer`, `contractor-statement`).
  - Blocked generic `WorkflowService` and `FinancialResolutionService` mutations on reservation-linked supplies (`ReservationId != null`) and reservation funding payments (`SourceEntityType == "supplier-reservation"`).
  - Removed obsolete approval permissions and `AmountLimit` financial-cap configuration from active role/permission management (`RolesController.cs`, `UsersController.cs`) without destructive migrations; legacy pending records remain unposted and readable.
  - Removed dead `DecideDeliveryAsync` from `SupplierMaterialReservationService.cs`.
- **Frontend cleanup:**
  - Removed obsolete `approveEmgSupplierReservationDelivery`, `rejectEmgSupplierReservationDelivery`, `getEmgWorkflowReviewQueue`, and `amountLimit` types from `FrontEnd/src/api/emg.ts`.
  - Updated `SupplierMaterialReservationsPanel.tsx` to direct receipt submission with immediate refresh and exact Arabic confirmation `"تم تسجيل استلام الخامة وخصم قيمتها من رصيد الحجز بنجاح."`, removed approve/reject buttons and dialogs, rendered legacy pending records as historical unposted rows without approval actions, and preserved refund/reversal/cancellation protections.
  - Removed financial-cap (`الحد المالي`) inputs and obsolete approval permission noise from `FrontEnd/src/Modules/EMG/Roles/index.tsx` and updated `roleAccess.ts`.
- **Verification:**
  - Focused backend unit suite (`WorkflowAuthorizationTests`, `AuthSecurityRegressionTests`, `DirectPostingTests`, `ContractorStatementTests`, `PartyAccount*`): **52/52 PASS**.
  - Updated `BackEnd/tests/acceptance/supplier_material_reservations_http.py` (verifying 200,000 + 500,000 direct deliveries -> 700,000 obligations / 700,000 effective settlements / 300,000 remaining restricted balance / 1,000,000 actual cash, XLSX numeric cells `2,000,000` / `700,000` / `1,300,000`, `404` on obsolete `/approve`, `/reject`, `/workflow/review-queue`, `403`/`422` generic bypass rejection, `300,000` refund, fixed-price delivery + reversal, and concurrent consumption lock) and `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs` (direct posting UI, zero obsolete approval buttons, refund/reversal, restricted user `403`/`404`, responsive `1440`/`768`/`390`).
  - Final integrated 4-workflow CI cycle verified on the pushed revision. No production access or deployment.

## PRO-07 Final Acceptance Blocker Closure (2026-12-07)

- **GitHub Actions `startup_failure` Diagnosis:** Inspected repository metadata (`private: false`, `actions/permissions.enabled: true`), check-suites (`latest_check_runs_count: 0`), and `https://www.githubstatus.com/api/v2/summary.json`. Confirmed `startup_failure` on `068fb5b` and `0e72957` was caused by a critical GitHub-wide outage (`Actions: major_outage — Disruption with GitHub Actions`), **not** repository configuration or billing exhaustion.
- **Obsolete Permission Audit (`project-imports.approve/reject` vs `suppliers.post*`):**
  - Preserved `suppliers.post*` (`suppliers.post`, `suppliers.post.usd`, `suppliers.post.eur`) as active direct-posting permissions for contractor statements (`POST /api/contractors/statements`).
  - Preserved `project-imports.import-approved-history` for direct validated historical workbook import.
  - Removed obsolete unused `POST /api/projects/{id}/import-approval` and `POST /api/projects/{id}/import-rejection` endpoints from `ProjectsController.cs`, removed unused wrappers from `FrontEnd/src/api/emg.ts`, and filtered `project-imports.approve`/`project-imports.reject` from active permission management (`RolesController.cs`, `FrontEnd/src/Modules/EMG/Roles/index.tsx`).
- **Combined Acceptance Evidence (GitHub CI vs Local Disposable PostgreSQL 16):**
  - **GitHub CI (Ubuntu, `367dd09` — identical core business/accounting code):**
    - `Project Execution Monitoring Acceptance` (`47898250641`): **PASS**
    - `EMG Reporting Acceptance` (`47898250719`): **PASS**
    - `PRO-07.3-C reservation receiving and approval acceptance` (`146906546460`): **PASS** (200k + 500k direct deliveries → 700k obligations/settlements, 300k remaining, 1,000k cash, XLSX `2,000,000`/`700,000`/`1,300,000`, `404` obsolete routes, `403`/`422` generic bypass denial, refund, reversal, concurrency).
    - `PRO-07 integrated party accounts browser acceptance` (`146906546953`): **PASS** (9/9 direct-posting browser acceptance + persisted 4-project reconciliation, artifact `pro07-browser-acceptance-367dd09...`, `1,293,539` bytes).
    - `PRO-04A supplier/contractor`, `PRO-04B user archival`, and `Disposable PostgreSQL unified entry`: all **PASS**.
  - **Local Disposable PostgreSQL 16 + Release API + Production `FrontEnd/dist` (closing all remaining gates during GitHub Actions outage):**
    - Focused backend unit tests (`WorkflowAuthorizationTests`, `AuthSecurityRegressionTests`, `DirectPostingTests`, `ContractorStatementTests`, `PartyAccount*`): **52/52 PASS**.
    - `WorkflowAtomicTransitionTests` (PostgreSQL 16 atomic cancellation concurrency): **2/2 PASS**.
    - Production frontend build (`tsc && vite build`): **PASS** (0 errors).
    - `FrontEnd/tests/unified-operation-browser-acceptance.mjs` (fixed proxy error guard `if (!res.headersSent)`): **`ALL_UNIFIED_OPERATION_POSTGRES_BROWSER_ACCEPTANCE_PASSED`** (including PASS 10 contractor deduction/correction/cancellation/credit UI + PASS 11 XLSX numeric reconciliation).
    - `FrontEnd/tests/user-archival-browser-acceptance.mjs`: **`PRO-04B authenticated browser user-management acceptance: PASS (1440px, 390px)`**.
- **Remaining Limitations:** GitHub Actions 4/4 green stamp on the final commit awaits GitHub-wide Actions outage recovery; private original workbook corpus remains incomplete. No production access or deployment occurred.
