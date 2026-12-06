# PRO-07.0 — Supplier & Contractor Accounts Audit

**Mode:** audit only — no backend, frontend, database, production, or workbook changes.

**Reviewed repository baseline:** `19c64877f4b56fcec6a4a23c1d34751a3a658fdf` (local `main` synchronized fast-forward-only with `origin/main`).

**Production context:** PRO-04 is deployed according to the handoff, while comprehensive owner acceptance remains deferred to the PRO-12 review. This document does not perform production access or validation.

## Verdict

**PRO-07.0 — READY FOR IMPLEMENTATION**

The owner-approved three-level account model and the existing canonical accounting services are sufficient to start implementation. The original workbook corpus is incomplete locally, and one supplied workbook contains broken final-account formulas; those are documented limitations, not reasons to invent a second accounting model.

## 1. Evidence and scope

Reviewed read-only:

- `AGENTS.md`, `docs/EMG-ChatGPT-Handoff.md`, the EMG development and production skills, and the accounting/reporting contracts under `docs/`.
- Supplier and contractor controllers, services, DTOs, payment readers, FinancialResolution integration, custody readers, transaction-correction paths, reporting/XLSX references, and the existing acceptance scripts.
- The locally available owner-provided workbook `عرابي.xlsx`. It was inspected as an XLSX package; it was not imported, rewritten, or committed.
- `FrontEnd/src/Modules/EMG/contractorstatements/index.tsx`, `FrontEnd/src/Modules/EMG/Suppliers/index.tsx`, and `FrontEnd/src/Modules/EMG/SupplierDetails/index.tsx`, read-only.

The full original company workbook corpus was not available in the repository. `ProjectReportTemplate.xlsx` is a report template, not historical company evidence. No production balances or credentials are copied into this audit.

## 2. Original Excel evidence

The following references are from the available `عرابي.xlsx` workbook and are evidence of workbook structure and business relationships, not a replacement for the canonical database model.

| Sheet | Exact references | Observed relationship |
|---|---|---|
| `خاص باعمال الموقع` | `A5`; `J5:K7`; headers `A9:K9`; sample rows `10:12` | Client is in `A5`. `K5` totals payments, `K6` totals work, and `K7` is the difference. The detail columns distinguish date, work type, supplier, unit, rate, previous/current/cumulative quantities, work value, and payment. |
| `اعمال الجبس` | `J6:K8`; headers `A9:K9`; rows `10:12` | Same operational ledger shape: work value and payments are separate measures. |
| `اعمال السباكه` | `K6:K8`; rows `10:13` | Work total `150,986`, payments `141,986`, due `9,000`; row `11` contains a negative return (`-7,911`). Returns/corrections must remain distinguishable from payments. |
| `اعمال الكهرباء` | `K6:K8`; rows `10:13` | Payments and work can differ at line level, including an overpayment-looking row. The account must not infer settlement solely from work totals. |
| `اعمال المحاره` | `K6:K8`; row `10` | Work of `8,000` with no payment and a due amount of `8,000`. |
| `اعمال ارضيات` | `K6:K8`; rows `10:11` | Work contains decimal precision (`164,999.576` cached) and the due value is `-0.424`; reporting must preserve canonical decimal rules and explain rounding. |
| `دفعات تحت الحساب` | headers `A3:K3`; rows `4:12`; especially `J5:J8` | Category allocations and owner-funding entries coexist in the sheet. Rows `5:8` are labelled `تقفيل حساب`; owner clarification confirms these are actual works funding. Allocation is still not operational expenditure. |
| `كشف حساب نهائي` | `D9:D11`; headers `E8:K8`; formulas `E9:K10`, `H13:I13` | The final account contains `#REF!` references in the category and total formulas. It is not a trustworthy source for numerical acceptance and must not be reproduced. |

The workbook also shows why supplier/contractor accounts must retain source attribution: supplier materials, contractor workmanship, returns, actual payments, owner funding, office fee, and project sections are not interchangeable totals.

## 3. Existing implementation inventory

### Supplier backend

- `SuppliersController` currently exposes list/detail, supplies, invoices, obligations, payments, and credits routes.
- `SuppliersService.GetSuppliersAsync` derives visible-party summaries from project-scoped supplies, invoices, payments, historical records, and FinancialResolution records.
- `GetSupplierAsync` resolves through the visible supplier result, so direct-by-ID visibility follows the same project-scope filter.
- `GetObligationsAsync` returns project-linked operational obligations; `GetPaymentsAsync` returns project-linked payments.
- `GET /api/suppliers/{supplierId}/credits` already reads active supplier credit resolutions with positive remaining amounts and visible project scope. This is the correct source for available credit.

