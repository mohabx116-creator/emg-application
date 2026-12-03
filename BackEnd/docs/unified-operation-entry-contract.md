# Unified Operation Entry Contract

This contract is backend-only. It does not change the existing FrontEnd routes. It gives a single authenticated API entry point that resolves the selected project section to exactly one canonical financial table.

## Routes

### Read the enabled sections

`GET /api/projects/{projectId}/operation-entry`

Requires `projects.view` and an authorized project. The response lists the actual active project sections, their canonical operation type, whether the current user can create them, supported valuation modes, and the project’s reusable unit history.

### Create one operation

`POST /api/operations`

Requires an authenticated user with the section-specific create permission and project access. The server validates the project, active section, permission, counterparty and valuation before inserting one record.

The response is a `UnifiedOperationResult` containing `entityType` and `entityId`. These are the canonical resource identifiers for follow-up attachments, reads, corrections and supported settlement routes.

## Required fields

All operations require:

```json
{
  "projectId": 84,
  "targetSection": "الخرسانة",
  "description": "صب قاعدة المحور A"
}
```

The target must be one of the names returned by the options route. Canonical keys (`movements`, `excavation`, `concrete`, `steel`) may be used when they resolve to one unambiguous enabled section. For custom finishing sections, send the exact enabled section name; the server derives `workType` from that name and does not accept a conflicting work type.

Every operation also needs one valid valuation:

- `valuationBasis: "quantity"` with `quantity > 0` and `unitPrice >= 0`; the rounded amount is `quantity * unitPrice` and must be greater than zero.
- `valuationBasis: "direct_amount"` with `amount > 0`. This is supported for every canonical section when the work is financially meaningful as a lump-sum obligation. Specialized records store `ValuationBasis = "direct_amount"` and leave quantity/rate/dimensions null; the API never invents quantity, rate or dimensions. The default unit for an omitted direct-amount unit is `مقطوعية`.

If `valuationBasis` is omitted, the server infers `direct_amount` only when `amount` is present without quantity/rate; otherwise it expects quantity valuation.

## Optional common fields

`operationDate` defaults to the Egypt company-local business date. `currency` defaults to `EGP`; specialized records accept only `EGP`, while site movements accept the existing `EGP` and `USD` restrictions. `unit`, `supplierId`, `contractorId`, `counterpartyType`, `accountCategory`, `notes`, and section-specific fields are optional. Site movements additionally preserve `fundingSource`, `recipient`, `workCategory`, `details`, `reference`, `expenseCategory`, `paidTo`, `paymentMethod`, and `initialSettlement`.

At most one of `supplierId` and `contractorId` may be supplied. If either is supplied, it must reference an active canonical supplier or contractor. A missing counterparty creates a no-counterparty record; no artificial party is created.

`unit` is validated, scoped to the project, and matched case/whitespace-insensitively against the project’s existing unit history. A new custom name is retained as supplied; it is never converted into another unit.

## Section-specific fields

### Site movements (`movements`)

Optional: `movementType` (`مصروفات` or `وارد`, default `مصروفات`), `fundingSource`, `recipient`, `workCategory`, `expenseCategory`, `details`, `reference`, `paidTo`, `paymentMethod`, `initialSettlement`. Incoming movements keep their funding/source fields; incoming movements cannot receive an expense settlement.

`initialSettlement` uses the existing site-movement settlement contract and is allowed only for a site movement. It preserves custody, currency, duplicate-reference, authorization and contractor/supplier settlement rules. Attachments are uploaded after creation using `POST /api/attachments/site-movement/{entityId}`.

### Excavation (`excavation`)

Optional: `calculationMethod`, `length`, `width`, `depth`, `soilType`.

The default method is `كمية مباشرة`, which needs quantity and unit price. `مساحة` requires positive length and width and derives quantity as `length * width`; `حجم` derives `length * width * depth`. A supplied quantity must equal the derived value after three-decimal rounding. For `direct_amount`, no dimensions, quantity or rate are accepted; the stored calculation method is `مبلغ مباشر`. Attachments use `POST /api/attachments/excavation/{entityId}`.

### Concrete (`concrete`)

