# Project execution monitoring contract

This module is an authenticated, project-scoped operational read/write surface. It never reads or writes accounting, custody, funding, works, balances, or liabilities. Published updates are visible immediately to the permitted project scope; there is no managerial approval state. The owner portal is intentionally not part of this module.

## Permissions

`execution-monitoring.view`, `execution-monitoring.updates-create`, `execution-monitoring.updates-edit-own`, `execution-monitoring.updates-manage`, `execution-monitoring.progress-record`, `execution-monitoring.weights-manage`, `execution-monitoring.cameras-view`, and `execution-monitoring.cameras-manage` are independent canonical permissions. Completion-bearing update creation additionally requires `execution-monitoring.progress-record`. Engineer grants always require an active project assignment, even when a global grant exists. Administrators retain the existing canonical-admin behavior.

## Routes

All routes require the existing authenticated session and CSRF rules.

| Method | Route | Permission | Semantics |
|---|---|---|---|
| GET | `/api/projects/{projectId}/execution/summary` | `execution-monitoring.view` | Sections, versioned weights, confirmed contribution, coverage, and complete/incomplete/unconfigured state. |
| POST | `/api/projects/{projectId}/execution/sections/initialize` | `execution-monitoring.weights-manage` | Explicitly reconciles active project work categories and known catalog categories; the same reconciliation also runs after project/category mutations. GET requests never initialize or version configuration. |
| GET | `/api/projects/{projectId}/execution/updates?page=1&pageSize=25` | `execution-monitoring.view` | Hidden updates are omitted; page size is capped at 100. |
| GET | `/api/projects/{projectId}/execution/history?sectionId=` | `execution-monitoring.view` | Immutable progress events, including correction reason and calculation snapshot. |
| POST | `/api/projects/{projectId}/execution/updates` | `execution-monitoring.updates-create` | Creates an immediately published update. Meaningful content is required. A percentage requires a section. |
| PUT | `/api/projects/{projectId}/execution/updates/{updateId}` | `execution-monitoring.updates-edit-own` | Edits own updates with an optimistic concurrency version. Management may edit any project update. Numerical progress is not changed by editing content. |
| POST | `/api/projects/{projectId}/execution/updates/{updateId}/hide` | `execution-monitoring.updates-manage` | Hides content with a required reason and concurrency version. Recorded progress remains unchanged. |
| POST | `/api/projects/{projectId}/execution/progress/{sectionId}` | `execution-monitoring.progress-record` | Records 0–100 progress. Downward changes require `IsCorrection=true` and a reason. |
| PUT | `/api/projects/{projectId}/execution/weights` | `execution-monitoring.weights-manage` | Creates a new immutable weight version. Raw weights are normalized to 100. |
| GET | `/api/projects/{projectId}/execution/cameras` | `execution-monitoring.cameras-view` or `execution-monitoring.cameras-manage` | View grants return active links; management grants also return disabled configurations. |
| POST | `/api/projects/{projectId}/execution/cameras` | `execution-monitoring.cameras-manage` | Adds an HTTPS link without embedded credentials. |
| PUT | `/api/projects/{projectId}/execution/cameras/{cameraId}` | `execution-monitoring.cameras-manage` | Edits or disables a camera. |
| GET | `/api/execution-updates/{updateId}/media` | `execution-monitoring.view` | Lists private image attachments for the update. |
| POST | `/api/execution-updates/{updateId}/media` | `execution-monitoring.updates-create` | Adds one validated image; ten images per update is the initial limit. |
| GET | `/api/execution-updates/{updateId}/media/{attachmentId}/download` | `execution-monitoring.view` | Protected download; no filesystem path or permanent public URL is returned. |

## Weight behavior

Known structural sections use raw defaults Concrete 50, Steel 40, and Excavation 10. Known finishing sections use Flooring 25, Electrical 20, Plumbing 20, Plastering 20, and Gypsum 15. The general site-expense section is not physically weighted. Unknown custom sections receive raw weight 15. Only enabled sections with a positive raw weight participate. Weights are normalized proportionally; a project with no known execution sections is `unconfigured` and no sections are invented.

Overall progress is `SUM(normalized weight × completion / 100)`. A project is `incomplete` until every positively weighted enabled section has a progress event. An explicit 0% event is different from an absent event. Historical events retain their original section, author, date, weight version, calculated contribution, and coverage.

## Errors

Validation errors use `400` with one of `EXECUTION_UPDATE_INVALID`, `EXECUTION_PROGRESS_INVALID`, `EXECUTION_WEIGHTS_INVALID`, `EXECUTION_CAMERA_INVALID`, or `EXECUTION_MEDIA_INVALID`. Project-scope denial is `403`; missing resources are `404`; optimistic concurrency conflicts are `409` with `EXECUTION_UPDATE_CONFLICT`.

The migration is additive: `20261203221911_ProjectExecutionMonitoring`. It creates only execution-monitoring and camera tables and does not reclassify legacy projects or mutate existing financial rows.

## DTO examples

An update response includes a safe author label, stable section identity, and the optimistic version used for edits:

```json
{
  "id": 41, "projectId": 7, "sectionId": 12,
  "sectionName": "Concrete", "sectionStableKey": "work-category:12",
  "title": "صب الدور الأرضي", "description": "تم التنفيذ بالموقع",
  "externalVideoUrl": null, "completionPercentage": 72,
  "executionDate": "2026-12-04", "authorId": 19,
  "authorDisplayName": "مهندس الموقع", "concurrencyVersion": 2,
  "isPublished": true, "isHidden": false, "awaitingMedia": false,
  "attachmentIds": [88]
}
```

`POST /api/projects/7/execution/progress/12` accepts `{ "percentage": 72, "executionDate": "2026-12-04", "isCorrection": false }` and returns the recalculated summary. A stale update edit or hide request returns `409` with `{ "code": "EXECUTION_UPDATE_CONFLICT" }`.