### Contractor backend

- `ContractorsController` exposes contractors, contracts/items, statements, payments, and XLSX statement export.
- `ContractorStatementService` combines contracts, statements, source work lines, settlements, payments, historical balances, and contractor FinancialResolution records into derived account data.
- `ContractorSourcePayments.EffectiveAmountAsync` is the canonical effective-payment calculation and must remain the source for contractor paid amounts.
- `ContractorStatementService` calculates statement net values as gross amount minus effective payments and deductions. Deductions must not be treated as source-work reductions.

### Shared financial and security services

- `FinancialResolution` stores refunds, credits, reallocations, reversals, and credit-consumption history.
- `CustodyTransferReader`, `CustodyPositionReader`, and `FinalAccountsService` provide the existing custody and financial projections.
- Transaction preview/correction/cancellation DTOs already carry proposed values, a non-empty reason at the API contract, and an optional `PreviewStateVersion`.
- Project visibility is resolved server-side; the proposed account APIs must reuse the same effective project scope rather than role names or client-side filtering.

### Frontend reuse and observed gaps

- The contractor screen already has consolidated account data, projects, statements, contracts, payments, and financial workflow actions. It is the best interaction reference.
- The supplier list currently renders a responsive card grid and client-side filtering. This conflicts with the approved table-based Level 1 requirement.
- Supplier details currently mix account data, operational supplies, payments, credit consumption, and correction dialogs. It can supply reusable components, but it is not yet a clean Level 2/Level 3 separation.
- Contractor details similarly aggregate projects in the party screen; project navigation should become a paginated table rather than one tab/chip per project.
- These are implementation gaps only; no frontend changes are made in this audit.

## 4. Accounting invariants

The implementation must preserve these rules:

1. Consolidated party accounts are derived read models, never a parallel ledger.
2. Every payment has one project, party, currency, and valid source attribution.
3. A payment in Project A cannot reduce Project B's liability.
4. There are no global unallocated supplier/contractor payments and no automatic cross-project offsets.
5. Supplier and contractor entities remain distinct even when their account navigation is shared.
6. Office custody, engineer custody, owner-direct settlement, funding, works, obligations, credits, refunds, and allocations remain distinct concepts.
7. Allocations do not create expenditure, cash, owner funding, or a second payment.
8. FinancialResolution effects are counted once through canonical effective-payment logic.
9. Currency balances are isolated.
10. Project scope, action permissions, amount caps, custody restrictions, and month-lock rules remain server-side.
11. Historical imported records and source evidence remain preserved; unknown historical attribution is not silently inferred.
12. No engineer personal financing, duplicate works, duplicate funding, duplicate payments, or duplicate credit consumption.

## 5. Gap analysis

| Area | Current evidence | Required closure |
|---|---|---|
| Three-level API | Existing list/detail/obligation/payment/credit routes are useful but do not expose one explicit paginated party-account and project-account contract. | Add backward-compatible read projections for party summary, associated projects, and one project account. Keep existing routes as compatibility aliases. |
| Supplier Level 1 | Card grid and client-side filtering in `Suppliers/index.tsx`. | Replace only the presentation layer with the approved table; server-side search, sorting, paging, project and currency filters. |
| Supplier Level 2 | Detail screen contains operational forms and mixed account sections. | Separate consolidated account reporting from project operations; no payment action in the consolidated view. |
| Contractor Level 2 | Existing account aggregation and project data are reusable. | Formalize a scalable project table and server pagination; do not create per-project tabs. |
| Project account | Existing obligations/payments/statements can be queried, but opening/period/closing and complete correction/refund/credit history are not one explicit contract. | Add a canonical project-account projection and detailed export using existing readers. |
| Payment attribution | Supplier and contractor services scope by project; contractor effective payments are canonical. | Add deterministic cross-project, cross-party, currency, duplicate, and historical-source acceptance tests. |
| Credits | Supplier credit read endpoint exists; contractor credit data is integrated into account sources. | Expose equivalent project-scoped contractor credit projection and prove fresh-context persistence and party isolation. |
| Deductions | Contractor statements expose deductions and net values. | Reconcile gross, deductions, effective payments, and liability in one project-account response; do not reduce recognized work for a deduction. |
| XLSX | Existing export infrastructure and contractor statement export exist. | Define project-account export cells/worksheets, validate exact stored values/formulas, and retain existing templates. |
| Historical imports | Historical balances and source lines are read in contractor/supplier services. | Add fixtures for unknown authors, imported obligations, source references, and project-specific visibility. |
| Workbook final account | Available workbook has broken `#REF!` formulas. | Do not copy those formulas. Use canonical projections and document any workbook field not represented. |