For `quantity`, quantity and unit price are required. For `direct_amount`, both are omitted and stored as null. Optional classifications include `concreteType`, `elementType`, `mixGrade` and `deliveryNoteNumber`; `concreteType` keeps the existing default when omitted. Attachments use `POST /api/attachments/concrete/{entityId}`.

### Steel (`steel`)

For `quantity`, quantity and unit price are required. For `direct_amount`, both are omitted and stored as null. Optional fields include `operationType`, `steelType`, `barDiameter`, `grade` and `deliveryNoteNumber`; `operationType` keeps the existing `توريد حديد` default when omitted. Attachments use `POST /api/attachments/steel/{entityId}`.

### Finishing (`finishing`)

For `quantity`, quantity and unit price are required. For `direct_amount`, both are omitted and stored as null. `workType` is derived from the explicitly selected enabled section. Optional fields are `areaName` and `accountCategory`. Attachments use `POST /api/attachments/finishing/{entityId}`.

## Canonical routing and accounting

The mapping is one-to-one:

| Operation | Canonical table | Duplicate site movement created? |
| --- | --- | --- |
| Site work | `site_movements` | No; this is the canonical row |
| Excavation | `excavation_records` | No |
| Concrete | `concrete_records` | No |
| Steel | `steel_records` | No |
| Finishing/custom enabled section | `finishing_records` | No |

Specialized rows retain supplier or contractor identity directly. They are included in the existing project works and supplier/contractor account readers. No synthetic contractor statement or payment is created by this endpoint; later settlement follows the existing supplier invoice or contractor contract/statement services.

Legacy projects with no stored project type/categories receive a compatibility catalog for the standard canonical sections at this endpoint only. The project record is not rewritten and its existing project summary remains unclassified.

## Rejections

The API returns `400` for missing/invalid valuation, disabled sections, conflicting counterparties, invalid custom units, unsupported currency or unsupported settlement mode. It returns `403` for missing project or section creation authorization and `404` when the project does not exist on the options route.

## Exact request/response examples

The following requests are independent examples; each creates exactly one canonical row.

### Site movement, quantity

```json
{"projectId":84,"targetSection":"أعمال الموقع","description":"ردم","valuationBasis":"quantity","quantity":10,"unit":"م3","unitPrice":125}
```

### Site movement, direct amount

```json
{"projectId":84,"targetSection":"أعمال الموقع","description":"نقل مخلفات","valuationBasis":"direct_amount","amount":300}
```

### Excavation, measured volume

```json
{"projectId":84,"targetSection":"الحفر","description":"حفر أساس","valuationBasis":"quantity","calculationMethod":"حجم","quantity":24,"unit":"م3","unitPrice":120,"length":2,"width":3,"depth":4}
```

### Excavation, direct amount

```json
{"projectId":84,"targetSection":"الحفر","description":"حفر مقطوعية","valuationBasis":"direct_amount","amount":2880}
```

### Concrete, quantity and supplier

```json
{"projectId":84,"targetSection":"الخرسانة","description":"صب قاعدة المحور A","valuationBasis":"quantity","quantity":100,"unit":"م3","unitPrice":500,"supplierId":17,"concreteType":"خرسانة مسلحة"}
```

### Concrete, direct amount

```json
{"projectId":84,"targetSection":"الخرسانة","description":"خرسانة مقطوعية","valuationBasis":"direct_amount","amount":50000}
```

### Steel, quantity and contractor

```json
{"projectId":84,"targetSection":"الحديد","description":"توريد حديد","valuationBasis":"quantity","quantity":2,"unit":"طن","unitPrice":25000,"contractorId":23}
```

### Steel, direct amount

```json
{"projectId":84,"targetSection":"الحديد","description":"حديد مقطوعية","valuationBasis":"direct_amount","amount":12500}
```

### Finishing/custom enabled section

```json
{"projectId":84,"targetSection":"أعمال لاندسكيب","description":"تنفيذ لاندسكيب","valuationBasis":"quantity","quantity":20,"unit":"م2","unitPrice":100,"areaName":"الواجهة"}
```

### Finishing, direct amount

```json
{"projectId":84,"targetSection":"أعمال لاندسكيب","description":"لاندسكيب مقطوعية","valuationBasis":"direct_amount","amount":2000}
```

Successful response shape:

