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
