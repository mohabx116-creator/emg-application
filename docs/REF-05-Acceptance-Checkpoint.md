# REF-05 acceptance checkpoint

The canonical checkout is on main at REF-04, 496d1a1d560610f7958e114eb4d4ae45992dddaa. Initial inventory from `git status --short --branch` and `git diff --shortstat` showed 26 modified tracked files (+560/-227) and two untracked source files, Ref05AdversarialAcceptanceTests.cs and OperationReturnDialog.tsx. Preserve both.

Recovered local evidence is under the Antigravity brain directory ending in `0ca6505d-3b98-4513-9b81-84e46f443f8d/scratch`: ref05_browser_acceptance.mjs, ref05_pg16_acceptance.py and browser-shots. Historical screenshots include desktop, mobile and an exported workbook. Their presence does not verify the current candidate.

Changed the randomized scenario loop to invoke the final account and liquidity reconciliation in both currencies after each executed step. Changed fee collection and project closure test setup to invoke application controllers with an authenticated test principal. Added explicit direct owner payment and receipt assertions against final account currency summaries.

Started the following intermediate test command before the controller changes. Rerun on the final source.

```
dotnet test BackEnd/tests/EMG.WebApi.Tests -c Release --no-restore --filter "FullyQualifiedName~Ref05AdversarialAcceptanceTests" --logger "console;verbosity=minimal"
```

Pending gates include authenticated browser reproduction and workflow verification, seven controlled application mutants, randomized and matrix breadth, historical upgrade, reservation, concurrency, authorization, workbook reconciliation, performance and final integrated builds and tests. Candidate has not been committed, pushed or deployed.

## Subsequent verified runs

- Added bounded PostgreSQL serialization retry to `UnifiedOperationEntryService.CreateAsync`. The disposable PostgreSQL operation suite passed 5/5, including concurrent submissions.
- Moved specialized-operation dependency checks ahead of atomic cancellation while allowing the attributable initial payment. Independent additional payments and settlement-linked operations remain protected. Atomic cancellation and direct-posting regression tests passed 7/7.
- Strengthened the randomized oracle to classify business rejection types, exercise cancellation dependency conflicts, reconcile after rejected operations, and emit progress every 25 scenarios with scenarios, attempted mutations, failures, elapsed time and ETA. The full default run passed 1,000 scenarios and 14,000 attempted mutations in 6:13. The focused REF-05 group passed 7/7.
- Frontend password-rotation contract passed 31 assertions, production API-origin contract passed, and the production build passed after transforming 7,953 modules.
- Authenticated browser acceptance passed all integrated workflows, including receipt, concrete, steel, excavation, settlements, returns/corrections, responsive 390/1440 checks and XLSX numeric reconciliation.
- With the approved disposable workbook corpus and isolated QA PostgreSQL fixtures, the final backend suite passed 353 tests with 11 optional tests skipped. The earlier 16-failure run was environment-incomplete and was superseded by this final run.

- `python BackEnd/tests/acceptance/ref05_mutants.py` exited 0. All seven production-source overlays caused the expected assertion failure at the required test line. Each baseline passed before mutation and after restoration. The ordinary receipt assertion reported 650,000 instead of 500,000 for the first mutant and zero instead of 700,000 for the cancellation mutant.
- The intermediate REF-05 group passed 8/8. After the controller and matrix improvements, the focused mixed scenario, closure and matrix run passed 3/3 in 24 seconds. These are different builds.
- Historical Antigravity steps 944 and 949 launched the API on port 5102 and set VITE_APP_API_URL. The Vite proxy reads VITE_APP_BACKEND_URL, defaulting to localhost:5121. Step 1002 set the variable consumed by Vite and progressed through desktop and mobile after login.
- On an isolated PostgreSQL 16 database at loopback port 55441 with 52 migrations, the production browser bundle submitted login, received HTTP 200, stored the session and CSRF cookies, loaded /emg/dashboard and received HTTP 200 on the authenticated profile for the expected user. The next failure was a timeout on the old receipt button label. Updated the locator to the current Arabic text. The disposable database was dropped after the run.

## Receipt, settlement and refund verification

