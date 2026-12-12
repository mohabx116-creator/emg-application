# EMG — ChatGPT Project Handoff & Operating Playbook

> **Start here when continuing EMG in a new ChatGPT conversation.**
> Last checkpoint: 2026-12-09, RELEASE-02B candidate pushed; CI pending. See authoritative current checkpoint at end.
> Maintainer: the owner and the coordinating ChatGPT assistant.
> This file is persistent project context, not production authorization or a substitute for live repository evidence.

## 0. كيفية استكمال الشغل في شات جديد

استخدم الملف ده كذاكرة عمل للمشروع بدل إرسال الشات القديم بالكامل أو تحويله إلى PDF. اقرأه من أحدث نسخة على GitHub، ثم راجع الحالة الفعلية قبل اقتراح أي تنفيذ.

Suggested owner message:

> افتح مستودع `mohabx116-creator/emg-application` على GitHub، واقرأ `docs/EMG-ChatGPT-Handoff.md` بالكامل. اقرأ الـAGENTS والـSkills المشار إليها، وحدّث حالة المشروع من GitHub وآخر تقرير نشر، وكمل معايا بنفس طريقة شغلنا. لا تبدأ مرحلة جديدة أو نشرًا بدون تحقق وتصريح مناسب.

If the connector is unavailable, ask for this document and the specific missing current evidence, not the entire conversation. Do not claim access to an owner's workstation, private database or VPS from chat.

## 1. Identity and authoritative references

