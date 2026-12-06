# PRO-07.1 implementation checkpoint — not an accepted API contract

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

No new endpoint, migration, frontend change, production access, or deployment has been performed at this checkpoint. No external blocker or new owner authorization has been identified. PRO-07.1 remains incomplete; the next action is implementation, not another audit or permission request.
