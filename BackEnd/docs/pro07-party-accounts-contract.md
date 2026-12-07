# PRO-07.1 — Account API contract and acceptance

## Slice C2 — Project account HTTP contract

Scope: Level 3 read APIs only; no new mutations, migrations, frontend or XLSX implementation. Reuses the C1 dated projection and the accepted Slice B current-position readers. C1 and C2 supersede the incomplete checkpoint notes below.

### Routes and filters

- GET `/api/suppliers/{supplierId}/projects/{projectId}/account`
- GET `/api/contractors/{contractorId}/projects/{projectId}/account`

Query: `from`, `to` (ISO dates, inclusive), `currency`, `category`, `page=1`, `pageSize=25` (1–100), `sort=date|id`, `direction=asc|desc`. Invalid ranges/pagination/sort return 400. Currency is trimmed and uppercased. Unknown category/currency yields no matching rows, not a fallback to all currencies. Sorting ties use canonical source type and source ID. Each category is independently pageable by requesting its `category`; counts are for that filtered category. Date/category/page filters do not change `current` or `cash`. Category/page filters do not change the dated financial summary.

Authentication and `suppliers.view` are required for both parties. Canonical effective project scope is checked before any party data is read; unauthorized project or nonexistent party/project relationship returns 404. Scoped counts, references and summaries never include another project. PostgreSQL uses one repeatable-read snapshot for the response. Existing list APIs and their array response shapes remain unchanged.

### Complete response DTOs

`ProjectPartyAccount`:

- `partyId`, `partyName`, `projectId`, `projectName`.
- `current: PartyCurrencySummary[]` (same fields/meaning as Slice B below).
- `cash: PartyCashPosition[]`: `currency`, `actualPaid`, `actualRefunded`, `netCashPaid`. All-time recorded genuine payments, refunds and their difference, independent of effective settlement; credit creation/application and same-project reallocation add no cash. Includes direct-owner payments; this is not solely office-custody spending. Historical settlement entries retain their canonical recorded payment interpretation; this does not certify undocumented historical physical receipt/custody evidence.
- `period: PartyPeriodBalance[]`: `currency`, nullable `openingBalance`, `periodObligations`, `periodSettlements`, `periodCash`, nullable `closingBalance`, `completeness`.
- `completeness`: `complete` or `incomplete_history`; `historyLimitations: string[]` identifies currency and reason.
- `items: PartyTransactionRow[]`, `page`, `pageSize`, `totalItems`.

`PartyTransactionRow`: `sourceType`, `sourceId`, `partyId`, `projectId`, `currency`, nullable `effectiveDate`, `status`, `category`, `amount`, `obligationEffect`, `settlementEffect`, `cashEffect`, nullable `relatedSourceType`, `relatedSourceId`, `reference`, `actions`.

`PartyActionContext`: `correctionGrant`, `cancellationGrant`, `previewUrl`, `requiresCurrentValidation=true`. These canonical scoped/amount-limited grants are hints, not permission to execute without validation. Missing action context denotes a display/history row or cancelled record. Existing preview and mutation endpoints must revalidate historical links, actual proposed amount, currency, scope, month locks, dependencies and custody. Account closing balances are never payment capacity. No alternate payment workflow is introduced.

Categories: `obligations`, `payments`, `invoices`, `invoice-components`, `contracts`, `contract-items`, `statements`, `statement-lines`, `deductions`, `historical`, `refund`, `credit`, `credit-consumption`, `reversal`, `reallocation`, `corrections`, `cancellations`. Source IDs retain original identities; invoice/statement line references identify their actual component/work. Financial resolution references identify their validated target or original payment. Historical source references are sheet/cell references. Audit rows expose audit identity and canonical source, not arbitrary raw audit payloads.

Invoice headers/components and contract/statement display rows are informational: their `amount` must not be summed into obligations. Use the explicit effect columns or server summaries. Contractor source effects come from `ContractorStatementService.AccountSources`; statement deductions remain separate negative obligation effects and do not reduce recognized work. Supplier specialized obligations use `SuppliersService.GetObligationsAsync`. Current credit and settlement use the same FinancialResolution integration as Levels 1/2. Same-project reallocation does not alter total party settlement/cash.

### Date and completeness semantics

Stored business-date fields retain their calendar date. Audit UTC instants are converted to `Africa/Cairo`. Opening is effective obligation minus settlement before `from`; period is inclusive; closing = opening + period obligations − period settlements. Missing `from` starts at the beginning of available history. `current` remains today's authoritative payable position regardless of date filters.

