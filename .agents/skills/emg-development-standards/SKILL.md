---
name: emg-development-standards
description: Mandatory shared EMG development, Excel-first accounting, simple Arabic UX, code-grounded task specification, financial safety, verification and delivery standards for Codex and Antigravity. Read before every EMG development, analysis, UI, review or acceptance task.
---

# EMG Development Standards

These owner-approved standards apply to every EMG task. Read AGENTS.md and this skill before work. The deployment skill remains separate and mandatory for authorized production deployment. Preserve the established responsibility separation: Codex owns technical and business logic, APIs, security and financial integrity; Antigravity owns UI/UX and presentation, handing technical defects to Codex with reproduction and code references.

## 1. Excel first — business and accounting source of truth

- The original company site-work Excel workbooks (أعمال المواقع) are the primary evidence for business logic, financial relationships, formulas and expected totals. The application must reproduce the company's established accounting workflow, not substitute a generic ERP convention.
- Inspect the applicable original workbook, sheet, cells, formula, linked sheets and representative actual examples before deriving or changing an accounting rule. Record the source and reconciliation in the task evidence. Use owner-provided read-only originals and existing approved source mappings; do not confuse an exported workbook or report template with original source evidence.
- Preserve the original workbooks unchanged. Do not commit private source workbooks, sensitive historical records or credentials to GitHub merely to make them accessible.
- If originals are not accessible in the current workspace, identify the missing evidence. Use existing owner-approved documented contracts where they establish the rule; explicitly distinguish verified workbook facts, approved business decisions, and unverified assumptions. Do not invent formulas or claim workbook parity without evidence. Continue independent safe work; escalate only the materially unresolved rule.
- Owner-approved additions (including custody, authorization, corrections, cancellations and financial resolutions) may extend the legacy workflow, but must preserve original accounting meaning unless the owner explicitly approves a specific change. If workbook formulas conflict, contain errors or conflict with an approved extension, document the discrepancy and obtain an explicit decision before changing the affected rule. Do not silently normalize historical data.

## 2. Simplicity first — designed for ordinary users

- The system must be usable by an engineer, accountant or company owner with no accounting or programming expertise. Keep complex validation, calculations, allocation and reconciliation on the server; the user should not manually perform bookkeeping.
- Use familiar Arabic terms from company workbooks and everyday business language. Avoid exposing internal English terms, database concepts, technical identifiers or accounting jargon in normal workflows.
- Minimize required inputs, clicks, duplicated entry, nested dialogs and needless approval steps. Provide sensible, transparent defaults when authorized; expose optional details only as needed. Automatically derive values from known inputs and display concise impact before consequential actions.
- Ask questions about real events, not implementation concepts. For a paid supplier obligation being cancelled, ask "الفلوس اللي اتدفعت للمورد حصل فيها إيه؟" with plain choices: "المورد رجّع الفلوس", "الفلوس لسه عند المورد", "الدفعة اتسجلت بالغلط", or "احسبها على توريدة تانية". Show only the relevant amount, recipient, target, reason and confirmation fields. The backend maps the selected facts to the appropriate safe accounting action. Never imply money moved when it did not.
- Keep useful errors actionable in Arabic; guide the user to correct invalid input. Do not weaken permissions or financial checks for convenience.
- Preserve the approved EMG visual identity, Berry components, existing customization options, Arabic RTL and responsive behavior. Verify mobile and desktop; use existing components rather than introducing a competing design system. Do not redesign an accepted screen without owner approval.

## 3. Code-grounded prompts and scoped implementation

Before writing a task prompt or changing code:

