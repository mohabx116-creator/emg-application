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
- Use the permanent verified SSH port `2222` for `srv2193601` when port 22 is unavailable, with strict host verification and the established root key.
- Use only verified immutable Backend and Frontend image digests from the accepted source revision. Never deploy `latest`, rebuild ad hoc production images, or replace PostgreSQL, Caddy, or persistent volumes.
- Require a fresh, encrypted, checksum-verified recovery point with an off-host copy before application replacement. Never access `emg_restore`.
- Follow the runbook’s selected authentication mode. Routine deployment does not request personal application credentials: verify HTTPS, health, CSRF, and anonymous protected-route responses, then record authenticated application verification as `MANUAL OWNER ACCEPTANCE PENDING` until the owner verifies login in the browser. The strict automated authenticated helper is an optional separately authorized mode when protected credentials are already available. A health response, CSRF `200`, or anonymous `401` alone is never authenticated acceptance.
- Preserve migration-disabled and admin-bootstrap-disabled settings unless a separately authorized migration procedure says otherwise. Do not run destructive migrations or modify business data during an application-only rollout.
- Use the approved Compose/deployment mechanism, replace only the application services, retain the prior immutable image references, and verify rollback readiness before declaring success.
- When production uses a persistent image override, pass it to the helper as a separate Compose file through `COMPOSE_OVERRIDE_FILE`; never use a generated config whose project, network or volume identity differs from `emg-dep03b`. The application replacement must use `--no-deps` and must not recreate PostgreSQL or Caddy.
- On any failed preflight or post-deployment gate, stop safely. If application-only rollback is authorized and safe, use the canonical rollback procedure; never downgrade or restore the database automatically.
- Return evidence for every gate and use a blocked/failed status rather than claiming LIVE when any required acceptance is missing.

## Deployment modes

- Routine code-only deployment: persistent Compose image override, API/Frontend-only replacement, encrypted pre/post backups, security and data-preservation checks, and manual owner browser acceptance.
- Optional strict automated authentication: use the existing helper without weakening or bypassing it and only when the owner specifically authorizes it and protected credentials are available.
- Migration deployment: separate owner authorization and procedure; never enable migrations as part of routine deployment.

## SSH connectivity recovery

Follow the **SSH connectivity recovery** section in [`docs/DEP-08.3-Deployment-Runbook.md`](../../../docs/DEP-08.3-Deployment-Runbook.md): use the native Windows PowerShell SSH mechanism with the workstation-specific identity and strict host-key verification, distinguish TCP vs. SSH key-exchange vs. authentication failures, reuse historical deployment evidence without repeating eliminated diagnostics, run a single bounded retry policy with per-attempt timeouts, and escalate to authorized read-only server-console inspection or owner intervention rather than modifying SSH, firewall, or network/VPN settings without authorization.

## Scope boundary

This skill governs operational deployment only. It does not authorize production access, deployment, migrations, credential collection, source changes, or release approval by itself; those remain explicit owner decisions governed by the canonical runbook.