Untouched, dated sources whose effects reconcile with canonical current totals can provide complete balances. Later independent dated transactions do not change an earlier period. Corrections/cancellations/reversals may lack original dates/full before-values in existing audit records. Such currency histories return null opening/closing and `original_values_or_dates_not_fully_archived`; current dated row effects are partial observations, **not certified historical period totals**. Missing legacy dates return `missing_business_date`; source/current mismatches return `dated_sources_do_not_reconcile`. This conservative fallback avoids inventing history or substituting zero. Completeness is evaluated per currency. No historical posting/backfill is performed.

### Executed C2 acceptance

Disposable PostgreSQL 16.16 on 55479, synthetic database `emg_pro071b_qa`, Release API 5149, real cookie authentication/password rotation/CSRF. Extended existing suites rather than replacing accepted assertions:

| Fixture, independently supplier and contractor | Expected and actual |
|---|---|
| Four-project Levels 1/2/3 | 100000 obligations / 45000 settlement / 55000 liability |
| Additional A payment | A 15000 settled / 15000 liability; total 50000 settled / 50000 liability; other projects unchanged; selected office custody −5000 |
| Date interval | opening 20000 + obligations 30000 − settlements 15000 = closing 35000; inclusive boundary dates; later work does not alter earlier interval |
| Retained credit before application | liability 30000 AND credit 25000 |
| Credit applied | settlement 25000 / liability 5000 / credit 0; actual paid 40000 and refunded 15000 unchanged by consumption |
| Contractor deductions | source works 100000; deduction 20000; obligations 80000; settled 40000; liability 40000; cash unchanged |
| Invoice 400 + 600 components | 1000 recognized once; header and component references exposed |
| Undated historical EGP | 1000 / 300 / 700; explicit incomplete date history |
| Undated historical USD | 200 / 50 / 150; currency-separated, preserved sheet/cell references |
| Security and compatibility | assigned engineer allowed only A; direct hidden project IDs 404; legacy lists remain arrays |

`party_project_accounts.py` extends the accepted Slice B fixture (including 100-project pagination, scoped metadata and currencies), then executes new Level 3 and dated-payment scenarios. Run with `EMG_PARTY_API_URL` and `EMG_PARTY_QA_PASSWORD`. Each run rotates the synthetic bootstrap password with `R1!`; use its updated value for subsequent scripts. `supplier_lifecycle.py` and `contractor_lifecycle.py` enable the new assertions using both `EMG_PARTY_ACCOUNT_ACCEPTANCE=true` and `EMG_PARTY_PROJECT_ACCEPTANCE=true`. Historical acceptance uses the existing guarded disposable DSN plus `EMG_PARTY_PROJECT_ACCEPTANCE=true`.

Release build: PASS (four pre-existing compiler warnings). Focused relevant backend regressions: 45 passed, 0 failed, 0 skipped. Supplier concurrency/cancellation/credit and contractor lifecycle assertions passed unchanged. Existing supplier export regression also passed; no new XLSX implementation or C2 XLSX acceptance is claimed. Full repository regression is not claimed by this focused C2 result.

### Final backend regression inventory

At C3/C4, the Release build passed. The full `EMG.WebApi.Tests` run reported 324 passed, 10 failed and 12 skipped. The 10 failures were environment-gated original-workbook/isolated-QA tests that fail closed when their required variables are absent: `EMG_UNIVERSAL_IMPORT_SOURCE_DIR`, `EMG_UNIVERSAL_IMPORT_AUDIT_DIR`, and `EMG_HISTORICAL_QA_CONNECTION`. They did not exercise the party-account implementation. The 12 skips are existing fixture-gated tests, including private original-template parity and optional import/approval scenarios; they are not counted as passes. Focused PRO-03/PRO-04 and party-account regressions remained 45 passed, 0 failed, 0 skipped. No production data or original workbooks were used or modified.

Sanitized real HTTP date-fixture financial payload (identity and transaction rows omitted):

```json
{"current":[{"currency":"EGP","obligations":50000,"effectivePaid":15000,"outstandingLiability":35000,"availableCredit":0,"owedToCompany":0,"owedByCompany":35000}],"period":[{"currency":"EGP","openingBalance":20000,"periodObligations":30000,"periodSettlements":15000,"periodCash":15000,"closingBalance":35000,"completeness":"complete"}],"cash":[{"currency":"EGP","actualPaid":15000,"actualRefunded":0,"netCashPaid":15000}],"completeness":"complete"}
```