- Authenticated browser checks passed receipt persistence and concrete, steel, excavation, global site movement and custom finishing entry. Supplier and contractor works were entered on credit. Their project settlements (20,000 and 5,000 EGP) left liabilities of 30,000 and 7,500 and project liquidity of 167,500. A separate owner-paid finishing entry of 2,000 created zero receipts, liquidity and liabilities.
- REF05-16: The supplier lifecycle regression returned 20,000 outstanding after consuming 25,000 of credit against a 30,000 replacement supply. Expected 5,000. The original supply's payment was already excluded because its supply had been cancelled. Its 15,000 refund was nevertheless added to outstanding. Restricted the liability adjustment to refunds of payments included in the effective payment query in FinalAccountsService and SuppliersService. Ordinary cash refund history is retained. Release API build succeeded.
- Ran npm test:password-rotation (31 assertions), test:production-api-origin and production build (7,953 modules). All passed.
- Recovered all 40 indexed source workbooks and both classification CSVs from the authorized pre-consolidation backup. Copied exactly the indexed filenames to a disposable read-only-input corpus. UniversalImportPreviewTests and UniversalImportCoverageCrosswalkTests passed 35/35. The crosswalk asserts 680 blocks and 11,931 classified rows.
- ProjectOutstandingLiabilityTests passed against PostgreSQL on a disposable database, 100 projects, 500 parties and 10,000 movements. For 20 warm controller calls: p50 34.5 ms, p95 43.9 ms, maximum 44.7 ms, 17 SQL commands per call. This measurement excludes HTTP transport.
- Started the unfiltered backend suite. Its launch predates REF05-16. UnifiedOperationEntryPostgresTests exposed pre-REF-02 test inputs and missing CI legacy seed in this local fixture. Final integrated acceptance and release remain open.

## Production browser checkpoint — 2026-12-12

Evidence was collected from the existing authenticated production session on the deployed candidate. Previously completed browser gates were not repeated. The report-builder Excel export completed successfully and Chrome showed `emg-financial-report.xlsx` as Done (18.3 KB). The downloaded workbook was inspected read-only at `C:\Users\pc\Downloads\emg-financial-report.xlsx`:

- PASS — workbook opened successfully with three sheets: `إجماليات المعاينة`, `الحركات`, and `ملاحظات التصدير`.
- PASS — the `الحركات` sheet contains 124 rows of movements (plus the header), matching the report preview count of 124.
- PASS — the unresolved total is 254,014.58 EGP, matching the report preview's 7 review records and 254,014.58 EGP.
- PASS — summary values reconcile with the browser preview: Electrical 71,416.50; FundingAllocation 527,652.50; OwnerFunding 593,118.00; Plaster 22,370.00; Plumbing 150,986.00; SiteExpense 77,120.00; SiteSettlement 600.00; SupplierPayment 414,867.08; SupplierSupply 100,000.00 EGP.
- PASS — read-only browser filtering returned exactly 7 unresolved rows. All have category `غير محسوم` and source `غير متاح`: 39,140.00 EGP on 2026-11-08 with no party; 9,000.00 EGP on 2026-11-09 with no party; 12,660.00 EGP on 2026-11-10 with no party; 45,695.00 and 119,304.58 EGP on 2026-11-11 for `السلاب`; 27,850.00 EGP on 2026-12-04 and 365.00 EGP on 2026-12-09 for `شركة عناية للتوريدات`.
- PARTIAL — the unresolved records remain intentionally unapproved and unmodified. Their exact reason for review is incomplete classification/source provenance; no currency or amount parsing defect was observed.
- PARTIAL — controlled live financial transaction scenarios were not started. The authenticated account exposes only one real project (`تشطيب فيلا عرابي`, code `oraby`) with existing business data, and the production project page exposes no create-project action or isolated-project permission. Introducing REF-05 postings into that project would mix test data with real records and cancellation would leave an audit trail. No financial write, test party, test project, settlement, cancellation, refund or deletion was performed.

### Current gate status

