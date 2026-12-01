# Project Types API Contract

Status: backend contract for Structural and Finishing projects. Frontend implementation is owned by Antigravity and is intentionally outside this change.

## Project types

`ProjectType` is nullable for compatibility.

| Value | Default execution sections |
|---|---|
| `Structural` | `أعمال الموقع`, `الحفر`, `الخرسانة`, `الحديد` |
| `Finishing` | `أعمال الموقع`, `الجبس`, `السباكة`, `الكهرباء`, `المحارة`, `الأرضيات` |
| `null` | No automatic classification or section creation |

The server never converts an existing `null` project to Structural or Finishing.

## Create project

`POST /api/projects`

Permission: `projects.create`. Additional gated options:
- Custom `code` requires `projects.update` (or administrator).
- Non-default `enabledSections` require `work-items.manage` (or administrator).
- `engineerId` requires `users.assign-project` (or administrator) and must reference an active `engineer` or `project_manager` user.

Example:

```json
{
  "name": "مشروع تشطيبات عرابي",
  "code": null,
  "projectType": "Finishing",
  "clientName": "العميل",
  "ownerName": "المالك",
  "payerName": "الدافع",
  "location": "الموقع",
  "status": "نشط",
  "engineerName": null,
  "officeSharePercentage": 5,
  "engineerId": 17,
  "enabledSections": ["أعمال الموقع", "الجبس", "السباكة", "الكهرباء", "المحارة", "الأرضيات"]
}
```

Behavior:

- `name` is required.
- `code` is optional. When omitted, the backend generates a unique `PRJ-...` code. Existing codes are never changed.
- `officeSharePercentage` must be between 0 and 100.
- `projectType`, when supplied, must be `Structural` or `Finishing`.
- The project, default/custom sections, and optional engineer assignment are committed in one transaction.
- No works, funding, payments, custody, or opening balances are created.
- A requested custom section does not create a financial record; it only enables a project-scoped category.

## Project reads

- `GET /api/projects`
- `GET /api/projects/{id}`

Both responses retain the existing project summary fields and add:

```json
{
  "projectType": "Finishing",
  "executionSections": ["أعمال الموقع", "الجبس", "السباكة", "الكهرباء", "المحارة", "الأرضيات"]
}
```

Project visibility remains controlled by the existing permission and project-assignment rules.

`PUT /api/projects/{id}` accepts the existing update fields plus optional `projectType`. Setting it is metadata-only and does not create, delete, classify, or recalculate financial records. Omitting it preserves the legacy `null` value for compatibility with existing callers.

## Execution records

The existing canonical records remain authoritative:

| Operation | Existing endpoint/entity |
|---|---|
| Site work | Site movements / `SiteMovement` |
| Excavation | Excavation module / `ExcavationRecord` |
| Concrete | Concrete module / `ConcreteRecord` |
| Steel | Steel module / `SteelRecord` |
| Finishing sections | Finishing module / `FinishingRecord` |
| Supplier obligations | Supplier supplies and invoices |
| Contractor obligations | Contractor contracts and statements |
| Funding | Advances and direct-owner funding |
| Custody | Custody designations, receipts and transfers |
| Office fees | Final Accounts office-fee services |

Payments never create work rows. Work recognition never creates owner funding or physical custody.

## Finishing category behavior

`GET /api/work-categories?projectId={id}` returns active global and project-scoped categories. The existing `POST /api/work-categories` remains the controlled path for additional authorized sections.

`GET /api/finishing?projectId={id}` and `POST /api/finishing` continue to use `FinishingRecord`. The record remains attributable to the project and subject to existing permission and assignment checks.

Reports and XLSX exports consume the same canonical records through `ReportsService`, `FinalAccountsService`, and the existing report builder. They must not import payment rows as works or duplicate a historical linked row.

## Finishing period report & XLSX export

### JSON report

`GET /api/reports/projects/{projectId}/finishing?from=YYYY-MM-DD&to=YYYY-MM-DD`

- Permission: `reports.view` (scoped to assigned projects unless administrator/director/accountant).
- Returns `400 Bad Request` when `from > to`.
- Returns `404 Not Found` if the project does not exist, is outside actor scope, or its `projectType` is not `Finishing`.
- Response (`FinishingReport`):
  - `from`, `to`: optional `DateOnly` period bounds.
  - `executionSections`: active execution section names for the project.
  - `finalAccount`: canonical `FinalAccountSummary` (works, funding, allocations, settlements, client balance, office fees, custody, per-currency summaries, section summaries).
  - `items[]` (`FinishingPeriodItem`): grouped by `(section, item, party, unit, rate, currency)` with `previousQuantity`, `currentQuantity`, `cumulativeQuantity`, `undatedQuantity`, `previousValue`, `currentValue`, `cumulativeValue`, `undatedValue`. Previous and cumulative quantities are reporting aggregations only and never create financial transactions.
  - `lines[]` (`FinishingLine`): underlying canonical work rows (`section`, `item`, `party`, `unit`, `rate`, `currency`, `date`, `quantity`, `value`, `source`, `id`, `reference`).

### Finishing XLSX export

`GET /api/reports/projects/{projectId}/finishing.xlsx?from=YYYY-MM-DD&to=YYYY-MM-DD`

- Permission: `reports.export` (same project scope and `Finishing` project type gate).
- Content-Type: `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet`, filename `project-{projectId}-finishing.xlsx`.
- Generates four Arabic RTL worksheets:
  1. `حساب نهائي` — per-currency works, work funding, client balance, office fee, office allocated funding, actual office payments, and remaining office fee.
  2. `ملخص الأقسام` — per-section currency, works, allocated funding, and section balance (`null` when funding is unknown).
  3. `كميات الفترة` — previous, current-period, dated cumulative, and undated quantities & values per grouped item.
  4. `تفاصيل المصدر` — individual source lines with coordinates/references.

## Workbook replacement boundary for project 84

The Oraby workbook is source evidence for a controlled project-84 replacement rehearsal. The live project is not replaced by this contract or migration. A replacement run must:

1. Verify project 84 and code `oraby`.
2. Capture a recoverable project-scoped archive of existing experimental records and relationships.
3. Require an isolated database copy and an idempotency key based on workbook SHA-256.
4. Stage and review every source row with worksheet and source-row provenance.
5. Post only approved, supported rows through the existing reviewed workbook mechanism.
6. Preserve unresolved payments, dates, prices, parties, returns, and custody attribution as unresolved evidence.
7. Confirm that every other project has identical financial controls before and after.

No source allocation is treated as an additional receipt. No `#REF!` formula is reproduced.