### Frontend handoff and boundaries

Level 1 parties table → Level 2 consolidated account with paginated associated-project table → Level 3 selected project's transaction-category tabs and existing actions. Never use tabs/chips per project; no payments in Levels 1/2. Use existing Berry Arabic RTL presentation. Labels remain `إجمالي المستحق`, `إجمالي المدفوع`, `الرصيد المتبقي`, `علينا`, `لينا`, `الرصيد الدائن المتاح`; distinguish actual cash from settlement and incomplete history visibly.

No complete original workbook-corpus parity claim. Existing operational supplier currency conventions remain unchanged. Source materialization/per-party reader costs remain a known performance limitation; 100-project functional tests are not a production latency benchmark. Project XLSX remains outside C2.

## Slice C3/C4 — Project account XLSX contract

Routes:

- GET `/api/suppliers/{supplierId}/projects/{projectId}/account.xlsx`
- GET `/api/contractors/{contractorId}/projects/{projectId}/account.xlsx`

The export applies the same `from`, `to`, `currency`, and `category` filters and the same canonical project authorization as Level 3. `page`, `pageSize`, `sort`, and `direction` are ignored for workbook completeness: the server gathers the full authorized filtered dataset. No financial mutation occurs. Unauthorized party/project combinations return 404.

The workbook uses an RTL Arabic worksheet (`حساب المورد` or `حساب المقاول`) with typed date and decimal cells. It contains party/project identity, selected filters, report status, current position, actual cash versus effective settlement, opening/period/closing values, and every filtered transaction row with date, category, reference, canonical source type/ID, currency, amount, obligation effect, settlement effect, cash effect and status. Invoice and component rows, contractor contract/statement/deduction rows, refunds, credits, applications, corrections and historical source references are represented through the same Level 3 rows. Display-only rows carry zero effects and are never summed as additional obligations.

The current summary layout uses these deterministic cells: `B7` إجمالي المستحق, `B8` إجمالي التسويات, `B9` الرصيد المتبقي, `B10` المدفوع النقدي الفعلي, `B11` المبالغ المستردة, `B12` صافي المدفوع النقدي, `B13` الرصيد الدائن المتاح, `B14` علينا, and `B15` لينا. Period values follow below. Numeric values are stored as numeric Excel cells; dates are Excel date cells. The generated package contains no formulas, calculation chain or external workbook relationships, so it has no stale formula cache. Incomplete history displays `البيانات التاريخية غير مكتملة` and leaves unavailable opening/closing cells blank.

### C3/C4 executed evidence

On disposable PostgreSQL with authenticated HTTP, supplier and contractor exports both returned the approved XLSX content type. Supplier invoice fixture `400 + 600` reconciled to obligation cell `B7=1000` as a numeric value; the worksheet XML contained no `<f>` formula nodes and no `externalLinks` package entries. Contractor export passed the same package checks. An out-of-scope supplier/project export returned HTTP 404. Existing C2 PostgreSQL/API scenarios and the focused 45-test Release regression filter remained green. This acceptance does not claim complete parity with unavailable `191(2).xlsx`; existing template limitations and original workbook evidence limitations remain documented above.

## Earlier Slice C local checkpoint — superseded by C2 above

C2 local continuation: added the two `/api/{suppliers|contractors}/{id}/projects/{projectId}/account` routes in `PartyAccountsController.Project.cs`. Release compilation passes. They enforce canonical project visibility before reading positions, reuse Slice B current balances, and expose an initial dated source row projection with currency/category/date filters and stable pagination. Historical opening/closing are deliberately null (`incomplete_history`) because immutable reconstruction is not yet connected. This is not C2 acceptance. Missing: full specialized/historical/audit/contract-item adapters, complete event reconstruction, current cash totals/action eligibility, and real PostgreSQL/HTTP numeric acceptance. Do not publish these endpoints as a complete account contract. No C2 HTTP evidence or new sanitized response example exists yet.

Baseline `67f02edabb7ed8b7496a60ce3007b08ccebd9b85`: all four GitHub workflows independently checked successful (runs 47714903754, 47714903841, 47714903889, 47714903786).