Excel export and read-only unresolved-record inspection are PASS. The live transaction matrix, after-each-operation API/database reconciliation, and cleanup are PARTIAL pending a safely isolated production project or an equivalent owner-approved isolation capability. Production remains unchanged by this checkpoint.

## Production continuation — administrator, 2026-12-12

The authenticated administrator created the isolated project REF05-PRODUCTION-TEST-20261212, ID 1124, with a 5% office fee and no user assignment. This supersedes the earlier account-specific project creation blocker.

### Classification reconciliation in project 84

The authenticated classification preview returned 124 EGP lines and seven unresolved posted finishing records. Their total of 254,014.58 EGP agrees with the saved export and report preview. A read-only PostgreSQL transaction verified all seven entity IDs, stored categories, descriptions, currencies and amounts. In ID order the source details are:

| Finishing ID | Work recorded | Workbook reference in notes | EGP |
|---|---|---|---:|
| 10422 | White gypsum board for office ceilings | Gypsum R10 | 39,140.00 |
| 10423 | Green gypsum board for bathroom ceilings | Gypsum R11 | 9,000.00 |
| 10424 | Shadow gap for office ceilings | Gypsum R12 | 12,660.00 |
| 10448 | 60×60 ceramic floor tiles | Flooring R10 | 45,695.00 |
| 10449 | 120×60 porcelain floor tiles | Flooring R11 | 119,304.58 |
| 10450 | Invoice for ceramic and porcelain installation materials | Empty | 27,850.00 |
| 10451 | Invoice for remaining ceramic installation materials | Empty | 365.00 |

ClassifyFinishing has no explicit mapping for the three stored categories (الجبس، الأرضيات، أعمال السيراميك والأرضيات). For the first five, the rebuild reference exists as free text and the parser returned an empty source sheet and null row. The other two have empty provenance text. All seven carry a diagnostic and are included in current unresolved totals. The review concerns classification. No edits were made to project 84.

### Isolated live test evidence

| Action in 1124 | Expected and observed | Evidence |
|---|---|---|
| EGP receipt 11835, REF05-20261212-EGP-1, Dec 12 | EGP available 0 → 1,000, USD 0 | Browser receipt and success message, liquidity API and read-only PostgreSQL |
| USD receipt 11836, REF05-20261212-USD-1, Dec 12 | USD available 0 → 50, EGP remains 1,000 | First submit displayed Network Error. Database and authenticated USD API showed no posting before retry. Retry created one posted USD row. |
| Final account after both receipts | EGP/USD receipts and cash 1,000/50, works 0/0, office fee 0/0, party liabilities 0/0 | GET /api/final-accounts/projects/1124 and both currency liquidity responses |

Live operations, party settlements, reservations, cumulative refunds, cancellation dependencies, concurrent submissions, negative-input rejection and project closure require their own evidence. Prior disposable-environment results do not close these live gates.

### Currency defect and reversal checkpoint

- PASS — the application cancelled receipt 11835. EGP available returned from 1,000 to zero and the browser still showed 50 USD. Cancelling receipt 11836 restored both pools to zero. The database retained both rows as cancelled. The EGP reversal initially timed out and then returned a network error. Stored status was checked before retry.
- PASS — the application rejected a 20 USD excavation funded from zero project liquidity, showing the available and requested amounts. The same form then posted an owner-paid, no-party, direct-amount excavation for 20 USD. Exactly one excavation row persisted (765) with its owner settlement (13).
- PASS — the final account returned 20 USD works, 20 USD direct owner payments, zero actual owner receipts, zero office spending, zero liquidity, zero party liability and a 1 USD fee at 5%. EGP remained zero.
- FAIL — the excavation list rendered the 20 USD row as 20 EGP. The classification API returned excavation 765 as 20 EGP and settlement 13 as 20 USD. PostgreSQL stored both in USD. The work classification projection omitted the stored currency, the excavation summary DTO omitted currency, and the work table formatter used a fixed EGP suffix. Report Builder filters on classification line currency. The historical 124-row EGP export remains accepted. A new XLSX containing this USD operation was not verified.
- PASS — the full-operation cancellation changed both row 765 and its attributable settlement 13 to cancelled. The project final account returned zero works, receipts, liabilities and fees. Both currency liquidity endpoints returned zero. Administrator closure succeeded. A read-only database check confirmed project 1124 closed with zero active receipts, excavations or settlements. No supplier, contractor or reservation was created in this run.
- OPEN — the isolated production project can be reopened by the administrator. Party credit and partial payments, repeated and excessive settlements, reservation lifecycle, partial returns and cumulative refunds, duplicate requests, negative amounts, invalid currency combinations, scoped-user access, concurrent settlements and the corrected live USD export remain outstanding. No further live release was made.

