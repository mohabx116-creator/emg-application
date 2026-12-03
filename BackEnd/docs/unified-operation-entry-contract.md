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
- `valuationBasis: "direct_amount"` with `amount > 0`. This is supported only for `movements`, because specialized engineering records need real quantity/rate data for their existing controls and contractor source measurements. The API never invents quantity, rate or dimensions.

If `valuationBasis` is omitted, the server infers `direct_amount` only when `amount` is present without quantity/rate; otherwise it expects quantity valuation.

## Optional common fields

`operationDate` defaults to the Egypt company-local business date. `currency` defaults to `EGP`; specialized records accept only `EGP`, while site movements accept the existing `EGP` and `USD` restrictions. `unit`, `supplierId`, `contractorId`, `counterpartyType`, `accountCategory`, `details`, `reference`, `notes`, and `expenseCategory` are optional.

At most one of `supplierId` and `contractorId` may be supplied. If either is supplied, it must reference an active canonical supplier or contractor. A missing counterparty creates a no-counterparty record; no artificial party is created.

`unit` is validated, scoped to the project, and matched case/whitespace-insensitively against the project’s existing unit history. A new custom name is retained as supplied; it is never converted into another unit.

## Section-specific fields

### Site movements (`movements`)

Optional: `movementType` (defaults to `مصروفات`), `workCategory`, `expenseCategory`, `initialSettlement`.

`initialSettlement` uses the existing site-movement settlement contract and is allowed only for a site movement. It preserves custody, currency, duplicate-reference, authorization and contractor/supplier settlement rules. Attachments are uploaded after creation using `POST /api/attachments/site-movement/{entityId}`.

### Excavation (`excavation`)

Optional: `calculationMethod`, `length`, `width`, `depth`, `soilType`.

The default method is `كمية مباشرة`, which needs quantity and unit price. `مساحة` requires positive length and width. `حجم` requires positive length, width and depth. Dimensions are not fabricated for direct-quantity work. Attachments use `POST /api/attachments/excavation/{entityId}`.

### Concrete (`concrete`)

Quantity and unit price are required. Optional classifications include `concreteType`, `elementType`, `mixGrade` and `deliveryNoteNumber`; `concreteType` keeps the existing default when omitted. Attachments use `POST /api/attachments/concrete/{entityId}`.

### Steel (`steel`)

Quantity and unit price are required. Optional fields include `operationType`, `steelType`, `barDiameter`, `grade` and `deliveryNoteNumber`; `operationType` keeps the existing `توريد حديد` default when omitted. Attachments use `POST /api/attachments/steel/{entityId}`.

### Finishing (`finishing`)

Quantity and unit price are required. `workType` is derived from the explicitly selected enabled section. Optional fields are `areaName` and `accountCategory`. Attachments use `POST /api/attachments/finishing/{entityId}`.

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