Added `PartyAccountPeriod` as a pure projection of canonical dated effects, with inclusive business dates, Africa/Cairo instant conversion, currency separation, and explicit null opening/closing balances when history is incomplete. Two focused Release tests passed, zero failed/skipped: 20000 opening + 30000 obligations - 15000 settlements = 35000 closing; credit application affects settlement without cash. These are unit tests, not PostgreSQL/HTTP acceptance.

Continuation: complete contract/reporting-standard review; implement canonical source/event adapters with reliable correction/cancellation reconstruction or explicit incompleteness; then Level 3 scoped controllers, independent category pagination, RTL XLSX export, real PostgreSQL/API/cell acceptance and full backend regressions. No Level 3 HTTP route or export exists at this checkpoint. Do not treat the pure projection as evidence that legacy financial history can be reconstructed. No new production access or frontend work.

## Current acceptance — 2026-12-07

This section supersedes the earlier implementation checkpoints below. Slice B implements only Levels 1 and 2. No migrations, frontend changes, production access, Level 3 or new XLSX implementation.

### Routes and DTOs

- GET `/api/suppliers/accounts` and `/api/contractors/accounts`: `PartyAccountPage`.
- GET `/api/suppliers/{id}/account` and `/api/contractors/{id}/account`: `PartyProjectPage`.
- Existing `/api/suppliers` and `/api/contractors` remain array responses, unchanged.

Query: `search?: string`, `projectId?: int`, `currency?: string`, `page=1`, `pageSize=25` (1–100), `sort=name|id`, `direction=asc|desc`. Invalid page/sort inputs return 400. Currency is trimmed/uppercased; unmatched currencies return empty results, never conversion or currency aggregation.

`PartyAccountPage`: items, page, pageSize, totalItems, summary.
`PartyAccountRow`: partyId, name, authorizedProjectCount, balances, accountStatus (`outstanding`, `credit`, `settled`).
`PartyProjectPage`: partyId, name, items, page, pageSize, totalItems, summary.
`PartyProjectRow`: projectId, name, balances.
`PartyCurrencySummary`: currency, obligations, effectivePaid, outstandingLiability, availableCredit, owedToCompany, owedByCompany (decimal monetary values).

Level 1 search matches party or project names; Level 2 search matches project names. Search, project and currency filters affect the entire matching summary; pagination affects items only. Counts are matching parties or distinct projects, respectively. ID breaks sorting ties. An invisible direct party returns 404; an authorized party with no matching filtered projects returns empty items/summary. Authentication and existing `suppliers.view` are mandatory; canonical effective project scope filters financial results and metadata. Normal 401/403 responses apply.

### Financial semantics and Arabic labels

`obligations` — إجمالي المستحق: current party obligations, including contractor deductions; deductions do not reduce recognized source works.
`effectivePaid` — إجمالي المدفوع: effective settlement, including consumed credit and excluding refunds/retained credit. It is NOT actual cash expenditure.
`outstandingLiability` — الرصيد المتبقي and `owedByCompany` — علينا: nonnegative liability within each project/currency, summed without cross-project offsets.
`owedToCompany` — لينا: positive effective-settlement surplus over obligations; not proof of a refundable cash entitlement.
`availableCredit` — الرصيد الدائن المتاح: remaining canonical credit, separate from receivables and liabilities.

Invoice component obligations are counted once; headers/generated movements are not added again. Non-invoice supplier site work is included. Contractor contract-only associations remain visible. Actual payments survive obligation cancellation; refunds and retained credits release settlement, and consumed credits settle the target without creating cash. Same-project reallocation has no consolidated cash effect. Payment endpoints and business rules are unchanged.

### Sanitized HTTP example

Actual four-project supplier fixture, identity/name sanitized and items abbreviated:

```json
{"partyId":1,"name":"QA Supplier","items":[{"projectId":1,"name":"Project A","balances":[{"currency":"EGP","obligations":30000,"effectivePaid":10000,"outstandingLiability":20000,"availableCredit":0,"owedToCompany":0,"owedByCompany":20000}]}],"page":1,"pageSize":1,"totalItems":4,"summary":[{"currency":"EGP","obligations":100000,"effectivePaid":45000,"outstandingLiability":55000,"availableCredit":0,"owedToCompany":0,"owedByCompany":55000}]}
```

### Executed evidence

Real Release API with cookie authentication, password rotation and CSRF against disposable PostgreSQL 16.16 (`emg_pro071b_qa`, port 55479; API 5149). No production data/configuration was copied.