## 6. Proposed backward-compatible API contract

These are proposed read contracts for implementation; they do not authorize implementation in this audit.

### Level 1 — parties

Preserve `GET /api/suppliers` and `GET /api/contractors` with their existing response shapes unchanged. Introduce dedicated `GET /api/suppliers/accounts` and `GET /api/contractors/accounts` endpoints with optional query parameters:

`search`, `projectId`, `currency`, `page`, `pageSize`, `sort`, `direction`.

Response:

```text
items[]: {
  partyId, partyType, name, projectCount,
  totalObligationsByCurrency[], totalPaidByCurrency[],
  outstandingByCurrency[], availableCreditsByCurrency[],
  owedToCompanyByCurrency[], owedByCompanyByCurrency[], accountStatus
}
page, pageSize, totalItems, availableProjectIds
```

All values are server-calculated and grouped by currency. No operational payable rows are returned here.

### Level 2 — individual party account

Add backward-compatible read endpoints such as:

- `GET /api/suppliers/{supplierId}/account`
- `GET /api/contractors/{contractorId}/account`

Query: `search`, `projectId`, `currency`, `page`, `pageSize`, `sort`, `direction`.

Response contains party identity, consolidated totals, and a paginated `projects[]` table:

```text
projects[]: {
  projectId, projectName, obligationsByCurrency[], paidByCurrency[],
  outstandingByCurrency[], availableCreditsByCurrency[], accountStatus
}
```

The project rows are the navigation mechanism. Do not encode projects as tabs or chips.

### Level 3 — party/project account

Add:

- `GET /api/suppliers/{supplierId}/projects/{projectId}/account`
- `GET /api/contractors/{contractorId}/projects/{projectId}/account`
- `GET /api/suppliers/{supplierId}/projects/{projectId}/account.xlsx`
- `GET /api/contractors/{contractorId}/projects/{projectId}/account.xlsx`

Query: `from`, `to`, `currency`, `page`, `pageSize`, `sort`, `direction`.

Response must include:

```text
openingBalanceByCurrency[]
periodMovementsByCurrency[]
closingBalanceByCurrency[]
obligations[]
payments[]
settlements[]
refunds[]
credits[]
creditApplications[]
corrections[]
cancellations[]
historicalSources[]
```

Each financial row must carry project, party, currency, source type/id, date, status, and audit/reference metadata. Contractor rows additionally carry contract, statement, line, deduction, and recognized-work source relationships.

Authorization must first resolve the canonical effective project scope, then apply the project ID. An empty intersection is an empty/denied result, never unrestricted access. Payment mutations remain under existing project-specific endpoints and permissions.

## 7. Three-level frontend integration contract

1. **Party list:** table, server pagination/search/filter/sort, consolidated currency-separated totals, owed-to/owed-by columns, and an `فتح الحساب` action.
2. **Party account:** summary plus searchable/paginated associated-projects table. Each row opens the project account. No operational payment form or one-tab-per-project layout.
3. **Project account:** project-scoped financial summary, date/currency filters, opening/period/closing, detailed obligations and source records, payments/settlements, corrections/cancellations/refunds/credits, drilldown and XLSX export. Payment actions appear only here.

Reuse the contractor screen's approved Arabic RTL patterns and Berry/EMG components. Antigravity owns visual implementation; Codex supplies the authoritative data contracts and authorization behavior. Preserve the Berry customization gear and existing responsive identity.

## 8. Numerical acceptance oracle

### Deterministic multi-project oracle

For one party and one currency:

| Project | Obligation | Payment | Outstanding |
|---|---:|---:|---:|
| A | 30,000 | 10,000 | 20,000 |
| B | 40,000 | 10,000 | 30,000 |
| C | 10,000 | 5,000 | 5,000 |
| D | 20,000 | 20,000 | 0 |
| **Total** | **100,000** | **45,000** | **55,000** |

