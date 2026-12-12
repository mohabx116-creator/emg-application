# EMG — REF-04 Production Operational & Financial Data Reset Plan

> **Status:** **PREPARATION PLAN ONLY — DO NOT EXECUTE WITHOUT SEPARATE EXPLICIT OWNER AUTHORIZATION.**
> This document prepares the clean operational and financial data reset requested by the owner so projects can be re-entered cleanly under the REF-01..REF-04 financial model after REF-05 acceptance passes.

## 1. Mandatory Pre-Reset Safeguards & Backups

1. **Encrypted Off-Host Backup:** Execute a verified encrypted PostgreSQL dump + `/uploads` archive to both the VPS backup root and off-host `E:\mohabx_116\EMG-backups\manual\` with SHA-256 verification before touching any row.
2. **Maintenance Window:** Stop `api` traffic (or put Nginx in maintenance mode) during the reset transaction so zero concurrent writes occur.
3. **Single Atomic Transaction:** Run all `TRUNCATE` / `DELETE` statements inside one PostgreSQL `BEGIN ... COMMIT` transaction with row-count verification before `COMMIT`.
4. **Rollback Plan:** Restore the verified encrypted pre-reset backup if any row count or preserved table check fails.

## 2. Data Strictly Preserved (NEVER Cleared)

| Category | Tables | Notes |
|---|---|---|
| Identity & RBAC | `users`, `roles`, `permissions`, `user_roles`, `role_permissions`, `user_project_assignments` | Preserve all accounts, roles, permissions, and project assignments |
| Project Configuration | `projects`, `project_work_categories`, `project_execution_sections`, `project_execution_weights` | Preserve project definitions, office percentages, and enabled sections |
| Master Party Directory *(confirm with owner)* | `suppliers`, `contractors` | **OWNER CONFIRMATION REQUIRED:** Confirm whether master supplier/contractor names & phones are preserved while clearing their financial transactions, or also cleared |
| Schema History | `__EFMigrationsHistory` | Never touch migration history |

## 3. Operational & Financial Tables to Clear (Dependency Order)

Clear child/linking tables before parent financial/operational tables:

1. **Resolutions, Allocations & Links:**
   - `financial_resolutions`
   - `advance_allocations`
   - `site_movement_settlement_allocations`
   - `supplier_invoice_lines`
   - `contractor_statement_lines`
   - `contractor_contract_items`
2. **Payments, Settlements & Receipts:**
   - `office_fee_payments`
   - `site_movement_settlements`
   - `supplier_payments`
   - `contractor_payments`
   - `advance_payments`
   - `custody_transfers`
3. **Protected Material Reservations *(OWNER CONFIRMATION REQUIRED)*:**
   - `supplier_material_reservation_events`
   - `supplier_material_reservation_deliveries`
   - `supplier_material_reservations`
   - **Flag for Owner:** Confirm whether active production iron/material reservations should be cleared or preserved separately during the reset.
4. **Operational Work & Statements:**
   - `supplier_supplies`
   - `supplier_invoices`
   - `contractor_statements`
   - `contractor_contracts`
   - `site_movements`
   - `excavation_records`
   - `concrete_records`
   - `steel_records`
   - `finishing_records`
5. **Historical Import Evidence:**
   - `historical_work_lines`
   - `historical_settlements`
   - `historical_funding_lines`
   - `historical_import_records`
   - `historical_import_batches`
6. **Operational Workflow & Financial Attachments:**
   - `attachments` *(filter strictly to cleared operational/financial `EntityType` values; preserve user profile images and execution-monitoring photos if owner confirms)*
   - `workflow_actions` *(filter to cleared operational/financial entities; preserve `project` and `security` logs)*
   - Preserve `security_audit_logs` (or archive before pruning if required) so governance auditability remains intact.

## 4. Attachment & Storage Handling

- Archive the full `/uploads` directory into the pre-reset backup before deleting any physical files.
- Remove only physical files whose `attachments` rows were deleted in the committed transaction (`POST_COMMIT_DB_REFS = 0` check).
- Never delete `/uploads/profiles` or execution-monitoring media unless explicitly authorized by the owner.

## 5. Post-Reset Verification Checklist

1. Confirm `users`, `roles`, `permissions`, `projects`, `project_work_categories`, and `user_project_assignments` counts match pre-reset counts exactly.
2. Confirm all cleared operational/financial tables have `0` rows.
3. Confirm `/api/health = 200`, authenticated login works, and all projects load with `0.00` works, `0.00` receipts, `0.00` available liquidity, and `0.00` liabilities.
4. Take a verified post-reset encrypted backup.
