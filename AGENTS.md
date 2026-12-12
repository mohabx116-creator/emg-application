# EMG canonical workspace rules

The authorized development workspaces are:

- Main PC: `E:\mohabx_116\EMG-application`
- Laptop: `D:\mohabx116\EMG-application`

Both paths are authorized checkouts of `git@github.com:mohabx116-creator/emg-application.git` on `main`. GitHub is the central source of truth for synchronization between devices. Use the workspace selected for the current task; do not create additional workspaces, clones, worktrees or repositories.

- Never create RC copies, external worktrees, or alternative development directories.
- Develop on canonical `main` only. Do not create additional branches or repositories.
- Verify each completed change, review its explicit staged paths for sensitive data and generated artifacts, and create a descriptive local commit.
- Synchronize verified changes to `main` in the applicable existing GitHub repository after verifying its identity, ancestry, and remote state. Use normal fast-forward pushes only and verify the remote result.
- If synchronization would expose sensitive history, overwrite remote work, or bypass access or branch protection, retain the local commit and report `SYNC_BLOCKED`. Never force-push, rewrite shared history, or delete remote branches.
- Original workbooks under `docs\Ø§Ø¹Ù…Ø§Ù„ Ø§Ù„Ù…ÙˆØ§Ù‚Ø¹` are read-only business evidence.
- Investigate original Excel evidence before inventing business or accounting rules.
- Real historical financial posting remains disabled until explicit owner approval.
- Never access or modify permanent PostgreSQL 5432 without authorization.
- Never delete valuable source or Git history as part of workspace cleanup.
- Never leave temporary runtime, QA, generated or disposable files inside the canonical repository. Keep only actual source code, required configuration, tests and approved permanent documentation.
- Maintain one canonical development workspace only; do not create redundant permanent directories, clones, worktrees or repositories.
- Use one authorized backup root, `E:\mohabx_116\EMG-backups`, for verified recovery backups; do not store backups in the repository.
- Remove task-created temporary directories, disposable containers, networks, databases and logs immediately after validation.
- Preserve unique business data, original workbooks and verified recovery backups; never delete them as part of routine cleanup.
- Permanent UI Requirement: Preserve the original Berry floating `Customization` gear component (`FrontEnd/src/layout/Customization`) wherever it is mounted (`MainLayout`, `MinimalLayout`, `Landing`), keeping all original functionality intact (light/dark modes, theme colors, layout customization, font customization, and existing options) across desktop, tablet, and mobile. Never remove, disable, or replace it during UI optimization or template cleanup.
- Permanent Visual Governance (Owner-Approved EMG Visual Identity):
  - Authoritative approved visual references:
    - Financial summary cards (`FrontEnd/src/Modules/EMG/FinancialSummary.tsx`, interim technical reference `50719fa`; final visual approval remains subject to owner live inspection): Blue gradient for Works (`إجمالي الأعمال`), Purple gradient for Payments (`إجمالي الدفعات`), Green for positive Cash Balance, Red for negative Cash Balance, and Neutral Slate for zero/unknown Cash Balance, supporting both light and dark modes with Berry theme tokens.
    - Advances & historical funding cards (`FrontEnd/src/Modules/EMG/Advances/index.tsx`, owner-approved 2026-11-27): `FinancialSummary` at top with allocation subtitle and currency separation, unified recognized receipts (`قائمة الدفعات المقبوضة`) and separate project allocations (`التوزيعات على بنود المشروع وسجل المصدر`) rendered with semantic top-border accent cards, icon badges, highlighted amount boxes, English/Western `tabular-nums` digits, and Excel source reference footers.
    - Transaction registration modal (`FrontEnd/src/Modules/EMG/SiteMovements/NewTransactionModalForm.tsx`): Owner-approved responsive desktop/tablet/mobile layout with counterparty cards, itemized/direct entry modes, payment summary, and attachment/camera upload.
    - Application identity & PWA assets (`FrontEnd/public/favicon-32x32.png`, `apple-touch-icon.png`, `icon-192.png`, `icon-512.png`, `icon-maskable-512.png`, `emg-logo.png`, `emg-logo-3d.png`, `manifest.webmanifest`, `sw.js`): Must serve valid PNG binaries and keep `/api/*` and `/auth/*` strictly excluded from service-worker caching.
    - Responsive header & navigation (`FrontEnd/src/layout/MainLayout/Header/*`, `MobileBottomNav.tsx`): Must remain unclipped and fully clickable across 360px, 390px, 430px, 768px, and 1440px in Arabic RTL, light/dark modes.
  - Functional, accounting, or backend agents must NOT redesign approved screens, replace approved palettes/typography/spacing/cards, or introduce competing design systems without explicit owner authorization. Integrate functional and accounting data into existing approved visual components.
- Permanent Agent Responsibility Separation:
  - **Antigravity** owns UI/UX, visual design, responsive layouts, accessibility, visual asset optimization, and presentation-layer interaction.
  - **Codex** owns technical implementation, business logic, API contracts, authentication, permissions, financial integrity, validation, cache management, and application reliability.
  - For shared findings, Antigravity implements presentation-layer improvements only without altering business logic or API contracts, and hands off technical fixes to Codex with exact reproduction steps, file references, and regression requirements.

## Permanent Development, Accounting and Usability Standards — Codex & Antigravity