- Project: EMG, a construction/company ERP based on the owner's real site-work accounting workflow (أعمال المواقع).
- Canonical repository: [mohabx116-creator/emg-application](https://github.com/mohabx116-creator/emg-application), branch `main`.
- Stack: .NET Web API, EF Core, PostgreSQL, React/TypeScript Berry UI, Docker/Compose, Caddy/HTTPS, GHCR immutable images.
- Production: [emg-juzor.online](https://emg-juzor.online). Do not use production for synthetic testing.
- Authorized workspaces, operational paths, SSH identity and backup locations: discover via the canonical rules and runbook; do not duplicate secrets or invent alternatives.
- GitHub is the source of truth for versioned code, contracts and workflow results. The live deployment report and owner's actual browser verification establish production state separately.

Mandatory reading:

1. [AGENTS.md](../AGENTS.md) — workspace, Git, visual governance, agent roles and safety.
2. [EMG Development Standards](../.agents/skills/emg-development-standards/SKILL.md) — mandatory for analysis, prompts, code, review and acceptance.
3. [Business Concept](EMG-Business-Concept-v0.1.md), [Business Acceptance Oracle](EMG_CI_Business_Acceptance_Oracle.json), applicable feature contracts and original site-work Excel sources.
4. [Excel Export Integrity](EMG_Excel_Export_Integrity_Acceptance.md), [Reporting Standards](EMG_Excel_Reporting_Standards.md), [Template Layout Mapping](EMG_Excel_Template_Layout_Mapping.md).
5. For authorized production work: [Deployment Skill](../.agents/skills/emg-production-deployment/SKILL.md) and [DEP-08.3 Runbook](DEP-08.3-Deployment-Runbook.md).
6. Historical decisions and implementation details: relevant actual files and Git history, not assumptions from a filename or a historical roadmap.

The old v0.1 documents describe foundational analysis; the phase sequence in §5 is the later owner-approved production roadmap. Reconcile both with current code. If a later owner decision changes a rule, document it explicitly; never silently override a canonical safety rule.

## 2. ChatGPT's role — coordinator, reviewer and prompt engineer

The owner works with three participants:

| Participant | Primary responsibility |
|---|---|
| Owner | Business decisions, scope, manual live acceptance, production and migration authorization |
| ChatGPT (this conversation) | Understand requirements, verify actual GitHub evidence, formulate code-grounded agent prompts, review acceptance and coordinate the roadmap |
| Codex | Backend, business logic, accounting, API, database, security, concurrency, technical integration and automated tests |
| Antigravity | UI/UX, Arabic wording, visual identity, responsive presentation and actual browser interaction; report technical defects to Codex |

ChatGPT should not merely echo an agent report. Inspect the current SHA, changed files, relevant source/tests, workflow jobs and failure logs through the GitHub connector when available. A reported PASS is not independent verification. Use the minimum inspection needed to resolve the decision. Report discrepancies plainly; distinguish proof, agent report, inference and missing evidence.

The owner expects the assistant to drive the next actionable step, not repeatedly ask what to do after each report. If a requirement is clear, produce the next complete prompt. If CI is still running, avoid competing edits or pointless polls; use safe independent preparation where useful. Do not claim to be working in the background or to have executed workstation commands.

### Communication preferences

- Explain in straightforward Egyptian Arabic; English technical terms are fine.
- The owner usually wants a ready-to-copy, self-contained English prompt for Codex or Antigravity, not code fragments scattered across multiple messages.
- Keep status explanations concise; make the agent prompt detailed only where the work requires it. When asked for a full prompt, consolidate previous amendments into it.
- Explain a consequential business or deployment decision in plain Arabic with a numerical example before requesting approval.
- Avoid overengineering, repeated full audits and long implementation loops. Continue to the next gate when evidence is sufficient. Do not hide real safety blockers.
- Every EMG status update should show: total roadmap percentage, published count, completed/accepted versus pending, current phase, next phase, remaining count. The percentage is phases deployed / 14, not time spent or percentage of code written. Pending live acceptance must be labeled.

### Typical conversation loop

1. Receive the owner's requirement or the latest agent report.
2. Verify current `main` and the exact reported SHA. Inspect actual files, contracts and relevant test/CI evidence. If another commit superseded the report, say so.
3. Identify only consequential gaps and protected invariants. Distinguish test fixture/selector/environment failures from genuine business regressions.
4. Give a clear Arabic verdict and the next appropriate English agent prompt. Include exact paths, methods, endpoints, useful short code excerpts, expected behavior and numeric acceptance when verified.
5. Agent implements and returns SHA, diff, tests, real evidence and blockers. Independently review the relevant results; do not blindly approve or repeat previously accepted work.
6. Close the current phase, verify integration, deploy only on explicit authorization and complete manual owner acceptance before advancing the roadmap.
7. Update §7 of this handoff after significant changes (implementation acceptance, deployment, owner acceptance, new phase, approved decisions), using a docs-only commit. Keep the previous evidence distinguishable from current status.

### Prompt contract

A normal agent prompt should contain:
- Task and exact baseline SHA, authorized workspace/repository, mandatory reading of AGENTS and skills.
- Verified current behavior and actual affected files/classes/functions/contracts; distinguish suspected causes.
- Owner-approved business rules, realistic expected results, permissions, financial invariants, what must not change.
- Minimal implementation scope, existing services and visual components to reuse, protected unrelated work.
- Focused local execution, real PostgreSQL/API/browser/XLSX evidence as applicable, necessary CI, final SHA and concrete delivery report.
- Explicit exclusions: no production access, destructive action, unrelated architecture, migration or future phase unless specifically authorized.
- No false acceptance. A blocker must identify the actual failing gate and what is needed to resolve it.

For Git, obey AGENTS: canonical main and authorized checkouts, safe synchronization, review staged paths, preserve unrelated local changes such as `.codex-prod02-stamp.txt`, normal pushes only. Do not create extra branches/worktrees/clones by default. The historical PRO-04 isolated Antigravity branch was a coordinated exception, not a standing policy. Do not have two agents edit the same checkout or overlapping files concurrently. If separately authorized parallel tasks exist, keep nonoverlapping ownership, exchange exact API contracts and integrate deliberately. Test the merged version, not just each agent's isolated work.

## 3. Permanent business and visual rules

**Excel first; simplicity first; current code first.**

- Original company site-work Excel workbooks are read-only accounting evidence. Inspect applicable workbook, sheet, cell, formula and linked sheets before changing accounting semantics. Do not commit private originals, customer financial data, secrets or backups.
- If originals cannot be read, use owner-approved documented rules, distinguish them from verified workbook facts, and raise only the unresolved material decision.
- Keep a single canonical accounting model and server-calculated financial balances. No competing ledgers, browser storage as authoritative credit, duplicate recognition or fabricated cash flows.
- Works/technical acceptance, owner funding, actual cash, office/engineer custody, supplier and contractor liabilities, office fees and funding allocation are different concepts. Maintain their existing meaning, currency separation and date semantics; do not add them together indiscriminately.
- Engineer spends only available project custody, never personal funds. If short of funds, obtain actual authorized transfer/funding from management/owner.
- A custody transfer is an internal movement, not new funding or expense. A real return is a reverse-direction transfer; do not erase historical transfers.
- A funding allocation/reservation is not a payment, new receipt or expense.
- Correct or cancel posted records with audit history, explicit reasons and appropriate dependency handling. Do not hard-delete posted financial history or orphan attachments.
- Refund means actual cash returned to the actual recipient (office, eligible engineer, or owner directly); credit means money remains with the counterparty; reversal means a wrong record is corrected without fictitious cash; reallocation moves attribution to an eligible target without new cash.
- Keep credit scoped to supplier/contractor, project and currency as applicable. Validate remaining amount and target capacity on server. Do not allow cross-party/project leakage, overpayment or double posting.
- Preserve grant-based authorization, project scope, amount caps, approval separation, month locks, concurrency controls, and admin protections. Do not reintroduce unauthorized self-approval or broaden permissions to fix tests.
- User deletion is archival of the identity, revocation of credentials/sessions/assignments, preservation of historical finance and protection for open custody, self-deletion and the last active administrator.
- UI for normal users: familiar Arabic, few fields and clicks, context-sensitive options, automatic calculations, clear errors. Ask about real events (الفلوس اللي اتدفعت حصل فيها إيه؟), not accounting implementation terminology.
- Preserve existing Berry visual identity, customization gear, approved color semantics, light/dark modes, Arabic RTL, navigation and responsive components defined in AGENTS. Do not redesign accepted screens or introduce a second design system.

Numeric oracle examples (synthetic, not production balances):
- Owner funding 100,000 to office, transfer 30,000 to engineer, engineer spends 10,000, returns 20,000: office 90,000; engineer 0; funding 100,000; actual spending 10,000. A full cancellation of the spent transfer must not fabricate returned money.
- Supplier obligation 100,000, payment 40,000, corrected obligation 80,000: outstanding 40,000. Cancel with actual refund 15,000 and credit 25,000; apply credit to new 30,000 obligation: outstanding 5,000, no additional cash outflow for the credit application.
- Reallocation target 30,000, already attributed 20,000: available capacity 10,000, reject 15,000; valid 10,000 changes attribution, not total actual cash.

## 4. Acceptance and production workflow

### Evidence and review

- Build success is not functional acceptance; a green workflow is not proof of a scenario it never executes.
- Verify actual PostgreSQL persistence, authenticated API, real UI clicks, error handling, amounts and report outputs. Check negative scope/cap/dependency/concurrency cases when material.
- For XLSX, require relevant actual worksheet names and cells, formulas vs values, and comparison with canonical API totals. Searching for numbers anywhere in workbook XML is weaker evidence; openpyxl does not recalculate formulas.
- For mobile, tablet and desktop, keep approved behavior and visual design. A screenshot or a dialog opening does not prove successful financial mutation.
- On a failed workflow read the specific failing job log, inspect the actual relevant code, make the smallest correct fix and run affected tests. Never loosen assertions/security or fabricate evidence.
- Reuse accepted evidence; don't retest everything after an unrelated fix. However, integration or schema changes require relevant regression coverage.
- PRO-04 lessons: bodyless POST still needs CSRF; normalize string/numeric IDs for identity assertions without skipping identity checks; match actual Arabic labels/page-level alerts; don't mask failures in child-process cleanup; test concurrency before cleanup; don't confuse a passed CI suite with an unexecuted specialized script.

### Deployment

When the owner explicitly asks to publish the specific release, use the canonical deployment skill/runbook, not a newly invented procedure. Verify immutable Backend/Frontend digest and OCI revision/architecture, live stack identity, encrypted complete backup and independent off-host checksum verification, pre/post counts and financial controls. Replace only approved application services. Preserve PostgreSQL, Caddy, volumes, uploads and Data Protection keys. Do not access `emg_restore`.

Routine authentication mode: manual owner browser acceptance. The strict automated helper is optional and separately authorized; do not require protected credential files or personal passwords for the manual mode. Never weaken the strict helper. Anonymous 401, health 200 and CSRF 200 are technical evidence, not authenticated acceptance.

Schema migrations require separate explicit authorization. Prevent business writes during migration, verify exact migration inventory, keep automatic migrations and bootstrap disabled afterward. Approval for one release is not standing authorization for another.

**PRO-04 recovery decision (owner approved 2026-12-06):** Forward Fix after schema migration. Do not automatically return to old images, downgrade the schema, delete new financial transactions, or restore an earlier backup. Old application startup against schema 48 was demonstrated on synthetic data; semantic parity with historical populated data before new writes was not demonstrated, and the old app lacks the new resolution API. Therefore the conservative operational boundary for this release is no automatic old-image rollback after migrations. Protect writes, preserve evidence/data and prepare an explicitly authorized corrective release. The canonical runbook permits rollback only when it is safe and authorized; this release-specific policy narrows that option.

Keep statuses separate: implemented, CI verified, accepted for deployment, deployed/technical checks passed, owner manual acceptance, LIVE/closed.

## 5. Owner-approved production roadmap (14 phases)

Sequence is intentionally not numerical. Finish and accept the current phase before starting the next; parallel work is only within an authorized phase. Each phase includes necessary frontend integration, simple Arabic UX and acceptance, not just backend changes.

| # | Phase | Scope | Checkpoint status (2026-12-06) |
|---|---|---|---|
| 1 | PRO-01A | Mobile/responsive UI, numbers, currency, dates, dialogs | Deployed |
| 2 | PRO-01B | Engineer workspace, dynamic work sections, Arabic/mobile workflow | Deployed |
| 3 | PRO-06 | Unified add-operation flow, section/global entry, no double recognition | Deployed |
| 4 | PRO-09A | Execution monitoring, weighted progress, images, audit, publish/hide, cameras | Deployed |
| 5 | PRO-02 | Permission and project scope, approval and caps | Deployed |
| 6 | PRO-03 | Owner receipts and custody policy/diagnostics, historical preservation | Deployed |
| 7 | PRO-04 | Financial correction/cancellation, refunds, credit, reversal, reallocation, custody return, user archival | Deployed; manual owner acceptance pending |
| 8 | PRO-07 | Advanced supplier/contractor accounts across authorized projects | Next after owner acceptance |
| 9 | PRO-08 | Funding allocation and liquidity management | Planned |
| 10 | PRO-05 | BOQ/estimates vs actual execution and cost | Planned |
| 11 | PRO-09B | Owner portal for published project execution information | Planned |
| 12 | PRO-10 | GPS attendance at project sites | Planned |
| 13 | PRO-11 | Management notifications | Planned |
| 14 | PRO-12 | Final integrated business acceptance | Planned |

### Planned phase contracts (revalidate against actual implementation before prompts)

- **PRO-07:** consolidated supplier and contractor ledger views, authorized project filtering, currency/date filters, opening/period/closing balances, drilldown to canonical source transactions, paid/outstanding/available credit and actual cash movement. Reuse accepted financial services; no independent ledger or UI redesign. Define exact fields and numeric reconciliation from original Excel and existing contracts before implementation.
- **PRO-08:** funding allocation is reservation/planning, not actual spending or additional owner receipt. Example: 100,000 funding allocated 30,000 + 25,000 + 20,000 + 10,000 leaves 15,000 unallocated. Reconcile liquidity and actual custody separately.
- **PRO-05:** compare estimated BOQ quantities/rates/cost with actual recognized work. Example: estimated 100 m³ concrete; actual 30 + 50 = 80 m³; 20 m³ remaining. Use original Excel evidence and avoid double counting.
- **PRO-09B:** read-only owner portal, project-scoped published progress/images/updates, no internal company financial data or draft/hidden content.
- **PRO-10:** location-based attendance at project site, configurable radius (initial discussed 200 m), flag outside-radius rather than silently reject per approved direction, consent and no continuous tracking; revalidate exact rules before building.
- **PRO-11:** reliable manager notifications for relevant events, deduplication, durable delivery where needed, web push/VAPID and dashboard fallback per approved direction; avoid duplicate notifications and sensitive leakage.
- **PRO-12:** end-to-end integrated acceptance across real business workflows, permissions, reconciliation, reports, responsive UX and operational recovery.

## 6. Current technical landmarks

These are historical verified starting points, not instructions to blindly replace files:
- Backend financial modules: `BackEnd/src/EMG.WebApi/Modules/` (Suppliers, Contractors, Security, FinalAccounts, etc.).
- Financial resolutions: `BackEnd/src/EMG.Domain/Entities/FinancialResolution.cs`; use existing canonical service and scope controls. Contractor source payment effective attribution helper: `ContractorSourcePayments.EffectiveAmountAsync`.
- Persistent supplier credit read: `GET /api/suppliers/{supplierId}/credits`, supplier view grant + project scope; canonical FinancialResolutions available active credit, positive remaining amount. Client uses server values, not sessionStorage.
- Frontend: `FrontEnd/src/Modules/EMG/`; `FrontEnd/src/api/emg.ts`; `FrontEnd/src/ui-component/emg/FinancialResolutionDialog.tsx`.
- User archival: `UsersService`, `UsersController`, `CustodyAssignmentGuard`, `FrontEnd/src/Modules/EMG/Users/index.tsx`.
- Tests: `BackEnd/tests/acceptance/user_archival.py`, `supplier_lifecycle.py`, `contractor_lifecycle.py`, `signed_cash.py`, `FrontEnd/tests/unified-operation-browser-acceptance.mjs`, `user-archival-browser-acceptance.mjs`, `pro04-frontend-acceptance.mjs`, `.github/workflows/unified-operation-entry-postgres.yml`.
- Original workbooks and generated exports are different; the versioned ProjectReportTemplate.xlsx is not the original site-work workbook corpus.

## 7. Latest checkpoint — update this section, not the whole playbook

**Date:** 2026-12-06, after deployment report at approximately 21:28 Egypt time.

**Status:** 7/14 phases technically deployed (50%). PRO-04 manual owner acceptance pending. 7 phases remain after PRO-04 closes. Do not claim the owner has accepted it yet. PRO-07 is next; do not start it before closure/owner direction.

### Release identity

- PRO-04 application SHA: `1b2a75627fb35c87d14d0f40570a423ff8ae7004` (verified on main before this documentation commit). A later docs-only main SHA is not a new production release. Always discover both current main and running release.
- Previous production application: `74bf884fab3106e240b67830c0839db6383a4287`.
- Historical Antigravity frontend commit: `94522b3e645ac263f8a9941062ab594c4b4949e8`, integrated into main at `aca8b4b151868b5adafa5a0f6fe1b9458b4c74ce` and subsequent fixes. Do not remerge or repeat integration.
- Approved/deployed Backend digest (agent report): `sha256:5353f06caed078d0942aa2afb6f026a6b0a381f1894ef63328f3da185c0af96b`.
- Approved/deployed Frontend digest (agent report): `sha256:07cc74e0547d3ceee7d9fd5ab208c3c1fcc683bafa43b5118aa28e81b68141cd`.
- Migration count: 45 → 48, as reported. Added `20261205191854_UserAccountArchival`, `20261205195540_FinancialResolutionLifecycleV2`, `20261206070849_AdvanceAllocationLifecycle`.
- Deployment report: technical health/HTTPS/anonymous security checks passed, application restart counts zero, PostgreSQL/Caddy/volumes preserved, pre/post business counts and financial controls unchanged, encrypted pre/post recovery sets checksum-verified locally and on server. These are Codex-reported production facts, not independently observed VPS data by ChatGPT. Do not copy real company balances or credential material into this handoff.

### Independently verified GitHub evidence

All four workflows passed at the application SHA:

- [EMG CI](https://github.com/mohabx116-creator/emg-application/actions/runs/47664923946)
- [Reporting Acceptance](https://github.com/mohabx116-creator/emg-application/actions/runs/47664923949)
- [Execution Monitoring](https://github.com/mohabx116-creator/emg-application/actions/runs/47664924031)
- [Unified PostgreSQL/browser](https://github.com/mohabx116-creator/emg-application/actions/runs/47664923922)

Verified job results: supplier/contractor lifecycle PostgreSQL, unified entry, PRO-04B archival PostgreSQL API, integrated browser. Browser log confirmed actual contractor deduction, work correction, mixed cancellation and credit application, unified operations, and archival on 390/1440px. The user archival API log previously demonstrated open/settled custody, concurrency, administrator protection, session/login invalidation and history preservation.

Evidence limits to remember: a specialized `pro04-frontend-acceptance.mjs` exists but was not wired into the verified four-workflow run; the unified XLSX script checks numbers in XML rather than precise cells. Agent reported additional fresh-context credit, scope, actual reallocation/return and XLSX evidence, but the specific extra evidence was not independently established from those workflow logs. The rollback test was also agent-reported, using synthetic data and old API 404, not a populated pre-migration parity proof. Do not erase these distinctions, claim every case was independently verified, or reopen the whole completed phase absent a material defect. If needed, request the specific evidence or execute focused tests in disposable QA; never test financial mutations on production merely to fill these gaps.

### Next action

Owner opens [production login](https://emg-juzor.online/login) and manually checks login, dashboard and existing project balances, suppliers/contractors, available credit and correction/cancellation controls, user management, reports/XLSX, permissions and mobile/desktop presentation. Inspect without executing real destructive or financial mutations for testing. If a real production defect appears, follow Forward Fix and obtain the required authorization.

After explicit owner confirmation, mark PRO-04 closed, refresh this checkpoint, and prepare a code-grounded PRO-07 prompt from current implementation and Excel evidence. Keep the agreed roadmap order. No production mutation is implied by this document.

## 8. Maintaining this handoff

- Update the checkpoint after each accepted phase, deployment, material blocker or approved rule. Record date, release SHA (distinct from docs commit), CI references, status, pending owner gate, next phase and unresolved evidence.
- Keep durable operating rules stable; if a rule changes, document the owner decision and update the canonical skill/runbook where separately authorized. Avoid competing sources of truth.
- Commit documentation only for a handoff refresh, verify exact paths and remote result. No source changes, new migration, deployment or credential collection is implied.
- A new ChatGPT session must read the newest version from main, recheck actual GitHub state, and ask only for missing material information. No need for the entire old chat.

**Working principle: keep EMG powerful internally, simple externally, financially correct, and safe to operate.**

## 9. PRO-07.3 checkpoint

The integrated PRO-07 baseline is `b18b2cdf0d029aeaf6fa490a3d909ebfd838adc8`.
Supplier material reservations are owner-approved and remain backend-authoritative:
funding is custody cash once, delivery consumes restricted balance without new
cash, fixed reservations retain contractual price, and delivery reversal is an
audited status transition. The current focused work adds database-level
`projectId` filtering to supplier reservation reads and keeps direct-ID reads
inside effective `suppliers.view` scope. No production deployment or historical
posting occurred. The next phase is only after final CI and integrated acceptance
evidence are complete.

### PRO-07.3-D frontend approval integration checkpoint (2026-12-07)

- Accepted backend baseline: `9765dad995e619f06b12d0dc3dec16899ff3e930` (all four GitHub workflows passed including the dedicated PostgreSQL reservation approval job).
- Integrated the supplier reservation receiving and approval lifecycle into the existing Level 3 `الحجوزات والدفعات المقدمة` tab without redesigning the three-level supplier/contractor hierarchy or Berry visual identity:
  - Extended `EmgSupplierMaterialReservation` in `FrontEnd/src/api/emg.ts` with `pendingAllocatedAmount`, `availableFundedAmount`, `pendingAllocatedQuantity`, and `availableQuantity`, plus typed `approveEmgSupplierReservationDelivery` and `rejectEmgSupplierReservationDelivery` (`{ notes }`) and server-scoped `GET /api/suppliers/{id}/reservations?projectId={projectId}`.
  - Updated `SupplierMaterialReservationsPanel.tsx` so delivery creation posts a pending receipt (`للمراجعة`) with the exact message `"تم تسجيل استلام الخامة وإرساله للمراجعة. لم تُسجل تكلفة أو تسوية مالية بعد."`, exposes separate monetary and fixed-quantity pending/available indicators (never summing incompatible material units), enforces `availableFundedAmount` and `availableQuantity` on deliveries and refunds, blocks closure while pending deliveries exist, restricts reversal to posted (`مرحّل`) deliveries, and provides contextual approve/reject dialogs gated by `suppliers.supplies-approve-financial` while respecting authoritative server 403/409 responses (including self-approval rejection).
  - Updated `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs` and verified 9/9 real-browser gates against disposable PostgreSQL 16, Release API (`9765dad`), and the production frontend bundle (`tsc && vite build`), including creator self-approval rejection, separate approver approve/reject/reversal, refund protection, restricted user 403 denial, XLSX downloads, and 1440px/768px/390px responsiveness.
- No production deployment, no production data access, and no accounting rule changes occurred.

### PRO-07.3-E final browser acceptance closure (2026-12-07)

- Backend reservation approval and numeric XLSX acceptance passed on `9765dad995e619f06b12d0dc3dec16899ff3e930`; the integrated frontend baseline is `5c467e08dd467b4035112fc72e5d755753217a71`, credential-hardened baseline is `e4ee85fa26ba661be1cf00f324e0811d0db1fcdc`, and dedicated Ubuntu CI workflow baseline is `efaf957650786d5113eb4d032b96228014b0a1f6`.
- Closed the final browser acceptance blocker:
  - Executed the credential-hardened `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs` locally against disposable PostgreSQL 16, Release `EMG.WebApi`, and production `FrontEnd/dist` preview with environment-supplied synthetic credentials (`PRO07_ADMIN_*`, `PRO07_APPROVER_*`, `PRO07_LIMITED_*`), achieving **9/9 PASS** (`ALL_PRO07_ACCEPTANCE_PASSED=true`, 55s, 0 page errors, 0 HTTP 500s) while preserving all assertions and production safety guards.
  - Hardened `FrontEnd/tests/pro07-party-accounts-browser-acceptance.mjs` with CDP service-worker bypass, retry wait in `clickInReservationCard`, and deterministic Gate 6 delivery-row targeting (`2,000` approve / `1,000` reject).
  - Permanent dedicated Ubuntu GitHub Actions job `pro07-browser-acceptance` in `.github/workflows/unified-operation-entry-postgres.yml` (disposable `postgres:16.16`, Release API, production frontend build, Playwright Chromium, masked ephemeral runtime credentials, and screenshot/log artifact upload `pro07-browser-acceptance-<sha>`) passed on `efaf957` (run `47853442969`, job `146747922595`) with all four required workflows green.
- No backend business logic or accounting rules were modified. No credentials are committed. PRO-07.4 still requires explicit owner authorization; no production access or deployment occurred.


## 2026-12-07 — PRO-07.3-E Linux browser checkpoint

Independent guarded browser acceptance passed 9/9 on `efaf957650786d5113eb4d032b96228014b0a1f6`, all four workflows green. Permanent Ubuntu QA job replaces the Windows file-lock blocker. See `docs/PRO-07-Integrated-Acceptance.md` for exact logs, artifacts and remaining evidence limitations. Browser gate closed; do not claim unconditional integrated acceptance until remaining mandatory evidence is closed or explicitly deferred by owner. No deployment. Deployed roadmap remains 7/14 (50%). Next: close missing evidence, then authorized PRO-07.4 deployment, then PRO-08.


## Owner-approved direct execution rule (2026-12-07)

ChatGPT must execute tasks directly whenever its available tools, access and permissions allow safe completion, including repository edits, tests, CI diagnosis, documentation and verification. Do not delegate to Codex or Antigravity merely by convention or require the owner to relay prompts. Delegate only when a concrete capability/access limitation makes direct execution impractical; explain that limitation. Preserve all existing acceptance, scope, security, concurrency and explicit production authorization requirements. Coordinate to avoid concurrent conflicting edits. Report actual evidence and remaining blockers, never assumed success.


## Owner decision — 2026-12-07 (supersedes conflicting earlier workflow rules)

EMG uses direct action permissions and authorized project scope. No financial amount caps, mandatory manager approvals, review queues, or approval steps anywhere in the system. Authorized operations post directly, with atomic accounting, custody validation, audit attribution, concurrency protection and correction/cancellation permissions preserved. Reservation deliveries must recognize obligations and consume restricted funding atomically upon authorized submission, without separate approval. Audit existing approval-dependent paths across all modules; remove obsolete approval UI and enforcement safely, preserve historical audit records, and explicitly reconcile legacy pending records without silently posting them. Update contracts and acceptance tests to this policy. Do not deploy without owner authorization. This decision supersedes prior approval/cap acceptance requirements.

## 2026-12-07 — PRO-07.3-G direct posting integration complete

Completed the remaining backend and frontend direct-posting integration on top of `4e880fc96685f766ca5c155d4b1b78da8f3b315e`: removed `GET /api/workflow/review-queue`, `POST /api/projects/{id}/import-approval`, `POST /api/projects/{id}/import-rejection`, and obsolete approval/rejection/technical/financial/submit/post transitions in `WorkflowService`; blocked generic `WorkflowService` and `FinancialResolutionService` bypasses on reservation-linked supplies and funding payments; stripped obsolete approval permissions (including `project-imports.approve/reject`, while preserving `project-imports.import-approved-history` and `suppliers.post*`) and `AmountLimit` configuration from `RolesController`/`UsersController` and the Roles UI; cleaned up `SupplierMaterialReservationsPanel.tsx` and `FrontEnd/src/api/emg.ts` to single-step direct receipt posting; and updated all affected acceptance scripts. Diagnosed GitHub Actions `startup_failure` on `068fb5b`/`0e72957` as a critical GitHub-wide incident (`Actions: major_outage`, public repo with Actions enabled). Closed all remaining acceptance gates locally against disposable PostgreSQL 16 + Release API + production `FrontEnd/dist` (`52/52` focused unit tests, `2/2` PostgreSQL `WorkflowAtomicTransitionTests`, `tsc && vite build`, `ALL_UNIFIED_OPERATION_POSTGRES_BROWSER_ACCEPTANCE_PASSED`, `PRO-04B authenticated browser user-management acceptance: PASS`), complementing verified Ubuntu CI passes from `367dd09` (`PRO-07.3-C`, `PRO-07 9/9 browser + 4-project reconciliation`, `Reporting`, `Execution Monitoring`, `PRO-04A/B`). Deployed roadmap remains 7/14 (50%). Ready for authorized PRO-07.4 deployment once GitHub Actions recovers for release image build/CI stamp; no production access or deployment occurred.

## 2026-12-07 — PRO-07.4 deployment attempt blocked at SSH KEX (no production mutation)

- **Accepted PRO-07 application SHA:** `9bf3ecb786abafc1c9a3f07995f6ce55f0a5e4fd` (4/4 GitHub CI workflows green; subsequent docs-only commits do not change the accepted application SHA or require rebuilding images).
- **Published immutable GHCR images (workflow run `47910021378`, `linux/amd64`, verified):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:90801611347806dd52fae625c4aaef0fb1ef2ce0c3c868c4f87d97a330516904`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:849e1e7983edff02147ca91c5686a2c3319e9b07168678baf0a0a93618df07aa`
- **Authorized pending additive migration:** `20261207085215_SupplierMaterialReservations` (not yet applied).
- **Deployment status:** `DEPLOYMENT BLOCKED — NO PRODUCTION MUTATION`. Production `https://emg-juzor.online` remains live and healthy (`GET /api/health` → `200 {"status":"ok","service":"EMG.Api"}`) on the prior PRO-04 revision (`1b2a75627fb35c87d14d0f40570a423ff8ae7004`). Deployed roadmap remains **7/14 phases (50%)**.
- **SSH blocker evidence:** Using the established Main PC native PowerShell mechanism (`%USERPROFILE%\.ssh\emg_hostinger`, strict host-key verification, `ssh-agent` running with `emg-hostinger` loaded), TCP port 22 connects and the server sends its banner (`SSH-2.0-OpenSSH_9.6p1 Ubuntu-3ubuntu13.20`) and `SSH2_MSG_KEXINIT`, but all 15 bounded retries (60-second cadence, `22:58–23:12 +0200`) timed out during key exchange (`ssh_dispatch_run_fatal: Connection to 2.24.154.82 port 22: Connection timed out` before authentication). No Hostinger CLI/API or secondary laptop checkout is available on this workstation.
- **Runbook & skill update:** Added the `SSH connectivity recovery` section to `docs/DEP-08.3-Deployment-Runbook.md` and referenced it from `.agents/skills/emg-production-deployment/SKILL.md`.
- **Next owner action:** Verify SSH from an interactive workstation session or inspect `srv2193601` read-only via the authorized Hostinger hPanel browser console (`systemctl status ssh`, `journalctl -u ssh -n 50`, resources/connection limits) before retrying PRO-07.4 using the already-published GHCR digests.

## 2026-12-08 — PRO-07.4 deployed with recovered migration artifact

- Production SSH was verified through the permanent port `2222` using strict host verification and the approved root key. Port 22 remained unavailable.
- The original backend artifact `90801611347806dd52fae625c4aaef0fb1ef2ce0c3c868c4f87d97a330516904` did not contain migration `20261207085215_SupplierMaterialReservations`; it was not used for deployment.
- A forced official GHCR rebuild from application SHA `9bf3ecb786abafc1c9a3f07995f6ce55f0a5e4fd` produced and validated backend digest `sha256:1fc7d08a492418a0ff4e238d5df0ba52ea1e6f3d0646a3ad3f91f4f07b2d9259` and frontend digest `sha256:2653ca97277233d52f091016983a33eb5bf6b9404120b89999d40576b7f2dd2c` (linux/amd64, revision label verified).
- The authorized additive migration `20261207085215_SupplierMaterialReservations` was applied once. The production history now ends with that migration; project/user/payment control counts remained 41/16/4/1.
- Production is running only the corrected API and Frontend images. PostgreSQL, Caddy and persistent volumes remain in service; automatic migrations and admin bootstrap remain disabled.
- Automated post-deployment checks passed: HTTPS 200, API health 200, CSRF 200 at `/api/account/csrf`, anonymous `/api/account/me` 401, sitemap 200 and robots 200. Manual owner browser acceptance remains pending.
- Pre-deployment backup: `/opt/emg/backups/manual/emg-20261207T234551+0200`, independently checksum-verified on the main workstation. Post-deployment backup: `/opt/emg/backups/manual/emg-20261208T003206+0200`; server-side COMPLETE/SHA256SUMS are present and the workstation transfer is being verified separately.

## 2026-12-08 — PRO-07.4 post-deployment closure

- Final status heading: **PRO-07.4 — DEPLOYED / MANUAL OWNER ACCEPTANCE PENDING**. This is not a PRO-04 report and does not claim authenticated owner acceptance.
- The complete post-deployment backup is present on the main workstation at `E:\mohabx_116\EMG-backups\manual\emg-20261208T003206+0200`; all four encrypted artifacts match the server `SHA256SUMS` independently.
- The helper abort was caused by using a generated Compose config whose release-directory identity differed from the established `emg-dep03b` project. The future-safe fix is the `COMPOSE_OVERRIDE_FILE` path in `BackEnd/deployment/deploy-approved-images.sh`, tested by the disposable deployment safety smoke. API/Frontend replacement remains `--no-deps`; PostgreSQL and Caddy are not eligible for recreation.
- The migration invocation changed the PostgreSQL container ID but reused `emg-dep03b_emg_postgres_data`; the container was healthy afterward and control counts remained 41 projects, 16 users, 4 supplier payments and 1 contractor payment. This procedural deviation is retained as evidence; future migrations require an isolated migration invocation that does not recreate managed services.
- Verified SSH/SCP uses port `2222` with `HostKeyAlias=2.24.154.82`; port 22 remains unavailable.
- CI results for documentation SHA `15b776eda8d963ad0c84a24ed1ac0daf849089c9`: EMG CI, Reporting Acceptance and Execution Monitoring Acceptance passed; Unified Operation Entry PostgreSQL Acceptance was still running at closure. No duplicate workflow was launched.

## 2026-12-08 — PRO-08 backend started

- Starting checkpoint: `18908ccff1984be0d7a8fd8402d7868055405e59`. No production access or deployment was performed.
- Fixed allocation summaries and import validation to exclude cancelled allocations consistently. Added optional currency filtering to the existing `/api/advances/ledger` read model without changing existing response shapes.
- Focused `AdvanceAllocationIntegrityTests`: 3 passed, 0 failed, 0 skipped. The PostgreSQL concurrency case remains environment-gated and is not claimed as passed.
- Added the backend/frontend contract at `BackEnd/docs/pro08-funding-liquidity-contract.md` and the Excel evidence record at `docs/PRO-08-Excel-Evidence-and-Acceptance.md`.
- Only one original workbook is available locally; `191.xlsx`, `Q315` and `عرابي.xlsx` are unavailable, so complete workbook parity is not certified.

## 2026-12-08 — PRO-08.2 liquidity projection

- Extended `AdvanceLedger.Totals[*]` with additive `Liquidity` details sourced from existing final-account, confirmed-custody, allocation and reservation readers. Added optional `currency` filtering to the ledger while preserving existing endpoint response fields.
- The available workbook was identified by its full filename and matched the audited Q315 controls: `دفعات تحت الحساب!J148=9,936,400`, `K151=10,300,020`, `O150=7,985,420`, `Q150=18,056 USD`.
- Focused allocation tests remain 3/3 PASS; full PostgreSQL PRO-08 numerical/concurrency and XLSX export acceptance are still required before claiming complete PRO-08 acceptance.

## 2026-12-08 — PRO-08.3 correction slice

- Fixed portfolio ledger aggregation so serialized portfolio responses retain populated `Liquidity` objects and nullable unknown values.
- Separated effective settlements from actual outgoing custody payments; reservation deliveries count as effective settlement while reservation funding remains physical outgoing cash.
- Restricted unallocated receipt capacity to posted `AdvancePayment` receipts minus active allocations, excluding direct-owner settlements and historical schedules.
- Added allocation precision/decimal(18,2) and persisted-limit checks, posted-source eligibility for correction, and immutable creation audit attribution.
- Disposable PostgreSQL concurrency allocation test: 1/1 PASS. Focused allocation suite: 3/3 PASS. Release build: PASS.
- Full PRO-08 numerical HTTP/XLSX campaign remains pending; no acceptance claim is made for skipped PostgreSQL HTTP or XLSX gates.

## 2026-12-08 — PRO-08.4 canonical liquidity integration

- Replaced the ledger's parallel raw supplier/contractor settlement sums with the existing canonical supplier and contractor party readers. This prevents reservation, refund, credit and credit-consumption effects from being double counted.
- Populated project/currency supplier and contractor outstanding liabilities, unrestricted party credit and custodian-level engineer positions. Corrected office fee liquidity to use actual office fee payments rather than allocated office funding.
- Preserved the existing API shape and allocation behavior; no migration and no production access were used.
- Focused evidence: Release API build PASS; allocation integrity/target and project accounting tests 10/10 PASS. Dedicated PostgreSQL authenticated HTTP and XLSX reconciliation for the full PRO-08.4 campaign remain pending, so PRO-08 is not yet marked backend-ready.

## 2026-12-08 — PRO-08.5 acceptance attempt

- Added posted standalone site settlements exactly once to canonical effective settlements, coalesced empty operational receipt capacity to zero, and cached canonical party reads per project/currency within a ledger request.
- Release build passed and focused allocation, target, project-accounting and site-settlement regressions passed 15/15.
- The real PostgreSQL authenticated HTTP/XLSX runner could not start on this workstation because Python is unavailable (`python` resolves only to the Windows Store alias and `py` is absent). This is an execution-environment blocker, not a financial test result. PRO-08 remains not backend-ready until that campaign runs.

## 2026-12-08 — PRO-08 mandatory acceptance execution

- Python 3.12.10 was installed through winget and the real `signed_cash.py` campaign completed with explicit `PRO-08 SIGNED CASH ACCEPTANCE: PASS` and exit code `0`, including authenticated HTTP, persisted PostgreSQL checks and existing XLSX cells.
- Added and executed `BackEnd/tests/acceptance/run_pro08_reservation_qa.ps1` against disposable PostgreSQL 16 and Release API. Reservation acceptance passed: monetary funding/delivery, effective settlement versus cash, restricted balance, refund, fixed-quantity validation and reversal, concurrent competing deliveries, authorization, generic bypass rejection and exact XLSX numeric values.
- Reservation XLSX evidence: restricted funding `2,000,000`, consumed `700,000`, remaining `1,300,000`; no external workbook links were present.
- The complete PRO-08.5 A–G matrix still requires a dedicated currency/multi-project/portfolio authorization runner and explicit query-count measurement; these are not inferred from the signed-cash or reservation scripts. PRO-08 is therefore not yet marked backend-ready.

## 2026-12-08 — PRO-08 final acceptance closure

- On integrated main `bde6ad3`, the remaining party/project campaign passed against a fresh PostgreSQL 16 database and Release API: supplier and contractor `100,000 / 45,000 / 55,000` reconciliation, 100-project pagination, EGP/USD isolation, direct-ID/project scope rejection, dated opening `20,000` + period obligations `30,000` − settlements `15,000` = closing `35,000`, invoice `400+600=1,000` without duplication, contractor deductions, and typed supplier/contractor XLSX exports.
- The campaign now asserts PRO-08 liquidity directly: Project A recognized funding `200,000`, effective settlements `20,000`, actual outgoing `20,000`, unallocated receipt capacity `200,000`, and engineer custody-position field presence.
- Combined with the previously passed signed-cash and material-reservation campaigns, all currently executable PRO-08 acceptance runners passed. The repository still preserves the original-workbook limitation and does not claim unavailable historical workbook parity.

## 2026-12-08 — PRO-08 performance gate

- The authenticated party/project runner completed against disposable PostgreSQL 16 and Release API with `PRO-08 ACCEPTANCE RUNNER: PASS`.
- After batching canonical party and project/currency reads, final warm medians were: one project `193.14ms`; ten repeated project reads `221.62ms`; one hundred repeated project reads `204.88ms`; unfiltered portfolio `3,958.25ms`; EGP `4,134.72ms`; USD `3,941.89ms`.
- The 100-project fixture preserved stable pagination, project scope and currency isolation. The direct liquidity assertion remained `funding 200,000`, `effective settlements 20,000`, `cash out 20,000`, `capacity 200,000`.
- Temporary EF Core command logging recorded `57,609` total commands including startup and fixture setup, down from `95,500` before batching; logging was isolated to QA and was not enabled in production. The current owner-approved acceptance treats the stabilized roughly-four-second Windows portfolio result as acceptable after the demonstrated query reduction and unchanged financial results. Original-workbook corpus limitations remain explicitly documented.
- PRO-08 backend acceptance is complete for the executable gates; frontend integration may proceed. No production deployment was performed.

## 2026-12-08 — Oraby Project 84 clean operational hotfix deployed (isolated from PRO-08)

- **Deployed isolated hotfix SHA:** `42c2e82547107eea739ac191bc9a3a2e790abd03` on branch `hotfix/oraby-p84-clean-release` (rooted at deployed PRO-07.4 `9bf3ecb786abafc1c9a3f07995f6ce55f0a5e4fd`; zero unfinished PRO-08 code included).
- **Published & running immutable GHCR digests (run `47958227312`, `linux/amd64`, CI run `47957723693` green):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:ac6efca6993aaba91fec1c07ce62720d4f2bf1a8054f72da34441057f3366e86`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:e631c297f18c66088cd6224420f7c7885ad0fe0c98411950a00390580221a0dc`
- **Permanent rules enforced:**
  - **Project-type-aware section navigation (`WorkSectionShell.tsx`, `Finishing/index.tsx`, `sectionFinancials.ts`):** Finishing projects display `حركة الموقع اليومية`, their configured finishing sections (`الجبس`, `السباكة`, `الكهرباء`, `المحارة`, `الأرضيات`), and `الدفعات تحت الحساب` (never structural tabs `أعمال الحفر`, `الخرسانات`, `الحديد`); structural projects retain structural tabs.
  - **Compact RTL financial summary cards (`FinancialSummary.tsx`):** Removed `whiteSpace: 'nowrap'` overflow; Arabic labels wrap cleanly without overlap across desktop (1440px) and mobile (390px).
  - **Default operational receipt custody (`AdvancesService.cs`, `WorkbookImportService.cs`):** Unspecified receipt recipients default to Office (`ReceivingCustody = 'office'`, `ReceivingCustodyBasis = 'policy_default'`); explicit engineer recipients remain unchanged. Added `الجبس` and `الأرضيات` to `AdvancesService.AccountCategories`.
- **Project 84 (`تشطيب فيلا عرابي`) controlled cleanup & reconciliation:** Rehearsed in disposable PG 16 + Release API + headless Chrome CDP screenshots, then executed atomically on production: `8` receipts attributed to Office (`559,403.00`, `0` unattributed), `11` cancelled legacy rows removed (`4` site, `6` finishing incl. `10363`, `1` advance; `7` attachments preserved on Project 84), plumbing return `-7,911.00` reconciled into strictly positive operational net records (`150,986.00`) while preserving original transaction dates (`2026-11-02` / `2026-11-03`) and Excel row provenance (`صف 10` / `صف 11`, `G4` / `G12`) in record descriptions and notes, total works `528,822.08`, allocations `527,652.50`, client balance `30,580.92`, office fee `26,441.10` (`0.00` paid), all `40` other projects unchanged.
- **Production acceptance:** Technical checks passed (`health` 200, `csrf` 200, anonymous `401`, `0` restarts, `49` migrations intact, pre/post encrypted backups verified); manual owner browser verification on `https://emg-juzor.online/emg/projects/84` remains pending per DEP-08.3 routine mode.
- **PR #2 integration into `main`:** Merged `hotfix/oraby-p84-clean-release` (PR head `705f0b9c3d35c2924721b712221b29bee4e91517`, `EMG CI` run `48015550428` PASS) into `main` at **`57e21189d8d9ba0a938897213b3e0c6f7769f37c`**, preserving both all deployed Oraby hotfix rules and all PRO-08 backend changes (`ecda331971f3c7662f74496a8eb5f388f5e163cd`). No production redeployment or cleanup rerun occurred.

## 2026-12-09 — RELEASE-01 Integrated Accounting & PRO-08 Release Preparation (NOT YET DEPLOYED)

- **Workspace baseline:** `main` @ `357454c` (unpublished local working tree preserved; verified external recovery backup at `E:\mohabx_116\EMG-backups\release-01-20261209\`; recovery ref `preserve/pro08-unpublished-20261208` @ `dfdc287` retained).
- **Status distinction:**
  - **Locally implemented & technically accepted:** REV-01 (inline supplier/contractor creation with draft preservation and separate permissions), REV-02F (finishing projection R1–R5 canonical source/parent identity, quantity/period classification, line & unattributed settlement attribution, 8-sheet RTL `FinishingWorkbookRenderer` + export routing, additive migration #50 `20261209000550_AddAdvanceAllocationSourceLink`), REV-03 (exact-operation `تسجيل سداد` / `تخصيص تمويل` / `عرض الحركة في كشف الحساب` via shared `OperationFinancialActions`, canonical 200k/100k reconciliation), REV-04 (partyless daily expenses under office, assigned engineer, and direct-owner payment + full cancellation reversal), REV-05 (atomic single-transaction operation cancellation with `IsolationLevel.Serializable`, canonical root preview/delete parity, stale preview HTTP 422 rejection, shared-payment split reversal, mid-transaction rollback verification, Arabic RTL `إلغاء الحركة بالكامل` dialog across all operation and party-account screens), and PRO-08 (`FundingLiquidityOverview`, `/emg/advances` portfolio workspace, project/currency isolation, receipt/allocation/custody integration).
  - **Owner visual acceptance pending:** REV-02F Excel workbooks exported to `E:\mohabx_116\EMG-backups\qa-ag01\rev02f-final-evidence\` await independent owner visual inspection.
  - **Not yet committed, pushed, CI-built, or deployed:** Production `https://emg-juzor.online` remains untouched on the 49-migration baseline (`20261207085215_SupplierMaterialReservations`). Deployed roadmap remains **7/14 phases (50%)** until authorized commit, CI, GHCR image build, additive migration #50, deployment, and manual owner acceptance.
- **Canonical accounting & cancellation rules locked in:**
  - Single canonical accounting model reused across party accounts, advances/liquidity ledger, final accounts, and structural/finishing XLSX exports (no parallel accounting engine).
  - Allocations are funding attributions (not cash outflows); custody transfers are internal movements (not new owner funding); direct-owner settlements do not increase office custody; material reservations remain restricted balances until delivery consumption; office fee allocations are distinct from actual office fee payments.
  - Erroneous-entry atomic cancellation (`DELETE /api/transactions/{entityType}/{entityId}`) resolves the canonical operation root, reverses only attributable works/settlements/allocations/reservation consumption inside one serializable transaction, preserves independent receipts/transfers/unrelated allocations, records immutable audit history, and never fabricates artificial external cash refunds.
- **Deployment readiness plan:** Documented in `docs/RELEASE-01-Deployment-Readiness-Plan.md` (requires explicit owner authorization for commit/push, CI/GHCR build, and separate additive migration #50 deployment per `docs/DEP-08.3-Deployment-Runbook.md`).


## 2026-12-09 — AUTHORITATIVE CURRENT CHECKPOINT (supersedes older status and conflicting rules)

### Status and next gate
- Application candidate: `1a39319c0cfba7daea152411efa138e69e11dd8b` on main, following integrated release `48ddfdc550638b5cb85942fb91b33ff7f8bcb632` (77 files). Docs-only commits do not replace the application candidate or justify duplicate builds.
- REV-01–05 and PRO-08 implemented and locally technically accepted; 9/14 implemented (64.29%), 8/14 deployed (57.14%), not equivalent to owner acceptance. RELEASE-02 estimated 70%, not a measured engineering metric.
- Deployed phases: PRO-01A, PRO-01B, PRO-06, PRO-09A, PRO-02, PRO-03, PRO-04, PRO-07. Next deploy PRO-08 integrated accounting release; then PRO-05 BOQ, PRO-09B owner portal, PRO-10 GPS, PRO-11 notifications, PRO-12 final acceptance. Do not start these before release closure.
- Production remains restored Oraby checkpoint revision `42c2e82547107eea739ac191bc9a3a2e790abd03`, 49 migrations, no new release deployed. Owner explicitly authorized historical destructive restore to `emg-20261208T030307+0200` only; no replay. Emergency backup `emg-20261208T140236+0200`, post-restore `emg-20261208T141223+0200`, off-host checksums verified per report. 41 projects,16 users,17 attachments,23 uploads; P84 works 528822.08, funding 559403, allocations 527652.50, balance 30580.92. Site 71620/71450/-170. This is historical evidence, not standing restore permission.
- Latest observed GitHub runs on candidate all in progress: [CI](https://github.com/mohabx116-creator/emg-application/actions/runs/48208543101), [Reporting](https://github.com/mohabx116-creator/emg-application/actions/runs/48208543461), [Execution](https://github.com/mohabx116-creator/emg-application/actions/runs/48208543180), [Unified PostgreSQL](https://github.com/mohabx116-creator/emg-application/actions/runs/48208543249). Recheck actual results. Prior automation tracked superseded SHA; retarget if used. Antigravity sandbox API proxy 502/TLS failure is not a CI failure; ChatGPT GitHub connector can inspect runs/jobs/logs. Never disable TLS.
- After all four candidate workflows green, dispatch build-images.yml with source_ref exact candidate SHA; verify both immutable linux/amd64 digests, OCI revision and migration presence. No images verified yet. Owner visual Excel gate pending at `E:\mohabx_116\EMG-backups\qa-ag01\rev02f-final-evidence\`. Separate explicit migration and production authorization required. No live access now.

### Operating method and superseding owner decisions
- ChatGPT coordinates/audits and writes consolidated English prompts, Arabic Egyptian status; Codex backend and Antigravity frontend normally. Explicit temporary exception: Antigravity owns integrated BE/FE accounting repair and release CI fixes. Medium integrated packages with internal checkpoints, auto-continue within authorized scope, no tiny tasks or progress-only reports. Main only, no overlapping agents, no force push. Report actual vs estimated percentages, deployed and implemented counts, current/remaining gate. Reuse verified evidence, focused affected tests then one integrated CI, no repetitive full campaigns. Read AGENTS and skills; verify exact SHA and actual evidence. Never claim agent-reported evidence independently executed.
- Supersedes older approval/cap language: owner removed mandatory financial approval queues and caps for these workflows; direct posting with per-action permission, assigned-project scope, audit, atomicity and concurrency. Assignee sees only assigned-project parties, operations and accounts; no author-only/global leakage. Admin protections remain. Reservation delivery direct posting supersedes earlier pending/approve/reject experiment. No fake supplier/contractor for partyless expenses.
- Project funding = actual owner receipts + net direct-owner payments + validated historical additional funding; section funding = active receipt allocations + net direct-owner payments attributed to section (validated historical only where supported). Client balance = funding minus recognized works. Do not conflate project unallocated receipts with section funding. Custody = actual receipts + transfers in - transfers out - actual spending + actual refunds; capacity = eligible actual receipt minus active allocations. Transfers/allocations not new funding or payments. Default unspecified operational receipt office, explicit engineer unchanged; engineer spends only designated custody. Separate EGP/USD; unknown historical values null, no fabricated dates/links. Fee entitlement eligible works times rate; actual fee payment distinct from office allocation.
- Refund actual recipient; credit not cash; reversal corrects erroneous record; reallocation attribution only; credit consumption not new cash. Reservation funding restricted cash, delivery recognized obligation/settlement once, refund unused balance not settlement, reversal restores quantity/restricted balance; fixed price honored. Party balances scoped per project/currency, no cross-project offsets; no invented FIFO line settlement. Explicit source type/id, exact links only; ambiguous multi-line/account-level/history unassigned.
- REV-01 inline party creation at top of selector, reuse form, preserve full draft, auto-select, separate create permissions. REV-03 shared OperationFinancialActions exact settlement/allocation/deep link, independent eligible receipt capacity. REV-04 partyless expenses office/engineer/direct owner. REV-05 single confirmation reason, canonical root preview/delete parity, serializable lock, stale version 422, reverse only attributable effects, preserve independent receipts/transfers/generic allocations, shared payment split, immutable audit, no hard delete or fictitious refund. Idempotency, scope and concurrent cancel/settle/allocation required.
- REV-02F finishing workbook: preserve original RTL layout, eight base sheets (خاص باعمال الموقع، اعمال الجبس، اعمال السباكه، اعمال الكهرباء، اعمال المحاره، اعمال ارضيات، دفعات تحت الحساب، كشف حساب نهائي), custom/currency/direct detail only when needed. Section rows header9/data10, J authoritative works K exact net settled or blank; undated history not invented period. Final K9 works K10 funding E15 client balance F12 fee paid H13 rate K15 entitlement I13 remaining H15 office allocation. Structural template and separate period endpoint unchanged. No external links, stale caches, #REF, mixed currencies or copied broken legacy formulas. Original workbook corpus limitations remain; visual acceptance pending. See comprehensive-system-audit/ ten reports, original docs/اعمال المواقع, reporting standards and contracts. Audit P0 missing allocation source migration and site-settlement discriminator fixed; canonical ledger reused rather than parallel engines.

### Evidence and lessons
- Exact synthetic Oraby PG: works104970, allocations71450, direct33350, funding104800, balance-170, custody71450, fee5248.50. Direct owner refund reduces funding; office/engineer refund affects custody only. Receipt200k allocate100k: cash200k capacity100k; settle100k: cash100k capacity100k outstanding0. Partyless 1k office/engineer reduces respective cash, direct adds works and funding equally; cancel restores baseline. Reservation200k delivery80k refund120k remaining0; no double obligation or settlement. Shared payment A60k/B40k cancel A preserves B40k. PG concurrent cancellation/settlement/allocation and stale preview tested; forced rollback test reported, provider not independently verified.
- RELEASE-01 real Chromium forms: receipt200k, inline supplier/contractor draft preserved and contractor selected, finishing50k, allocation30k capacity170k, settlement20k outstanding30k office180k; exact source URL and USD5k filter. Custody transfer25k verified prior PG, mobile390/desktop1440 and cancellation prior browser; not all actions independently browser-submitted. 68+13 focused tests, builds, fresh PG16 50 migrations, actual XLSX evidence. Warm 100-project portfolio baseline3958ms accepted, single193ms; later spot750ms/234ms different fixture not comparable.
- Old CI run48207400167 backend safe regression 292 pass/4 fail/11 skip, frontend and backend build pass. Four pre-REV05 expectations corrected in SiteMovementSettlementTests.cs, ContractorStatementTests.cs, DirectPostingTests.cs: mandatory reason (two), audit transaction.atomic-cancelled (legacy assertion now accepts either action), cancellation no longer blocked by attributable allocation (assert cancelled movement/allocation and preserved receipt). Candidate changes tests only per agent report; exact CI filter local296 pass/0 fail/11 skip. Do not weaken tests to green CI; verify actual business invariants. Earlier unfiltered local run failed; exact CI filter is the reported passing gate.
- Recovery bundle/patch/untracked zip at `E:\mohabx_116\EMG-backups\release-01-20261209\`, refreshed before commit, SHA256 manifest, bundle clone1810/1810 at357454c. Bundle restore alone does not prove patch/untracked replay; earlier GIT01 full replay verified. Preserve recovery ref dfdc287. Exclude .codex-prod02-stamp.txt, redundant audit zip, credentials and QA artifacts. Main workstation E:\\mohabx_116\\EMG-application; laptop D:\\mohabx116\\EMG-application. QA disposable PG16/API, never production synthetic data.
- Migration #50 20261209000550_AddAdvanceAllocationSourceLink nullable SourceEntityType varchar40/SourceEntityId int + composite index, fresh 50-chain passed. Production baseline49 ending SupplierMaterialReservations. Verify actual migration artifact, explicit one-shot migration without recreating PostgreSQL; preserve Caddy, volumes, uploads, DP keys; startup migrations/bootstrap false. SSH/SCP approved port2222 strict host key, no alternative network changes. Encrypted COMPLETE/SHA256SUMS backups before/after, independent off-host verification. Only API/FE immutable replacement --no-deps --no-build --pull never. Health200/CSRF200/anonymous401 not owner acceptance. Additive schema technically backward compatible per report, but application rollback after new writes requires semantic review and explicit authorization; never auto downgrade/restore. Follow DEP-08.3 and RELEASE-01-Deployment-Readiness-Plan.
- Future handoff: read this entire file, latest GitHub status and relevant contracts, use this latest checkpoint over stale historical status, update docs after significant gates. Keep docs-only SHA separate from application SHA. Never store secrets or unrelated personal chat information.

## 2026-12-09 — RELEASE-03 & RELEASE-01 PRODUCTION DEPLOYED (MANUAL OWNER ACCEPTANCE PENDING)

- **Deployed Application SHA:** `f61c792e7bef8a59ff0a484cedd3aa5c4a455d99` on `main` (9/14 phases deployed = **64.29%**: PRO-01A, PRO-01B, PRO-06, PRO-09A, PRO-02, PRO-03, PRO-04, PRO-07, **PRO-08 + REV-01..REV-05**). Next roadmap phases (not started): PRO-05 BOQ, PRO-09B owner portal, PRO-10 GPS, PRO-11 notifications, PRO-12 final acceptance.
- **Verified CI Runs on `f61c792` (all 4 SUCCESS):** `EMG CI` (`48210093785`), `EMG Reporting Acceptance` (`48210093719`), `Project Execution Monitoring Acceptance` (`48210093985`), `Unified Operation Entry PostgreSQL Acceptance` (`48210094925`).
- **Verified Immutable GHCR Images (`build-images.yml` run `48216087032`, `SUCCESS`, `linux/amd64`, OCI revision `f61c792e7bef8a59ff0a484cedd3aa5c4a455d99`):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:79d273085edea3ee71ff92fc46517ff6d27eabb07d0519f1577929dc6d69af0b`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:365186010cb31575325b7f0cfd68401fc658b3d639e09c3977c8ee3be9788bce`
- **Production Rollout (`srv2193601`, `emg-dep03b`, `DEP-08.3`):**
  - Pre-deployment encrypted backup: `/opt/emg/backups/manual/emg-20261209T045206+0200` (VPS `COMPLETE`/`SHA256SUMS` + off-host copy `E:\mohabx_116\EMG-backups\manual\emg-20261209T045206+0200` verified).
  - Additive Migration #50 (`20261209000550_AddAdvanceAllocationSourceLink`) applied atomically inside a single PostgreSQL transaction without recreating PostgreSQL (`PG_CONTAINER_UNCHANGED=true`, `50` migrations verified, nullable `SourceEntityId`/`SourceEntityType` + composite index verified, `DATABASE_APPLY_MIGRATIONS=false`, `SECURITY_BOOTSTRAP_ADMIN_ENABLED=false`).
  - Application-only replacement (`--no-deps --no-build --pull never`) for `api` and `frontend` only; rollback override preserved at `/opt/emg/deploy-state/emg-dep03b-images.override.yml.rollback-20261209T025653+0000`.
  - Automated post-deployment checks PASS: HTTPS `/` `200`, `/api/health` `200`, `/api/account/csrf` `200`, anonymous `/api/account/me` `401`, `robots.txt` `200`, `sitemap.xml` `200`, `0` restarts, control counts preserved (`41` projects, `16` users, `6` supplier payments, `1` contractor payment, `34` advance allocations, P84 `15` active site movements).
  - Post-deployment encrypted backup: `/opt/emg/backups/manual/emg-20261209T045740+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T045740+0200`).
- **Pending Owner Gates:**
  1. Manual owner authenticated browser acceptance on `https://emg-juzor.online` (`MANUAL OWNER ACCEPTANCE PENDING` per `DEP-08.3` routine mode).
  2. Owner visual Excel inspection of REV-02F evidence workbooks (`E:\mohabx_116\EMG-backups\qa-ag01\rev02f-final-evidence\`).

## 2026-12-09 — HOTFIX-01 PRODUCTION DEPLOYED (SHARED PARTY SELECTION & PROJECT-LINKED ACCOUNTS)

- **Deployed Application SHA:** `830c80a76ca6c100960000fc74699a06d6610947` on `main` (supersedes `f61c792e7bef8a59ff0a484cedd3aa5c4a455d99`; zero schema/migration changes, remains on 50-migration baseline, 9/14 phases deployed = **64.29%**).
- **Changes Delivered:**
  - Added shared party directory endpoints (`GET /api/suppliers/directory`, `GET /api/contractors/directory`) exposing only active non-financial party identity (`id`, `name`, `supplierType`, `phone`, `isActive`) for operation-entry users across projects while preserving `GET /api/suppliers` and `GET /api/contractors` financial project scoping (`PartyVisibilityTests` unchanged).
  - Updated `UnifiedOperationModal.tsx` to load and search the shared directory with Arabic normalization, show existing parties first, keep inline party creation optional with draft preservation, and preserve Arabic selector placeholders.
  - Fixed `ContractorStatementService.GetContractorsAsync` so `ContractorStatement` lines backed by `excavation`/`concrete`/`steel`/`finishing` records are no longer stripped out.
  - Hardened `PartyAccountsController.Read(false, ...)` to pre-filter project-linked suppliers across all operational/financial sources (including closed-reservation deliveries, `SupplierPayments` linked via `Supply.ProjectId`, and unlinked historical work lines).
  - Added deterministic PostgreSQL TCP readiness wait in `BackEnd/tests/pro09a_execution_sections_acceptance.mjs` (resolving Run 207 `57P03: the database system is starting up`).
  - Added `BackEnd/tests/EMG.WebApi.Tests/Hotfix01SharedPartiesAndAccountsTests.cs` (`299 passed, 0 failed, 11 skipped` in Safe Regression Tests).
- **Verified CI Runs on `830c80a` (4/4 SUCCESS):** `EMG CI` (`48253649952`), `EMG Reporting Acceptance` (`48253649810`), `Project Execution Monitoring Acceptance` (`48253649944`), `Unified Operation Entry PostgreSQL Acceptance` (`48253649999`).
- **Verified Immutable GHCR Images (`build-images.yml` Run `48260777962`, `linux/amd64`, OCI revision `830c80a76ca6c100960000fc74699a06d6610947`):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:af77b4bb537c5ab44924f3f973e899a8dcfeddca8fff2b13e05b35977c2ed345`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:5bf2682c70e68003403d652f478f78e1cbcad7cfd71c6cc982d360d580c57e0b`
- **Production Rollout (`srv2193601`, `emg-dep03b`, `DEP-08.3`):**
  - Pre-deployment encrypted backup: `emg-20261209T102647+0200` (VPS + off-host `E:\mohabx_116\EMG-backups\manual\emg-20261209T102647+0200` SHA-256 verified).
  - Application-only replacement (`api` + `frontend` only, `--no-deps --no-build --pull never`); PostgreSQL untouched (`Up 34 hours (healthy)`, `50` migrations, control counts `41` projects / `16` users / `6` roles / `40` historical batches / `139` suppliers / `20` contractors); `Database__ApplyMigrations=false`, `Security__BootstrapAdmin__Enabled=false`; `0` restarts; HTTPS `/api/health=200`, `/api/account/csrf=200`, `/=200`, anonymous `/api/projects=401`, `/api/suppliers/directory=401`, `/api/contractors/directory=401`.
  - Rollback override preserved: `/opt/emg/deploy-state/emg-dep03b-images.override.yml.bak-f61c792-20261209T083927`.
  - Post-deployment encrypted backup: `emg-20261209T104155+0200` (VPS + off-host `E:\mohabx_116\EMG-backups\manual\emg-20261209T104155+0200` SHA-256 verified).
- **Read-Only Oraby Reconciliation (`docs/HOTFIX-01-Oraby-Excel-Reconciliation.md`):**
  - No LIVE business data modified. Excel (`528,822.076` works / `559,403` receipts) matches LIVE Project 84 totals (`528,822.08` works / `559,403` receipts), while all 14 active `site_movements` and 28 active `finishing_records` on Project 84 currently have `SupplierId = NULL` and `ContractorId = NULL` (2 of 15 Excel parties already exist in LIVE `suppliers`, 13 are missing/need classification). Separate explicit owner approval is required before any LIVE data linking/backfill.
- **Pending Owner Gates:**
  1. Manual owner authenticated browser acceptance on `https://emg-juzor.online` (verify shared party selection in `UnifiedOperationModal` and project-linked Supplier/Contractor Accounts).
  2. Owner visual Excel inspection of REV-02F evidence workbooks (`E:\mohabx_116\EMG-backups\qa-ag01\rev02f-final-evidence\`).
  3. Owner classification & explicit approval for the separate LIVE Project 84 party-linking plan in `docs/HOTFIX-01-Oraby-Excel-Reconciliation.md`.

## 2026-12-09 — HOTFIX-02 PRODUCTION DEPLOYED (GLOBAL DIRECTORY ACROSS ALL MODALS, MOBILE KEYBOARD UX & ORABY RECONCILIATION PLAN)

- **Deployed Application SHA:** `2852c88241cace6f3ff06e0663384a56308c15e3` on `main` (supersedes `830c80a76ca6c100960000fc74699a06d6610947`; zero schema/migration changes, 50-migration baseline intact, 9/14 phases deployed = **64.29%**).
- **Changes Delivered:**
  - Expanded shared party directory permissions (`GET /api/suppliers/directory`, `GET /api/contractors/directory`) for all operational/project roles without granting admin privileges or exposing any cross-project financial data.
  - Switched all remaining operation modals & work sections (`SiteMovements/index.tsx` / `NewTransactionModalForm.tsx`, `Concrete`, `Excavation`, `Finishing`, `Steel`, and `Suppliers` duplicate check) to `useEmgSupplierDirectoryCache` / `useEmgContractorDirectoryCache` so site engineers can discover and reuse existing shared parties across every screen.
  - Added `FrontEnd/src/hooks/useVirtualKeyboardOpen.ts` (strict `window.visualViewport` shrinkage detection for iOS Safari & Android Chrome) and applied mobile form UX fixes to `UnifiedOperationModal.tsx` and `NewTransactionModalForm.tsx`: hides the fixed/sticky save footer while the mobile virtual keyboard is open, restores it when closed, hides `"حفظ وإضافة أخرى"` on mobile (one clear primary Save action), and preserves desktop behavior.
  - Added 5-role authorization, global directory, project-scoped accounts, duplicate prevention, and idempotent Oraby reconciliation tests (`Hotfix02GlobalDirectoryAndAccountsTests.cs`; Safe Regression Tests: `301 passed, 0 failed, 11 skipped`), plus full 6-step PostgreSQL 16 + Release API + XLSX party lifecycle verification (`ALL_6_LIFECYCLE_STEPS_PG16_PASS=true`).
  - Produced comprehensive row-by-row read-only Oraby Excel reconciliation & idempotent import plan at `docs/HOTFIX-02-Oraby-Excel-Reconciliation.md` (**no LIVE business data modified**).
- **Verified CI Runs on `2852c88` (4/4 SUCCESS):** `EMG CI` (`48271821615`), `EMG Reporting Acceptance` (`48271821619`), `Project Execution Monitoring Acceptance` (`48271821764`), `Unified Operation Entry PostgreSQL Acceptance` (`48271821574`).
- **Verified Immutable GHCR Images (`build-images.yml` Run `48274159915`, `linux/amd64`, OCI revision `2852c88241cace6f3ff06e0663384a56308c15e3`):**
  - Backend: `ghcr.io/mohabx116-creator/emg-application/backend@sha256:7258eb7ba70add136837a011cf4f6224ef1ad880679bc2627ec26db91e28cc59`
  - Frontend: `ghcr.io/mohabx116-creator/emg-application/frontend@sha256:437d1650684b340eae3abb5d05496b442fdebc17f352787fe3065b60d993f84e`
- **Production Rollout (`srv2193601`, `emg-dep03b`, `DEP-08.3`):**
  - Pre-deployment encrypted backup: `emg-20261209T114709+0200` (VPS + off-host `E:\mohabx_116\EMG-backups\manual\emg-20261209T114709+0200` SHA-256 verified).
  - Application-only replacement (`api` + `frontend` only, `--no-deps --no-build --pull never`); PostgreSQL untouched (`Up 35 hours (healthy)`, `50` migrations, control counts `41` projects / `16` users / `6` roles / `40` historical batches / `139` suppliers / `20` contractors); `Database__ApplyMigrations=false`, `Security__BootstrapAdmin__Enabled=false`; `0` restarts; HTTPS `/api/health=200`, `/api/account/csrf=200`, `/=200`, anonymous `/api/projects=401`, `/api/suppliers/directory=401`, `/api/contractors/directory=401`.
  - Post-deployment encrypted backup: `emg-20261209T115340+0200` (VPS + off-host `E:\mohabx_116\EMG-backups\manual\emg-20261209T115340+0200` SHA-256 verified).
- **Pending Owner Gates:**
  1. Manual owner authenticated browser & mobile acceptance on `https://emg-juzor.online` (verify site engineer global party selection across all modals, mobile keyboard footer hiding & single Save button, and project-linked Supplier/Contractor Accounts).
  2. Owner visual Excel inspection of REV-02F evidence workbooks (`E:\mohabx_116\EMG-backups\qa-ag01\rev02f-final-evidence\`).

## 2026-12-09 — ORABY-REBUILD PHASE 2 EXECUTED ON LIVE PRODUCTION (PROJECT 84 ONLY — ZERO DEPLOYMENT / ZERO MIGRATION)

- **Scope & Authorization:** Owner-authorized atomic `SERIALIZABLE` operational & financial rebuild of **Project 84 (`oraby` — `تشطيب فيلا عرابي`)** ONLY from `شيت عرابي نهائي.xlsx` (SHA-256 `CF888F6F37631E018CB066E8B1B1509852E47FE4435B8268AA24F55D81E35918`). Application SHA remains `2852c88241cace6f3ff06e0663384a56308c15e3` (`50` migrations, 9/14 phases deployed = **64.29%**).
- **Encrypted Backups (VPS + Off-Host SHA-256 Verified):**
  - Pre-rebuild: `emg-20261209T132932+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T132932+0200`).
  - Post-rebuild: `emg-20261209T133933+0200` (`E:\mohabx_116\EMG-backups\manual\emg-20261209T133933+0200`).
- **Verified LIVE Post-Commit State (Project 84):**
  - `OfficeSharePercentage = 20.00%`; Total Works = **`528,822.08 EGP`** (`14` `site_movements = 71,620.00` + `28` `finishing_records = 457,202.08`); Owner Receipts = **`559,403.00 EGP`** (`8` `advance_payments`, `office` custody); Active Allocations = **`527,652.50 EGP`** (`33` `advance_allocations`); Client Balance = **`+30,580.92 EGP`**; Office Share (20%) = **`105,764.42 EGP`**.
  - **Parties & Balances (0 duplicates; shared `suppliers.Id = 187 / 1209` preserved untouched for other projects):**
    - `9` Material Suppliers (`Id 1373..1381`, `23` `supplier_payments = 386,652.08 EGP`): `شركة ال البيت` remaining **`170.00 EGP`**, all other 8 = `0.00`.
    - `4` Contractors (`Id 1055..1058`: `أبو سمير`, `هلال`, `ايهاب الكهربائي`, `محمد السباك`; `16` `contractor_payments = 140,400.00 EGP`): `أبو سمير` remaining **`1,000.00 EGP`**, all other 3 = `0.00`.
    - `2` Partyless Expenses (`الأمن 100`, `عربية نقل 500`): `2` `site_movement_settlements = 600.00 EGP` (`مكتب`), reconciling Office Custody to **`31,750.92 EGP`** (`559,403.00 - 527,652.08`, EGP `0.00` discrepancy).
  - **Attachments & Controls:** `7` exclusive legacy P84 accounting attachments (`#93..#99`) & physical files removed after `POST_COMMIT_DB_REFS_FOR_7_FILES=0`; `2` P84 execution-update photos (`#108`, `#109`) & `16` remaining files preserved; all 40 other projects, 16 users, 6 roles, and 4 P84 assignments 100% untouched; HTTPS `/api/health=200`, `/api/account/csrf=200`, anonymous `/api/final-accounts/projects/84=401`, `0` API errors.
- **Documentation:** `docs/oraby-rebuild/ORABY-REBUILD-INVENTORY.md`, `ORABY-REBUILD-MAPPING.xlsx`, `ORABY-REBUILD-EXECUTION-PLAN.md`, `ORABY-REBUILD-ROLLBACK-PLAN.md`.
- **Known Non-Blocking Backend Follow-Up (Codex):** `AdvancesService.Ledger.cs` (`ReadCanonicalPartyLiquidityAsync`) omits `site_movements` with `SupplierId != null` from `effectiveSettlements` & `outstandingSupplierObligations` (while `FinalAccountsService`, `PartyAccountsController`, and `officeCash` are 100% exact).
- **Pending Owner Gate:** Manual owner authenticated browser & XLSX inspection of Project 84 on `https://emg-juzor.online`.

## 2026-12-12 — PHASE 03 IMPLEMENTATION COMPLETE & 4/4 CI GREEN (MIGRATION #51 DEPLOYMENT GATE READY)

- **Accepted Application Candidate SHA:** `d3d2c8cc5bf8232de824b08ff6bdbe5d0cde6bd0` on `main` (production remains on `2852c88241cace6f3ff06e0663384a56308c15e3` / `50` migrations; 9/14 phases deployed = **64.29%**; **ZERO production mutation yet**).
- **Verified 4/4 GitHub Actions CI Workflows on `d3d2c8c`:**
  - `EMG CI`: `48880973561` — **SUCCESS** (`303 passed, 0 failed, 11 skipped` Safe Regression incl. `Phase03ReceiptSettlementTests` + `SupplierMaterialReservation` regression + 51-migration PG16 + Frontend build).
  - `EMG Reporting Acceptance`: `48880973558` — **SUCCESS**.
  - `Project Execution Monitoring Acceptance`: `48880973621` — **SUCCESS**.
  - `Unified Operation Entry PostgreSQL Acceptance`: `48880973445` — **SUCCESS**.
- **Additive Migration #51:** `20261211212034_AddReceiptSettlementLinks` (strictly additive & nullable `AdvancePaymentId` on `supplier_payments`/`contractor_payments`/`site_movement_settlements`, `ContractorPaymentId`/`SiteMovementSettlementId` on `advance_allocations`, `SourceEntityType`/`SourceEntityId` on `site_movement_settlements`; `SupplierMaterialReservations` 100% untouched).
- **Isolated PG16 Specialized Acceptance Workflow Added:** `.github/workflows/phase03-receipt-settlement-acceptance.yml` + `BackEnd/tests/phase03_receipt_settlement_acceptance.py` (tests 50→51 upgrade on populated synthetic Oraby P84, full 500k EGP HTTP scenario, PG16 concurrency race, currency isolation, cancellation symmetry, 403/404 project scope, and 6 XLSX workbooks cell-by-cell).
- **Pending Actions Before `DEP-08.3` Migration #51 Production Deployment:**
  > **SUPERSEDED (2026-12-12):** Do NOT execute the old PHASE-03 production release. REF-01 supersedes PHASE-03 receipt-specific allocation and engineer custody. Production deployment is deferred until REF-01 through REF-05 are completed and explicitly authorized by the owner.

## 2026-12-12 — REF-01 FINANCIAL CORE SIMPLIFICATION (AUTHORITATIVE CURRENT CHECKPOINT)

- **Status:** `REF-01 — IMPLEMENTATION COMPLETE / BUILD & RUN PASS / FINAL ACCEPTANCE DEFERRED`
- **Production Status:** **UNMODIFIED.** Production remains on `2852c88241cace6f3ff06e0663384a56308c15e3` (`50` migrations); zero production data, containers, or migrations were touched.
- **Permanent Owner-Approved Principles Persisted:** `AGENTS.md` and `.agents/skills/emg-development-standards/SKILL.md` updated with the four mandatory principles (**A. Excel First**, **B. Simplicity First**, **C. UI/UX First**, **D. Accuracy First**) and the authoritative REF-01 pooled project financial model.
- **Canonical Project Liquidity Calculation (`PaymentCustodyGuard.GetProjectLiquidityAsync` & `CustodyPositionReader`):**
  - Independent per `(ProjectId, Currency)` with zero cross-project spending and zero automatic currency conversion:
    - `TotalReceipts` = sum of posted `AdvancePayments` (`Status IN ('معتمد', 'مرحّل')`), strictly excluding direct owner payments.
    - `ActualOfficeSpending` = sum of posted office-funded payments (`SiteMovementSettlements`, `SupplierPayments` for EGP, `ContractorPayments`, `OfficeFeePayments` where `PaymentSource`/`FundingSource = 'مكتب'`).
    - `ActualRefunds` = active non-direct-owner cash refunds returned to the project pool (`FinancialResolutions` where `ResolutionType = 'refund'`, `Status = 'فعّال'`, `RecipientType != 'direct-owner'`).
    - `NetOfficeSpending = ActualOfficeSpending - ActualRefunds`.
    - `AvailableLiquidity = TotalReceipts - NetOfficeSpending` (`TotalReceipts + ActualRefunds - ActualOfficeSpending`).
  - Atomically enforced inside `SERIALIZABLE` / project-locked (`CustodyAssignmentGuard.LockProjectAsync`) transactions: office-funded payments exceeding `AvailableLiquidity` are rejected atomically.
- **Removed / Retired Functionality:**
  - **Ordinary receipt allocation:** Manual receipt-to-section/party allocation endpoints (`GET/POST/PUT/DELETE /api/advances/{id}/allocations*`, `/allocation-targets`) retired (`410 Gone` / empty list); `FundingAllocationDialog`, `ReceiptSettlementDialog`, allocation buttons, and allocated/unallocated receipt balances removed from active UI (`Advances/index.tsx`, `AdvanceDetails/index.tsx`, `OperationFinancialActions.tsx`).
  - **Engineer financial custody:** Engineer receipt designation (`GET /api/advances/receiving-custodians`), custody transfers (`CustodyTransfersController`), engineer custody designation endpoints (`UsersController`), `PaymentSource = 'مهندس'`, and `CustodyDesignations` / `CustodyTransfers` UI panels retired (`410 Gone` / rejected with Arabic message). Engineer accounts, project assignments, operational permissions, attendance, execution monitoring, and shared `CustodyAssignmentGuard.LockProjectAsync` locking are preserved.
  - **Direct owner payment restriction:** Direct owner payments (`مالك مباشر` / `دفع المالك مباشرة`) remain supported on original fully paid work operations (`NewTransactionModalForm`, `UnifiedOperationModal`) and office fee payments (`OfficeFeePayments`), excluded from owner receipts and office liquidity; removed from all subsequent outstanding-liability settlement dialogs (`DirectOperationSettlementDialog`, `SupplierDetails`, `SiteMovementDetails`, `contractorstatements`).
  - **Obsolete payment-method UI inputs:** Removed from ordinary funding and settlement dialogs (`Advances`, `AdvanceDetails`, `DirectOperationSettlementDialog`, `SupplierDetails`, `SiteMovementDetails`, `contractorstatements`); reservation-specific fields remain untouched.
- **Updated API Contracts:**
  - Added `GET /api/advances/projects/{projectId}/liquidity?currency=EGP|USD` returning `ProjectLiquiditySnapshot` (`projectId`, `currency`, `totalReceipts`, `actualOfficeSpending`, `actualRefunds`, `netOfficeSpending`, `availableLiquidity`).
  - Added `GET /api/advances/projects/{projectId}/settlement-targets?currency=EGP|USD` bounded by pooled `AvailableLiquidity`.
  - Extended `FinalAccountSummary.Currencies[]` with `actualOwnerReceipts`, `actualOfficeSpending`, `availableProjectLiquidity`, `directOwnerPayments`.
  - Retired `GET /api/advances/receiving-custodians`, `POST/PUT/DELETE /api/advances/{id}/allocations*`, `GET /api/advances/{id}/allocation-targets`, and `CustodyTransfersController` write endpoints with `410 Gone`.
- **Database & Migration Impact:**
  - Zero new migrations added; existing migration history (`#1`..`#51`) preserved unchanged; no existing financial data reset or dropped.
- **Protected `SupplierMaterialReservations` Assessment:**
  - Owner-accepted iron/material reservation module preserved intact (`SupplierMaterialReservationsPanel.tsx`, `PayingCustodian.tsx`, and `SupplierMaterialReservationService.cs` using `enforceProjectLiquidity: false` to avoid breaking locked reservation funding semantics).
- **Superseded Tests Note (Deferred to REF-05):**
  - `BackEnd/tests/phase03_receipt_settlement_acceptance.py` updated for REF-01 pooled liquidity; legacy unit/integration tests asserting PHASE-03 receipt-specific allocation or engineer custody behaviors are superseded by the owner-approved REF-01 model and will be reconciled in REF-05 (comprehensive integrated acceptance).
- **Remaining Roadmap:**
  - **REF-02:** Unified Operations and Quick Action *(completed below)*.
  - **REF-03:** Contractors and Suppliers Unification.
  - **REF-04:** Final Accounting, Reports, Cancellation, Returns, Project Closure and Cleanup.
  - **REF-05:** Comprehensive Integrated Acceptance (accounting, concurrency, browser, XLSX, full regression).
  - **Production Release:** Only after REF-05 passes and explicit owner authorization.

## 2026-12-12 — REF-02 UNIFIED OPERATIONS & QUICK ACTION (AUTHORITATIVE CURRENT CHECKPOINT)

- **Status:** `REF-02 — IMPLEMENTATION COMPLETE / BUILD & RUN PASS / FINAL ACCEPTANCE DEFERRED`
- **Production Status:** **UNMODIFIED.** Production remains on `2852c88241cace6f3ff06e0663384a56308c15e3` (`50` migrations); zero production data, containers, or migrations were touched.
- **REF-01 Carry-Forward Correction (Office Fee Liquidity Isolation):**
  - Removed `OfficeFeePayments` from ordinary project spending in `PaymentCustodyGuard.GetProjectLiquidityAsync` and `CustodyPositionReader.ReadAsync`, and removed the ordinary liquidity guard from `OfficeFeePaymentsController.Create`. Office fee claims/payments are now strictly isolated from ordinary project funding liquidity.
  - Recorded carry-forward dependencies: `SupplierPayments` currently supports `EGP` only (USD rejected explicitly without silent conversion; full multi-currency supplier support deferred to REF-03); `SupplierMaterialReservationService` preserves locked reservation funding semantics (`enforceProjectLiquidity: false`, integration risk tracked for REF-05).
- **Quick Action Routing Root Cause & Correction:**
  - **Root cause:** `UnifiedOperationModal.tsx` auto-defaulted `selectedSectionName` to `creatable[0]` (`أعمال الموقع`) and silently fell back `selectedSection` to `creatableSections[0]` whenever no section was selected, while also exposing finishing trade categories (`APPROVED_WORK_CATEGORIES`: `السباكة`, `الجبس`, `الكهرباء`, etc.) inside `أعمال الموقع`. Users clicking Quick Action (+) and picking a trade category saved into `SiteMovements` instead of `FinishingRecords`. Additionally, `UnifiedOperationEntryService` restricted `SupportsSettlement` and initial settlements to `movements` only.
  - **Correction:** Implemented a two-stage Quick Action dialog (`stage: 'select' | 'form'`): Stage 1 shows only project (if multiple), `التاريخ`, `العملة`, and the project's actual enabled creatable sections from `GET /api/projects/{id}/operation-entry` with zero silent fallback to `أعمال الموقع`. Selecting a section immediately opens Stage 2 (the native section form with section-specific fields preserved and a `تغيير القسم` action). Removed `APPROVED_WORK_CATEGORIES` from `أعمال الموقع` inside `UnifiedOperationModal` and routed all sections through the single canonical `POST /api/operations` endpoint.
- **Shared 4-State Payment Model & Allowed State Matrix (`UnifiedOperationEntryService` + `UnifiedOperationModal` + `NewTransactionModalForm`):**
  - Exact Arabic labels across all operational sections (`أعمال الموقع`, `الحفر`, `الخرسانة`, `الحديد`, and all finishing sections such as `السباكة`, `الجبس`, `الكهرباء`, `المحارة`, `العزل`, `المباني`, `الأرضيات`):
    1. `paid_from_project` (`مدفوع من دفعات المشروع`) — full work recognized once, full amount deducted atomically from pooled project liquidity, zero liability, party optional.
    2. `paid_by_owner` (`مدفوع من المالك`) — full work recognized once, direct owner payment recorded, zero office receipt / zero liquidity change / zero liability, party optional.
    3. `credit` (`آجل`) — full work recognized once, full amount added to selected supplier/contractor outstanding, zero liquidity change, party mandatory.
    4. `partial` (`مدفوع جزئيًا`) — full work recognized once, `0 < paidAmount < totalAmount` deducted atomically from pooled project liquidity, remainder added to selected party outstanding, party mandatory.
  - Enforced on both UI (hiding `آجل` and `مدفوع جزئيًا` when `بدون طرف`) and backend inside `SERIALIZABLE` + `CustodyAssignmentGuard.LockProjectAsync` transactions, creating the canonical section entity + paired `SupplierPayment` / `ContractorPayment` / `SiteMovementSettlement` (`SourceEntityType` / `SourceEntityId`) atomically with zero duplicate works or synthetic receipts.
- **Database & API Impact:**
  - Zero new migrations (reuses existing `SourceEntityType` / `SourceEntityId` columns on `SupplierPayment`, `ContractorPayment`, `SiteMovementSettlement`).
  - Extended `UnifiedOperationRequest` with `paymentState` and `paidAmount`; extended `UnifiedOperationResult` with `paymentState`, `paidAmount`, `remainingAmount`; enabled `supportsSettlement = true` across all sections in `GET /api/projects/{id}/operation-entry`.
- **Excel Evidence Reviewed:** `docs/EMG_Excel_Template_Layout_Mapping.md` (preserving distinct operational layouts/fields for Excavation `D2:K29`, Steel `A2:H55`, Concrete `A2:W36`, Site Works `A1:K51`, and Finishing sheets `A1:K45`).
- **Protected Reservations:** `SupplierMaterialReservations` business logic, pricing, delivery, refunds, closing, cancellation, and UI remain untouched and locked.
- **Remaining Roadmap:** **REF-03** (Contractors & Suppliers Unification — *completed below*), **REF-04** (Final Accounting, Reports, Cancellation, Returns, Project Closure & Cleanup), **REF-05** (Comprehensive Integrated Acceptance), then owner-authorized Production Release.

## 2026-12-12 — REF-03 UNIFIED CONTRACTORS & SUPPLIERS MANAGEMENT + ORDINARY MULTI-CURRENCY (AUTHORITATIVE CURRENT CHECKPOINT)

- **Status:** `REF-03 — IMPLEMENTATION COMPLETE / BUILD & RUN PASS / FINAL ACCEPTANCE DEFERRED`
- **Production Status:** **UNMODIFIED.** Production remains on `2852c88241cace6f3ff06e0663384a56308c15e3` (`50` migrations); zero production data, containers, or migrations were touched.
- **Original Excel Workbook Inspected (Read-Only):**
  - `docs\اعمال المواقع\للصناعات ق315 منطقه الصناعيه ال710 اسلام عدوي.xlsx` (9 sheets: `اعمال الحفر`, `اعمال الخرسانات`, `اعمال توريد الحديد`, `خاص باعمال الموقع`, `دفعات تحت الحساب`, `كشف حساب نهائي`, `حساب المباني`, `المحاره`, `مرفقات`).
  - Confirmed party statement formula structure in `حساب المباني` (`كشف حساب مقاول المباني :عمر البنا`) & `المحاره`: `اجمالي الدفعات` (`=SUM(Table134[[الدفعات ]])` / `=SUM(K10:K45)`), `اجمالي اعمال` (`=SUM(Table134[اجمالي تكلفة العمل الاعمال])` / `=SUM(J10:J45)`), and `المستحق صرفه` (`=K7-K6`).
- **Additive Multi-Currency Migration (#52 — `AddOrdinaryMultiCurrencySupport`):**
  - Added `Currency` (`varchar(10)`, `NOT NULL`, default `'EGP'`) to `supplier_payments`, `supplier_supplies`, `excavation_records`, `concrete_records`, `steel_records`, and `finishing_records` without rewriting any previous migrations or fabricating historical currency data.
  - Removed hardcoded `"EGP"` assumptions across `PaymentCustodyGuard`, `CustodyPositionReader`, `UnifiedOperationEntryService`, `SuppliersService`, `ContractorStatementService`, `PartyAccountsController`, `PartyAccountsController.Project`, and `UnifiedOperationModal` (EGP and USD now operate independently across all ordinary operations and party accounts with zero automatic conversion).
- **Unified Party Navigation & Three-Level Account UI:**
  - Unified main navigation entry `المقاولون والموردون` (`/emg/parties`, `PartiesHubPage.tsx`) with two simple tabs (`المقاولون`, `الموردون`) reusing `PartiesAccountTable` (Level 1), `PartyProjectsTable` (Level 2 — informational consolidated account, searchable for 40+ projects, no payments allowed), and `ProjectPartyAccountView` (Level 3 — operational account with `دفع المستحقات`, available project funding chips, `توزيع الأعمال حسب القسم` section breakdown, quick filters `الكل` / `الأعمال` / `المدفوعات`, human-readable original descriptions & sections, and clickable rows opening a detail dialog with `AttachmentGallery`).
- **Unified Project-Level Settlement (`POST /api/{suppliers|contractors}/{id}/projects/{projectId}/settle`) & Safeguards:**
  - `UnifiedPartySettlementDialog.tsx` displays current outstanding, available project funding, payment amount (max = `min(outstanding, availableProjectLiquidity)`), `دفع الكل` (enabled only when project liquidity covers full outstanding), date, optional notes, and optional receipt attachment. No payment-source, payment-method, invoice-allocation, receipt-allocation, or engineer-custody controls.
  - Enforced server-side inside `SERIALIZABLE` + `CustodyAssignmentGuard.LockProjectAsync` transactions; old direct settlement endpoints (`SuppliersService.AddPaymentAsync`, `ContractorStatementService.CreatePaymentAsync`) also reject `مالك مباشر` and `مهندس` so legacy endpoints cannot bypass REF-03 rules.
- **Project Outstanding Liabilities View (`GET /api/projects/{projectId}/outstanding-liabilities`):**
  - `ProjectOutstandingLiabilitiesCard.tsx` mounted on `ProjectDetails/index.tsx` showing suppliers & contractors with unpaid balances (Party name, Type, Outstanding amount, Currency); clicking any row opens that party's Level 3 project account directly.
- **Obsolete Features Removed & Protected Reservations:**
  - Removed ordinary per-row invoice settlement actions in `ProjectPartyAccountView` and removed the `تصحيح الخصم` button in `contractorstatements/index.tsx`.
  - `SupplierMaterialReservations` remains locked and untouched (funding, restricted balances, pricing, delivery, refunds, closing, cancellation, and UI preserved).
- **Remaining Roadmap:** **REF-04** (Final Accounting, Reports, Cancellation, Returns, Project Closure & Cleanup — *completed below*), **REF-05** (Comprehensive Integrated Acceptance), then owner-authorized Production Release.

## 2026-12-12 — REF-04 FINAL ACCOUNTING, REPORTS, CANCELLATION, RETURNS, CLOSURE & CLEANUP (AUTHORITATIVE CURRENT CHECKPOINT)

- **Status:** `REF-04 — IMPLEMENTATION COMPLETE / BUILD & RUN PASS / FINAL ACCEPTANCE DEFERRED`
- **Production Status:** **UNMODIFIED.** Production remains on `2852c88241cace6f3ff06e0663384a56308c15e3` (`50` migrations); zero production data, containers, or migrations were touched.
- **Canonical Project Final Account & Multi-Currency Integration (`FinalAccountsService.cs`, `FinalAccountSummary.cs`, `CanonicalFinalAccountPanel.tsx`):**
  - Removed ordinary `AdvanceAllocations` dependency from `FinalAccountsService`.
  - Fixed all remaining EGP hardcoding so `SupplierSupplies`, `SupplierPayments`, `ExcavationRecords`, `ConcreteRecords`, `SteelRecords`, `FinishingRecords`, and `ReadDirectOwnerStatementRowsAsync` / `ReadDirectOwnerFundingByCategoryAsync` isolate EGP and USD independently.
  - Added canonical per-currency fields to `CurrencyFinancialSummary`: `OutstandingPartyLiabilities`, `RemainingOwnerFundingForWorks` (`Works - ActualOwnerReceipts - DirectOwnerPayments`, signed, never clamped to 0), and `TotalRemainingFromOwner` (`RemainingOwnerFundingForWorks + OfficeOutstandingAfterActual`).
  - Redesigned Final Account UI (`CanonicalFinalAccountPanel.tsx` mounted on `ReportsDetails/index.tsx`) with separate currency tabs (never summing EGP + USD), the 6 core metrics (`إجمالي الأعمال`, `دفعات المشروع`, `مدفوع مباشرة من المالك`, `المتاح للصرف`, `مستحقات المقاولين والموردين`, `المتبقي على المالك للأعمال`), simple section totals table, separate Office Fee section (`نسبة المكتب`, `إجمالي أتعاب المكتب`, `المدفوع من الأتعاب`, `المتبقي من الأتعاب`), and final amount required from owner.
- **Office Fee Collection Simplification (`OfficeFeePaymentsController.cs`, `OfficeFeePayments.tsx`):**
  - Separate from project funding liquidity; optional reference (auto-generated if omitted), optional notes, optional receipt attachment, EGP/USD currency selector, zero payment-method or funding-allocation friction, read-only when project is closed.
- **Admin-Only Project Closure & Reopening (`ProjectClosureGuard.cs`, `ProjectsController.cs`, `CustodyAssignmentGuard.cs`, `Program.cs`, `ProjectDetails/index.tsx`):**
  - Added `[Authorize(Roles = "admin")]` `POST /api/projects/{id}/close` and `POST /api/projects/{id}/reopen` with `WorkflowAction` and `SecurityAuditLog` (`project.closed` / `project.reopened`).
  - Enforced `ProjectClosureGuard.EnsureOpenAsync` inside `CustodyAssignmentGuard.LockProjectAsync` (covering all financial & reservation mutations), `UnifiedOperationEntryService.CreateAsync`, and `ProjectsController.UpdateProject`, returning HTTP `409 Conflict` (`project_closed`) via middleware while keeping all reads, reports, exports, and attachments accessible.
- **Atomic Cancellation (`حذف العملية`) & Simple Returns (`POST /api/operations/{entityType}/{entityId}/return`):**
  - Confirmed `TransactionCorrectionService.AtomicCancel.cs` atomically reverses linked `SupplierPayments`, `ContractorPayments`, and `SiteMovementSettlements` (`SourceEntityType`/`SourceEntityId`) when cancelling any work operation without touching unrelated receipts or independent settlements. Updated UI cancel label to `حذف العملية`.
  - Added `UnifiedOperationEntryService.ReturnAsync` (`POST /api/operations/{entityType}/{entityId}/return`) supporting quantity or amount returns, distinguishing unpaid returns from paid returns with explicit `cashRefunded: true` (creating canonical `FinancialResolution` refund to original funding destination without fabricating cash or double counting).
- **Production Data Reset Plan:** Documented in `docs/REF-04-Production-Data-Reset-Plan.md` (not executed; flags master party directory and active reservations for explicit owner confirmation).
- **Database & Migration Impact:** Zero new migrations beyond #52 (`20261212005618_AddOrdinaryMultiCurrencySupport`).
- **Protected Reservations:** `SupplierMaterialReservations` business logic, funding, restricted balances, pricing, delivery, refunds, closing, cancellation, and UI remain locked and untouched (covered by project-level read-only closure guard when closed; liquidity integration risk remains tracked for REF-05).
- **Next Step:** **REF-05** (Comprehensive Integrated Acceptance across REF-01..REF-04: accounting reconciliation, concurrency, browser UX, XLSX exports, and reservation-liquidity evaluation), followed by owner-authorized Production Release.


## 2026-12-12 — Permanent Testing First standard (documentation-only)
Owner requested direct GitHub adoption of [EMG Testing Standards](EMG-Testing-Standards.md). Testing First joins Excel First, Simplicity First, UI/UX First and Accuracy First. AGENTS.md and the development skill require it. All future agents must read it and preserve reusable acceptance tests and defect regressions. REF-05 is ongoing locally; this docs-only update is not an application candidate, acceptance result or production deployment. The REF-04 application checkpoint above remains the last committed application baseline at the time of this documentation update. Synchronize normally, preserving all local REF-05 changes and merging overlapping documentation without discarding either side. Never force-push.
