# PRO-07.1 implementation checkpoint — not an accepted API contract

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