- Before starting any EMG analysis, implementation, bug fix, UI change, review or acceptance task, read and follow `.agents/skills/emg-development-standards/SKILL.md` from the current canonical revision. This is mandatory for both agents, not an optional suggestion.
- The company's original site-work Excel workbooks are the primary accounting and business-rule reference. Preserve owner-approved explicit extensions; do not invent or silently change accounting rules. If evidence is unavailable or inconsistent, identify the gap and seek an owner decision for the affected rule while continuing independent safe work.
- Simplicity is mandatory: the system must be usable by people without accounting or programming knowledge. Use familiar Arabic business terms, minimal steps, automatic calculations and existing approved responsive components. Keep technical accounting complexity behind the interface.
- Ground task prompts and implementation in the actual current repository, with exact paths, classes, methods, relevant code excerpts, business evidence, scope, invariants and measurable acceptance where applicable.
- Preserve accepted behavior and financial history. Prefer minimal changes, canonical shared services and real numeric reconciliation over speculative refactoring, redundant acceptance loops or build-only claims.
- Maintain the existing agent responsibility separation and production deployment protocol below. This development skill does not authorize production access or release deployment.

## Permanent Owner-Approved Engineering & Financial Principles (REF-01, 2026-12-12)

These four principles are mandatory for all EMG development and supersede conflicting historical PHASE-03 receipt-specific allocation or engineer-custody rules:

- **A. Excel First:** The original company Excel workbooks under `docs\اعمال المواقع` are the primary business and accounting reference. Preserve original workbooks unchanged, do not invent generic ERP rules, let latest explicit owner decisions supersede conflicting historical workbook behavior, and document material discrepancies explicitly.
- **B. Simplicity First:** Achieve the required business outcome using the simplest reliable implementation. Avoid unnecessary abstractions, entities, services, parallel accounting engines, or manual bookkeeping workflows; prefer automatic server-side calculations without ever sacrificing financial accuracy or integrity.
- **C. UI/UX First:** Every affected screen must be intuitive for ordinary users without accounting or technical knowledge. Use familiar, simple Arabic terminology, minimize fields/clicks/dialogs/cards, establish clear visual hierarchy, use progressive disclosure for secondary details, and preserve the approved Berry design system, RTL, customization gear, responsive layouts, and light/dark modes.
- **D. Accuracy First:** Maintain one canonical server-side source for financial calculations. Prevent double counting and artificial financial movements. Preserve transactional atomicity, authorization, project isolation, currency isolation, and concurrency protection. Never hide inconsistencies by returning fabricated zero balances.
- **Authoritative Pooled Project Financial Model:** Each project maintains an independent pooled funding balance per supported currency (`AvailableLiquidity = TotalActualOwnerReceipts + ActualRefundsToProject - ActualOfficeSpending`). Individual owner receipts remain inspectable, but ordinary spending is never tied to a specific receipt or manual allocation. Only two active payment sources exist: office payment from available project funding (`مكتب` / `من دفعات المشروع`, atomically rejected if project liquidity is insufficient) and direct owner payment (`مالك مباشر` / `دفع المالك مباشرة`, excluded from `إجمالي الدفعات` and office liquidity). Engineer financial custody is retired while preserving engineer operational roles and shared locking (`CustodyAssignmentGuard.LockProjectAsync`). Accepted supplier material reservations remain locked and protected.

## Permanent Production Deployment Protocol — Codex & Antigravity

- Treat explicit production-deployment requests, including `ننشر`, `انشر`, `يلا ننشر`, `ارفع على اللايف`, `Deploy`, `Deploy to production`, `publish to production`, and equivalent wording, as requests to use the shared EMG production deployment workflow.
- Before any production mutation, load `.agents/skills/emg-production-deployment/SKILL.md` and read the canonical runbook at `docs/DEP-08.3-Deployment-Runbook.md` from the accepted source revision.
- Codex and Antigravity may execute an owner-authorized production deployment. The existing UI/UX versus technical responsibility separation does not prevent either agent from following the complete deployment protocol.
- Execute the established workflow end to end: synchronize and verify the accepted release, inspect the live stack, verify immutable images and backup evidence, deploy only the approved application services, verify post-deployment integrity, and preserve application-only rollback. The routine path uses manual owner browser acceptance after deployment and records it as pending until verified; the strict automated authenticated helper remains optional only when specifically authorized and protected credentials are available. Migration deployments are a separate explicitly authorized mode. Do not merely propose commands or invent a parallel procedure.
- Stop only for a genuine unresolved safety failure, such as an identity mismatch, missing or unverifiable recovery point, image/source mismatch, failed authentication or health gate, incompatible Compose configuration, unexpected migration, or unsafe rollback state. Do not invent new prerequisites when the canonical runbook already defines the gate.
- No production deployment is implied by reading this section or the skill; owner authorization for the specific release and environment remains mandatory immediately before mutation.


## Owner-approved Testing First (2026-12-12)
- **E. Testing First:** Follow [EMG Testing Standards](docs/EMG-Testing-Standards.md) for every change. Focused regression for routine changes; comprehensive adversarial acceptance for major financial releases. Preserve executable tests, independent oracle, reproducible seeds and actual evidence. Never weaken assertions or claim unexecuted gates passed.
- This fifth principle extends the four REF-01 principles above. Read the testing standard before implementation and acceptance. Documentation-only synchronization does not authorize deployment.