The Level 2 total must equal the sum of project rows. Registering an additional authorized custody-funded payment of 5,000 in A produces A paid 15,000 and A outstanding 15,000; B, C and D remain unchanged. Consolidated paid becomes 50,000 and outstanding becomes 50,000. Only A's selected custody decreases by 5,000. Cross-project reallocation, cross-currency requests, automatic offsets and global unallocated payments are prohibited.

### Workbook-derived checks

These are read-only evidence checks, not production expected values:

- Site: work `46,170`, payments `46,000`, due `170` (`J6:K7`/cached formula relationships).
- Gypsum: work `60,800`, payments `60,800`, due `0` (`J6:K8`).
- Plumbing: work `150,986`, payments `141,986`, due `9,000` (`K6:K8`), including a return row at `11`.
- Plastering: work `8,000`, payments `0`, due `8,000` (`K6:K8`).
- Flooring: cached work `164,999.576`, payments `165,000`, due `-0.424` (`K6:K8`); preserve the precision and explain the rounding difference.

The `كشف حساب نهائي` `#REF!` cells are a source-integrity failure, not values for the oracle. The report builder must be validated against canonical API/database values instead.

## 9. Required acceptance plan

Use disposable PostgreSQL, real authenticated HTTP, actual browser interaction, and exact-cell XLSX validation.

1. Seed one party across at least 40 projects, with a second party shared by multiple projects and unrelated parties.
2. Verify Level 1 filtering/search/paging and Level 2 totals equal the sum of project rows.
3. Verify independent payments in A/B/C/D and a partial/full settlement mix.
4. Verify supplier and contractor credits, refunds, reallocations, corrections, cancellations, and deductions.
5. Verify contractor gross, effective payments, deductions, and net liability independently.
6. Verify dates, opening/period/closing balances, currency isolation, and historical imported obligations/source references.
7. Verify direct-by-ID, search, exports, and browser navigation deny out-of-scope projects and unrelated parties.
8. Verify duplicate payment/reference protection and repeated/concurrent credit consumption.
9. Verify PRO-03 receipt attribution, PRO-04 FinancialResolution, custody, and user-archival regressions remain green.
10. Download the actual supplier and contractor project-account XLSX files; validate worksheet names and exact stored cells against the API oracle. Check formulas separately and do not claim recalculation from `openpyxl` alone.

## 10. Risks and unresolved business questions

- The complete original workbook corpus is unavailable locally; only `عرابي.xlsx` was available as direct source evidence. The owner/accountant should provide or approve any additional historical workbook mapping before final historical parity is claimed.
- The supplied final-account sheet contains broken `#REF!` formulas. It must not be copied into production reports.
- The existing template contract leaves dynamic multi-project detail-sheet organization unresolved; accountant approval is required before choosing a multi-sheet or paginated export layout.
- “Owed to company” versus “owed by company” needs an explicit Arabic business label and sign convention in the final UI, especially for credits and direct-owner settlements.
- Historical imported records may lack complete party/project/currency/source evidence. They must remain visible as historical/uncertain where evidence is insufficient, not be reclassified from balances alone.
- Invoice headers and component lines may appear hierarchically for drilldown. Financial totals must use canonical recognized obligations exactly once; never add an invoice header total to its component supply obligations.

## 11. Recommended implementation sequence

1. Freeze the accounting contract and sign convention with the accountant; retain the workbook limitations above.
2. Add server-side read projections and DTOs for Level 1/2/3 using existing supplier/contractor services and canonical effective-payment/custody readers.
3. Add PostgreSQL/API tests for scope, project/payment attribution, currency, historical sources, credits, deductions, concurrency, and 40+ project pagination.
4. Add exact-cell XLSX projections and tests without changing original templates or importing workbook formulas.
5. Hand the stable contracts to Antigravity for the three-level Arabic RTL UI using existing contractor components and visual governance.
6. Add browser acceptance for navigation, filters, project-specific actions, and refreshed balances at desktop/mobile sizes.
7. Run the full regression set and review any historical classification exceptions separately. No migration is presumed necessary for these read projections.

## Final audit conclusion

The current system contains reusable, canonical supplier and contractor accounting foundations, including project-scoped readers, contractor effective-payment logic, FinancialResolution, custody readers, historical sources, and existing exports. The main remaining work is to make the three-level account read model explicit and scalable, replace the supplier card-grid overview, and prove project/payment isolation with deterministic PostgreSQL/API/browser/XLSX acceptance.

**PRO-07.0 — READY FOR IMPLEMENTATION**