- Verify the canonical repository, current main SHA and actual implementation. Read the relevant files, classes, methods, DTOs, endpoints, UI components, tests, migrations and existing contracts as applicable. Do not guess implementation details from file names or old summaries.
- State the exact baseline, current behavior, desired behavior, affected scope, protected areas and explicit exclusions. Include relevant small code excerpts (current behavior and proposed change where helpful), exact paths and method names, and reproduce the defect using actual evidence. Do not paste large unrelated files or sensitive values.
- Specify accounting source evidence, authorized decisions, concrete inputs and expected numeric outputs. Clearly distinguish a proven defect from a hypothesis. If the actual code differs from a proposed snippet, adapt to the verified current implementation rather than blindly replacing it.
- Extend existing canonical services and UI patterns; use minimal additive changes. Avoid competing financial ledgers, unnecessary abstractions, broad refactoring or duplicate logic. Do not modify unrelated modules, security rules, dependencies, schema or accepted behavior without task justification.
- Protect existing data, attachments, source associations, permissions, scope, financial limits, month locks, custody identity and historical audit evidence. For posted financial actions use explicit audited correction or reversal; never delete posted financial history or fabricate cash. Prevent duplicate recognition and orphan dependencies.
- Use canonical transaction boundaries, authorization and financial locks where required. Validate before writing, handle concurrency conflicts predictably and preserve correct behavior on failure.

## 4. Evidence-based acceptance and efficient execution

- Define measurable acceptance before implementation. Reconcile actual business outputs with the workbook-derived or explicitly approved expected values; do not treat a successful build, green CI or synthetic tests alone as accounting correctness.
- Use focused tests for the changed behavior, then the necessary existing regression gates. For financial integration use disposable PostgreSQL, authenticated API and real browser actions as applicable; reconcile persisted records, canonical reports and actual XLSX cells. State any template field limitations or untested paths explicitly.
- Test meaningful negative cases, scope/permission checks, dependency constraints and concurrency where applicable. Never weaken assertions, mask failures or redefine expected figures just to obtain green tests.
- Keep previously accepted work closed unless a real regression or dependency defect is demonstrated. Avoid repetitive full audits or CI loops for unrelated changes. Continue implementation and fix demonstrated failures instead of returning repeated partial reports. Do not claim acceptance when mandatory evidence is missing.
- Review the actual diff and relevant source, tests, logs and CI outcomes at the final revision. Separate independently verified results from agent-reported or untested claims. Record remaining issues and real blockers rather than inventing prerequisites.

## 5. Delivery and safety

- Follow AGENTS.md for canonical workspace, main synchronization, staged path review, temporary resource cleanup and protected data. Keep unrelated local modifications intact.
- Report completed scope, exact commit SHA, tests and results, actual business reconciliation where relevant, migration impact, remaining work and genuine blockers. Identify decisions or assumptions not explicitly approved by the owner.
- Keep implementation acceptance separate from production deployment and owner live acceptance. No production access, database mutation, historical import, destructive migration or deployment without explicit owner authorization. For authorized deployment, load the existing production deployment skill and runbook; do not create a parallel procedure.

**Core rule: Excel is the accounting reference; simplicity is the design reference; verified current code is the technical reference.**


## Owner-approved direct execution rule (2026-12-07)

ChatGPT must execute tasks directly whenever its available tools, access and permissions allow safe completion, including repository edits, tests, CI diagnosis, documentation and verification. Do not delegate to Codex or Antigravity merely by convention or require the owner to relay prompts. Delegate only when a concrete capability/access limitation makes direct execution impractical; explain that limitation. Preserve all existing acceptance, scope, security, concurrency and explicit production authorization requirements. Coordinate to avoid concurrent conflicting edits. Report actual evidence and remaining blockers, never assumed success.


## Owner decision — 2026-12-07 (supersedes conflicting earlier workflow rules)

EMG uses direct action permissions and authorized project scope. No financial amount caps, mandatory manager approvals, review queues, or approval steps anywhere in the system. Authorized operations post directly, with atomic accounting, custody validation, audit attribution, concurrency protection and correction/cancellation permissions preserved. Reservation deliveries must recognize obligations and consume restricted funding atomically upon authorized submission, without separate approval. Audit existing approval-dependent paths across all modules; remove obsolete approval UI and enforcement safely, preserve historical audit records, and explicitly reconcile legacy pending records without silently posting them. Update contracts and acceptance tests to this policy. Do not deploy without owner authorization. This decision supersedes prior approval/cap acceptance requirements.


