---
name: emg-production-deployment
description: Execute authorized EMG production deployments, hotfix rollouts, release verification, encrypted backups and application-only rollback. Use when the owner asks to publish, deploy, update production, ننشر, انشر, or ارفع على اللايف.
---

# EMG Production Deployment

Use this skill for an explicitly authorized EMG production deployment or rollback request. It is shared by Codex and Antigravity; both agents follow the same repository-managed protocol.

## Canonical procedure

Read and follow the complete canonical runbook before any production mutation:

- [`docs/DEP-08.3-Deployment-Runbook.md`](../../../docs/DEP-08.3-Deployment-Runbook.md)

The runbook is the single source of truth for environment discovery, accepted release verification, immutable image checks, encrypted backup evidence, authentication acceptance, Compose execution, health checks, post-deployment reconciliation, cleanup, and application-only rollback. Do not duplicate its commands here or invent a second deployment workflow.

## Required behavior

- Require explicit owner authorization for the specific production release.
- Work from the canonical `main` checkout and verify the accepted SHA, remote ancestry, live production identity, Compose project, volumes, and current image digests before mutation.
- Use only verified immutable Backend and Frontend image digests from the accepted source revision. Never deploy `latest`, rebuild ad hoc production images, or replace PostgreSQL, Caddy, or persistent volumes.
- Require a fresh, encrypted, checksum-verified recovery point with an off-host copy before application replacement. Never access `emg_restore`.
- Perform the runbook’s authentication contract and health checks. A health response or anonymous `401` alone is not authenticated acceptance; if the owner chooses manual acceptance, record it explicitly as pending until the owner verifies it.
- Preserve migration-disabled and admin-bootstrap-disabled settings unless a separately authorized migration procedure says otherwise. Do not run destructive migrations or modify business data during an application-only rollout.
- Use the approved Compose/deployment mechanism, replace only the application services, retain the prior immutable image references, and verify rollback readiness before declaring success.
- On any failed preflight or post-deployment gate, stop safely. If application-only rollback is authorized and safe, use the canonical rollback procedure; never downgrade or restore the database automatically.
- Return evidence for every gate and use a blocked/failed status rather than claiming LIVE when any required acceptance is missing.

## Scope boundary

This skill governs operational deployment only. It does not authorize production access, deployment, migrations, credential collection, source changes, or release approval by itself; those remain explicit owner decisions governed by the canonical runbook.