```json
{"entityType":"concrete","entityId":901,"projectId":84,"targetSection":"الخرسانة","operationType":"concrete","description":"صب قاعدة المحور A","currency":"EGP","valuationBasis":"quantity","quantity":100,"unitPrice":500,"totalAmount":50000,"unit":"م3","operationDate":"2026-12-03T00:00:00Z","status":"مرحّل","supplierId":17,"contractorId":null}
```

Direct-amount response shape:

```json
{"entityType":"concrete","entityId":902,"projectId":84,"targetSection":"الخرسانة","operationType":"concrete","description":"خرسانة مقطوعية","currency":"EGP","valuationBasis":"direct_amount","quantity":null,"unitPrice":null,"totalAmount":50000,"unit":"مقطوعية","operationDate":"2026-12-03T00:00:00Z","status":"مرحّل","supplierId":null,"contractorId":null}
```

## Validation errors and restrictions

Error responses use the API's normal problem response and include a stable `code` and Arabic `message`, for example:

```json
{"code":"section_not_enabled","message":"القسم المستهدف غير مفعّل لهذا المشروع."}
```

Other stable validation codes include `project_required`, `description_required`, `valuation_invalid`, `valuation_conflict`, `unit_invalid`, `counterparty_conflict`, `counterparty_invalid`, `supplier_invalid`, `contractor_invalid`, `currency_unsupported`, `movement_type_unsupported`, `operation_fields_contradictory`, `excavation_measurement_required`, `excavation_measurement_conflict`, `excavation_quantity_conflict`, and `settlement_unsupported`. Missing project/section authorization is `403`; an unknown project on options is `404`.

Units are project-scoped reusable labels. Matching is whitespace/case-insensitive; the first historical spelling is reused. A new normalized name is stored as supplied. No quantity conversion is performed, and the same normalized unit cannot silently represent different units.

Only site movements accept `initialSettlement`, because that is the existing custody-backed settlement contract. Supplier attribution creates a supplier obligation. Supplier payments use `POST /api/suppliers/{supplierId}/payments`; for a specialized obligation send `sourceEntityType` (`excavation`, `concrete`, `steel`, or `finishing`) and its `sourceEntityId`, with `supplyId` omitted. Contractor payments use `POST /api/contractors/{contractorId}/payments` with the same source identity and both `contractorStatementId` and `siteMovementId` omitted. These canonical source identities support partial and full settlement and preserve `paymentSource` (`مكتب`, `مهندس`, or `مالك مباشر`) and the existing custody validation. Existing site-movement invoice, settlement and statement workflows are unchanged. Direct-amount specialized obligations are deliberately not converted into measured statements or duplicate site movements. Specialized records are EGP-only.

Example specialized supplier settlement:

```json
{"projectId":84,"amount":20000,"currency":"EGP","paymentSource":"مكتب","sourceEntityType":"concrete","sourceEntityId":901,"reference":"CONCRETE-PART-1"}
```

Example specialized contractor settlement:

```json
{"projectId":84,"amount":30000,"currency":"EGP","paymentSource":"مالك مباشر","sourceEntityType":"steel","sourceEntityId":902,"reference":"STEEL-FULL-1"}
```

Payment requests reject mixed source identities, unsupported currencies, custody/source contradictions, and amounts above the canonical obligation after prior non-cancelled payments. An unsupported operation remains: a direct specialized obligation cannot be inserted into a measured contractor statement because it has no accountable quantity/rate; settle it through the canonical source payment route instead.

Corrections/cancellation continue through the existing workflow/correction routes, and attachments are separate uploads to `/api/attachments/{entityType}/{entityId}`. The unified endpoint never creates a duplicate site movement, synthetic contractor statement, or unsupported payment.

## Example: EGP 50,000 concrete

```json
{
  "projectId": 84,
  "targetSection": "الخرسانة",
  "description": "صب قاعدة المحور A",
  "valuationBasis": "quantity",
  "quantity": 100,
  "unit": "م3",
  "unitPrice": 500,
  "concreteType": "خرسانة مسلحة",
  "elementType": "قاعدة"
}
```

This creates one `concrete_records` row with `totalAmount = 50000`. The existing final-account reader recognizes that row once, so concrete works and total project works each increase by exactly `50000` EGP. No `site_movements` row is added.