| Fixture | Expected | Actual |
|---|---|---|
| Supplier/contractor oracle independently | obligations 100000 / paid 45000 / liability 55000 | Exact match |
| 100 projects for each party | 100 unique sorted rows across six pages, stable summary | PASS |
| Search/project filter | One matching project and scoped totals | PASS |
| Engineer assigned to A | 30000 obligations, hidden project empty, hidden party 404, hidden search count 0 | PASS for both |
| Contractor USD source work | USD 700; EGP 100000 unchanged | Exact match |
| Historical EGP for each party | 1000 / 300 / 700 | Exact match |
| Historical USD for each party | 200 / 50 / 150 | Exact match; currency filters isolated |
| Invoice components 400 + 600 | 1000, without header/movement duplication | 1000 |
| Supplier/contractor initial lifecycle | 100000 / 40000 / 60000 | Exact match |
| Contractor deduction 20000 | obligation 80000, liability 40000; works remain 100000 | Exact match, cash unchanged |
| Source correction | obligation 80000, liability 40000 | Exact match |
| Refund 15000 + credit 25000 cancellation | obligation 0, cash 175000, liability 0, credit 25000 | Exact match for both |
| New obligation before credit application | liability 30000 AND credit 25000 | Separate values, exact match |
| Credit consumed | obligation 30000, effective paid 25000, liability 5000, credit 0 | Exact match; cash unchanged |
| Existing list contracts | JSON arrays | PASS |

Executed `party_accounts.py`, `party_accounts_history.py`, plus existing `supplier_lifecycle.py` and `contractor_lifecycle.py` with `EMG_PARTY_ACCOUNT_ACCEPTANCE=true`. Existing assertions were preserved, including supplier concurrent cancellation/consumption and its existing export check (not a claim of new exact-cell XLSX acceptance).

Release regression filter: PartyAccountProjectionTests, PartyVisibilityTests, SupplierInvoiceTests, CanonicalRoleScopeTests, FinancialResolutionTests, ProjectAccountingLifecycleTests, AdvanceAllocationIntegrityTests, AdvanceAllocationTargetsTests and CustodyTransferTests: **43 passed, 0 failed, 0 skipped**. Includes PRO-03 receipt/optional reference checks and PRO-04 financial regressions. Release build passed with four existing warnings. This is focused regression evidence, not an assertion that every repository test/CI workflow was rerun.

### Reproduction, frontend handoff and limits

Run the Release API on a disposable migrated database with synthetic bootstrap. `party_accounts.py` requires `EMG_PARTY_API_URL` and `EMG_PARTY_QA_PASSWORD`; password rotation appends `R1!`, so subsequent scripts require the current password. Historical preparation requires `psycopg[binary]==3.2.10`, `EMG_PARTY_QA_DSN`, and asserts the exact local QA database/port before inserting synthetic fixtures. Its assertions use authenticated HTTP. Other financial fixture mutations use existing APIs.

Antigravity: Level 1 table; Level 2 summary plus paginated project table. No project tabs/chips or payment actions in either overview. Use server summaries, not page totals. Current positions only: dates, Level 3 and new exports are deferred. Complete original workbook corpus remains unavailable; no broken `#REF!` formulas or full historical-parity claim.

100-project tests establish functional scalability, not production latency. Current readers materialize scoped positions and perform per-party queries; profile larger populations before optimizing. Supplier operational payments remain EGP under the existing contract; historical currencies remain separate. Future payment controls must revalidate current capacity and existing action permissions through existing mutation APIs.

## Earlier checkpoints (historical; superseded above)

## Slice B execution checkpoint

Four HTTP routes now compile and execute: `GET /api/suppliers/accounts`, `GET /api/contractors/accounts`, `GET /api/suppliers/{id}/account`, `GET /api/contractors/{id}/account`.

Query fields: `search`, `projectId`, `currency`, `page` (minimum 1), `pageSize` (1–100), `sort` (`name` or `id`), `direction` (`asc` or `desc`). Invalid page/sort inputs use automatic API validation. Missing authorized party relationships return 404. All routes require authenticated `suppliers.view`; project IDs use canonical effective scope. Existing list controllers are unchanged.