## Mandatory history and economical verification
Before any implementation, ChatGPT, Codex and Antigravity must read the handoff, applicable skills, prior owner decisions, relevant contracts and git history. Resolve contradictions against the latest explicit owner decision before changing behavior. Reuse verified CI evidence for unchanged code; documentation-only and unrelated changes require no redundant local build or test run. For behavioral changes run focused affected tests and one final integrated CI on the final revision; do not repeatedly run full suites or delegate duplicate verification. Never skip necessary accounting/security regression coverage.


## Owner decision — 2026-12-09 (REV-05 atomic erroneous-entry cancellation & integrated release handoff)
- Erroneously recorded operations must be cancellable in one explicit user action (`إلغاء الحركة بالكامل` with mandatory reason) inside a single serializable transaction that resolves the canonical operation root, reverses only attributable works, settlements, custody, operation-specific allocations, and reservation consumption, preserves independent receipts/transfers/unrelated allocations, records immutable audit history, and never fabricates artificial cash refunds. Genuine external financial refunds and credit resolutions remain separate from erroneous-entry cancellation.
- Always check the latest `AUTHORITATIVE CURRENT CHECKPOINT` at the end of `docs/EMG-ChatGPT-Handoff.md` for current application candidate SHA, temporary agent-ownership exceptions, roadmap status, and pending owner gates. Keep docs-only commits distinct from application release commits.

## Owner decision — 2026-12-12 (REF-01 permanent principles & pooled project financial core; supersedes PHASE-03 receipt-specific allocation and engineer custody)
- **Four mandatory principles:** (A) **Excel First** — inspect read-only company workbooks first, preserve them unchanged, do not invent generic ERP rules, let latest explicit owner decisions supersede conflicting historical Excel behavior, document discrepancies; (B) **Simplicity First** — simplest reliable implementation, no parallel accounting engines, no manual bookkeeping, automatic calculations without sacrificing accuracy; (C) **UI/UX First** — simple familiar Arabic terms, minimal fields/clicks/cards/dialogs, progressive disclosure, preserve Berry design system, RTL, customization gear, responsive layouts, and light/dark modes; (D) **Accuracy First** — single canonical calculation source, no double counting or artificial movements, atomic transactions, project/currency isolation, concurrency locks, never fabricate zero balances.
- **Pooled project funding:** Each project has an independent funding pool per currency (`AvailableLiquidity = TotalOwnerReceipts + ActualProjectRefunds - ActualOfficeSpending`). Individual owner receipts remain inspectable, but ordinary spending operates against pooled project liquidity with no receipt selection or manual allocation.
- **Only two active payment sources:** `من دفعات المشروع` (`مكتب`, rejected atomically if project liquidity is insufficient; the office never self-finances) and `دفع المالك مباشرة` (`مالك مباشر`, not an office receipt, excluded from `إجمالي الدفعات` and office liquidity, reduces party liability separately).
- **Engineer financial custody retired:** Retire active engineer custody designations, transfers, balances, and engineer-funded spending. Preserve engineer accounts, project assignments, operational permissions, attendance, execution monitoring, and shared locking (`CustodyAssignmentGuard.LockProjectAsync`).
- **Protected material reservations:** `SupplierMaterialReservations` remains owner-accepted and locked; preserve its funding, restricted balances, pricing, delivery, refund, closing, cancellation, and UI behavior without silent semantic changes.


## Owner decision — 2026-12-12: Testing First
The fifth mandatory engineering principle is **Testing First**. Read [EMG Testing Standards](../../../docs/EMG-Testing-Standards.md) before every task. Apply risk-based focused regression for routine changes and comprehensive adversarial acceptance for major financial releases, including independent oracle, stateful randomized scenarios, genuine application mutations, concurrency, security, browser, XLSX, performance and migration. Preserve each discovered defect as a permanent regression. Reuse valid evidence without weakening gates. The standard supplements section 4 and supersedes any conflicting test methodology; documentation-only changes do not require redundant builds.