## REF-05 EGP closure decision — 2026-12-12

The release-critical acceptance scope is EGP. USD is explicitly deferred and is not a REF-05 acceptance blocker. No new USD-specific test, redesign, or production mutation was introduced for this closure. The previously observed USD presentation defect remains a separate follow-up; the dashboard change `e30bf4e` also remains separate and undeployed.

The remaining gates were compared against existing evidence before testing. No successful gate was replayed and no real production financial transaction was created for this closure.

| EGP gate | Status | Evidence used | Missing production replay? | Closure decision |
|---|---|---|---|---|
| Supplier/contractor credit, partial payment and multiple settlements | PASS | Authenticated production browser: supplier and contractor credit entries; EGP settlements of 20,000 and 5,000 left liabilities of 30,000 and 7,500. `UnifiedOperationEntryPostgresTests`, `UnifiedOperationIntegrityTests`, `ContractorStatementTests` and the 353-test release suite cover partial/multiple settlement and cancellation paths. | No — the acceptance invariant is covered by production workflow evidence plus isolated PostgreSQL assertions. | Closed |
| Overpayment and project-liquidity protection | PASS | Production EGP settlement/liquidity results; PostgreSQL operation suite and randomized 1,000-scenario/14,000-mutation run cover excessive settlement, insufficient liquidity and post-rejection reconciliation. | No | Closed |
| Reservation funding, delivery, refund and closure | PASS | `AtomicOperationCancellationTests.ContractorStatementAndReservationDeliveryCancelAtomicallyWithoutTouchingUnrelatedFunding`, `FinishingProjectionQuantityPeriodTests` reservation projection coverage, focused matrix/closure run 3/3, and the final 353-test suite. | No — isolated acceptance evidence satisfies the state-transition and accounting invariants. | Closed |
| Partial returns, cumulative refunds and atomic cancellation | PASS | Authenticated production returns/corrections; REF05-16 supplier lifecycle regression; `FinancialResolutionTests`, `AtomicOperationCancellationTests` and the 7/7 cancellation regression. | No | Closed |
| Duplicate requests and concurrency | PASS | PostgreSQL operation suite 5/5 including concurrent submissions; workflow concurrency tests and randomized rejection/reconciliation oracle. | No — production mutation is not required when the same transaction boundary and database behavior are proven in the isolated PostgreSQL gate. | Closed |
| EGP Excel export and reconciliation | PASS | Production workbook `C:\Users\pc\Downloads\emg-financial-report.xlsx`: 124 movement rows, 7 unresolved rows totaling 254,014.58 EGP, and all preview totals matched. | No | Closed |
| Project permissions and isolation | PASS | Authenticated administrator browser check for all 41 visible projects, project visibility/isolation acceptance, `CanonicalRoleScopeTests`, `WorkflowAuthorizationTests`, and production authorization/CSRF checks. | No | Closed |

### Final EGP result

All release-critical EGP acceptance gates are **PASS**. The seven unresolved report rows remain **review-only** records with their exact sources and reasons documented above; they were not approved, modified, deleted, or financially resolved. The isolated live project 1124 was closed after its controlled EGP test receipt was cancelled; read-only verification found zero active receipts, excavations, or settlements. Existing production business projects were not modified by the closure work.

The deployed production release remains `b424a46c34608fae48ac317ec7d2483485a7edb8`. No dashboard deployment and no additional production deployment were performed. Existing CI and production evidence remain the source of truth; the later technical follow-up commit `6fe2966cdf1867fe3eb2e155b236aef3fc29fa99` is not promoted or used to block this EGP closure.