Level 1 returns `PartyAccountPage` (`items`, `page`, `pageSize`, `totalItems`, `summary`). Level 2 returns `PartyProjectPage` (`partyId`, `name`, paginated project `items`, `page`, `pageSize`, `totalItems`, `summary`). Currency summary fields are `currency`, `obligations`, `effectivePaid`, `outstandingLiability`, `availableCredit`, `owedToCompany`, `owedByCompany`. Summary uses the complete matching dataset before pagination. Level 2 search matches project names. No payment operations are exposed by these routes.

Actual synthetic PostgreSQL 16.16 plus Release API HTTP execution of `BackEnd/tests/acceptance/party_accounts.py` passed for suppliers and contractors independently: four projects, obligations 100000, effectivePaid 45000, outstandingLiability 55000. Level 1 and Level 2 summaries matched, second-page totals were unchanged, and both legacy list routes still returned arrays. The test uses real login/password rotation and CSRF.

This is NOT full Slice B acceptance. Remaining gates: authoritative refund/retained-credit reconciliation for contractor sources; complete supplier site/historical-source relationship coverage; invoice double-counting regression; 100-project HTTP scalability; multi-currency HTTP acceptance; scoped and unauthorized direct-ID HTTP acceptance. Existing canonical readers have differing coverage and must be reconciled before claiming the adapter complete. Do not publish this checkpoint as frontend-ready or infer acceptance from the basic four-project oracle.

No Level 3 or XLSX work is included in Slice B.

Baseline: `a4224f9889b3fed9cef57d4fe089bb4d3270e877`.

## Implemented slice

`Modules/PartyAccounts/PartyAccountProjection.cs` provides a pure read projection over already authorized, canonically reconciled project positions. It groups currencies independently, retains liabilities and credits separately, uses stable name/identity ordering, and computes summaries before pagination. Search matches party or project names; project/currency/search filters restrict both rows and summary. Page changes do not alter summary.

`AvailableCredit` is not added to `Receivable`. `OwedByCompany` reflects outstanding liabilities without offsetting credits from another project. No payment or accounting persistence is performed. This component is not yet registered behind an HTTP endpoint and must not be treated as a complete accounting reader.

## Verified so far

Release `dotnet test` filtered to `PartyAccountProjectionTests`: 2 passed, 0 failed, 0 skipped. This compiled the backend and verified the four-project 100,000/45,000/55,000 oracle, the additional A payment producing 50,000 paid and 50,000 outstanding, stable totals on an empty page, currency separation, and 102 associated project positions. These are pure projection tests, not PostgreSQL or HTTP acceptance, and do not prove custody movement.

## Exact continuation point

1. Complete required accounting/oracle/reporting contract reading before implementing domain adapters.
2. Add scoped canonical supplier and contractor position readers. Apply `ProjectPermission.AccessibleProjectIds` before materializing financial data. Do not reuse a global flag plus assignment filtering as a substitute for permission-specific effective scope.
3. Existing supplier list aggregates are not a sufficient source for new currency-separated account DTOs. Review canonical operational obligations, invoice/source representation, historical imports and FinancialResolution effects rather than copying scalar list totals.
4. Existing contractor account sources include remaining credits in paid rows; map available credit independently, preserving accepted legacy responses. Resolve effective settlement through canonical readers, with deductions separate from recognized works.
5. Expose the approved Level 1/2/3 routes, historical reconstruction limitations and XLSX exports; existing list responses remain unchanged.
6. Run real PostgreSQL/authenticated HTTP/exact-cell XLSX acceptance, then existing financial regressions. Complete this document with actual DTOs, sanitized HTTP examples and frontend handoff only after those endpoints exist.

This checkpoint does not include frontend changes, production access or deployment. The reservation endpoints and additive migration are implemented locally; acceptance remains required before frontend integration.

## PRO-07.1-D reservation account fields

Level 3 supplier accounts include reservation funding and delivery rows. The
XLSX export labels `تمويل الحجز المقيد`, `المستهلك من الحجز` and
`الرصيد المقيد المتبقي` separately from ordinary available credit, liabilities,
receivables and cash payments. Reservation funding is actual cash once;
deliveries settle linked obligations without additional cash. Level 1 and Level
2 remain read-only and do not expose funding or consumption actions.

## Supplier material reservations

Supplier account readers expose reservation funding separately from effective
settlement. `remainingFundedAmount` is restricted supplier material balance and
must not be merged into `availableCredit`, liabilities or receivables. Delivery
consumes that balance and recognizes the linked supply once. See
[`supplier-material-reservations-contract.md`](supplier-material-reservations-contract.md).
