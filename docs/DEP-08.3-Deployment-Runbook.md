# DEP-08.3 — EMG Owner-Controlled Immutable Production Deployment

This is the canonical production deployment procedure shared by Codex and Antigravity. It is a procedure, not an authorization: the owner must authorize the specific accepted release and production environment immediately before mutation.

## Operational reference

The successful 2026-12-05 PRO-02/PRO-03 rollout is the reference implementation of this procedure. Its evidence included application revision `10a8cf6b753782b3a8e14fc2e5b17d91ec516b8f`, 44 preserved migrations, unchanged business counts, encrypted pre/post-deployment backups, immutable images, application-only replacement, and preserved PostgreSQL and persistent volumes. Those values are historical evidence only; future deployments must discover the accepted SHA, image digests, backup timestamp, counts, and migration state dynamically.

## Canonical infrastructure

Discover and verify these values on every deployment; do not assume that a different host, release directory, or Compose file is equivalent.

| Item | Established reference |
|---|---|
| Hostname | `srv2193601` |
| IP | `2.24.154.82` |
| SSH user | `root` for the established one-time/root-based workflow |
| SSH port | `2222` (permanent verified port; port 22 is unavailable) |
| Domain | `https://emg-juzor.online` |
| Compose project | `emg-dep03b` |
| Database | `emg` |
| Compose file | `/opt/emg/releases/dep03b-20261124-01/docker-compose.prod.yml` |
| Environment file | `/opt/emg/.env` |
| Persistent image override | `/opt/emg/deploy-state/emg-dep03b-images.override.yml` |

The active Compose configuration may use the base Compose file plus the persistent image override. Verify the effective configuration before replacement. If the approved deployment helper cannot represent the active configuration faithfully, stop; do not silently omit an override, service, volume, network, port, or security setting.

## Authorized workstations

Detect the active workstation and verify its paths before using them:

| Workstation | Workspace | SSH key | Backup root |
|---|---|---|---|
| Main PC | `E:\mohabx_116\EMG-application` | `%USERPROFILE%\.ssh\emg_hostinger` | `E:\mohabx_116\EMG-backups` |
| Laptop | `D:\mohabx116\EMG-application` | `%USERPROFILE%\.ssh\emg_hostinger_laptop` | `D:\mohabx116\EMG-backups` |

GitHub `main` is the source of truth. Do not create another checkout, worktree, branch, or independent deployment procedure.

## SSH connectivity recovery

Use the established native Windows PowerShell SSH/SCP mechanism and workstation-specific identity (`%USERPROFILE%\.ssh\emg_hostinger` on Main PC; `%USERPROFILE%\.ssh\emg_hostinger_laptop` on Laptop) with strict host-key verification (`-o StrictHostKeyChecking=yes -o UserKnownHostsFile="$env:USERPROFILE\.ssh\known_hosts" -o IdentitiesOnly=yes -o BatchMode=yes`) and an explicit per-attempt timeout (`-o ConnectTimeout=15` plus an overall process timeout):

```powershell
ssh -p 2222 -o HostKeyAlias=2.24.154.82 -i "$env:USERPROFILE\.ssh\emg_hostinger" -o BatchMode=yes -o IdentitiesOnly=yes -o StrictHostKeyChecking=yes -o UserKnownHostsFile="$env:USERPROFILE\.ssh\known_hosts" -o ConnectTimeout=15 root@2.24.154.82 "whoami && hostname"
```

When SSH fails before preflight completes:

- **Distinguish protocol stages:** separate TCP port 22 reachability, SSH banner/key exchange (`SSH2_MSG_KEXINIT` / `SSH2_MSG_KEX_ECDH_REPLY`), and public-key authentication. A timeout during key exchange (`ssh_dispatch_run_fatal: Connection timed out` before `userauth`) is not an authentication or `ssh-agent` failure and cannot be resolved by regenerating keys or disabling host-key verification.
- **Reuse historical evidence and avoid redundant diagnostics:** check previous successful deployment records on the same workstation before repeating eliminated local checks. Do not run parallel/duplicate retry loops, rebuild published images, or speculate on unverified network/ISP causes.
- **Bounded retry policy:** because transient KEX timeouts on this host have historically resolved without configuration changes (e.g., 2026-12-05), run one single bounded retry loop (e.g., every 60 seconds for up to 15 minutes with strict host-key verification and per-attempt timeouts). Stop the retry loop immediately if SSH succeeds.
- **Authorized escalation:** if SSH remains unavailable after the bounded retry window and no authorized Hostinger management CLI/API or secondary authorized workstation is available locally, do not alter SSH config, ports, firewall rules, or VPN/tunnel settings, and do not restart SSH or reboot production without explicit authorization.
- **Owner intervention conditions:** stop with `DEPLOYMENT BLOCKED — NO PRODUCTION MUTATION` and request one concrete owner action: verify SSH connectivity from an interactive workstation session or inspect `srv2193601` read-only via the authorized Hostinger hPanel browser console (`systemctl status ssh`, `journalctl -u ssh -n 50`, system resources, and active connection limits). Once port `2222` is verified, use it for all SSH/SCP operations; do not change SSH configuration or firewall rules.

## Deployment modes

### Routine application deployment — manual owner acceptance

This is the normal path for an accepted code-only release:

1. Synchronize `main` using fast-forward-safe Git operations and verify the accepted source SHA.
2. Connect with the existing SSH key using strict host-key verification and verify the host fingerprint, hostname, current revision, Compose project, images, volumes, PostgreSQL identity, Caddy/HTTPS, and active configuration.
3. Verify the target Backend and Frontend images are immutable GHCR digest references whose OCI revision and `linux/amd64` architecture match the accepted SHA. Do not rebuild or use `latest`.
4. Create a fresh encrypted pre-deployment backup using the established backup process. It must contain the PostgreSQL dump, uploads, Data Protection keys, recovery configuration and deployment metadata as applicable.
5. Verify `COMPLETE` and `SHA256SUMS` on the VPS, independently transfer the complete encrypted set to the active workstation backup root, and verify every checksum locally. Preserve earlier backups.
6. Verify PostgreSQL password-authenticated readiness, disk/memory capacity, migration compatibility, `DATABASE_APPLY_MIGRATIONS=false`, and `SECURITY_BOOTSTRAP_ADMIN_ENABLED=false`.
7. Preserve the current persistent image override and rollback references. Update only the approved API and Frontend image references in the established override, retaining a timestamped rollback copy and the previous immutable digests. Pass the base Compose file and persistent override as separate `-f` arguments (or use the helper's `COMPOSE_OVERRIDE_FILE`); never feed a generated config with a different top-level project/network/volume identity to the helper.
8. Recreate only API and Frontend through the verified Compose configuration with `--no-deps --no-build --pull never`. Never recreate PostgreSQL, Caddy, or persistent volumes.
9. Verify exact running image digests and OCI revisions, health, HTTPS, CSRF, anonymous account/project protection, database identity, migration history, business counts, permissions, financial controls, uploads, Data Protection keys, SEO routes, and rollback state.
10. Create an encrypted post-deployment backup and independently verify its off-host copy.
11. Record authenticated application verification as `MANUAL OWNER ACCEPTANCE PENDING` until the owner verifies login and the authenticated application experience in the browser. Health `200`, CSRF `200`, or anonymous `401` is never authenticated acceptance.

Routine deployment does not request the owner’s personal application password, create a smoke account, create an `emg-deploy` Linux account, create temporary credential launchers, open a maintenance tunnel, or modify SSH/sudoers/firewall configuration.

### Optional strict automated authenticated acceptance

The existing `authenticated-acceptance.sh` and `deploy-approved-images.sh` remain available when the owner specifically authorizes strict automated authentication and protected credentials are already available through the approved secure mechanism. In that mode, the helper may require CSRF `200`, login `200`, and authenticated `/api/account/me` `200` before and after replacement. Never weaken or modify the helper to fake, bypass, or infer authentication. Clean temporary credentials and cookies after the complete deployment or rollback outcome.

### Separately authorized migration deployment

A deployment that changes database schema is a separate procedure and authorization. It must identify and review migrations, establish a recovery point and rollback/recovery plan, and obtain explicit owner approval. The routine code-only workflow must not enable automatic migrations, run migrations, bootstrap an admin, restore a database, or access `emg_restore`.

## Required preflight evidence

Use dynamic values for every release. At minimum record:

- accepted source SHA and exact Backend/Frontend image digests;
- strict SSH host-key verification and current production revision;
- effective Compose files, environment path, persistent override, and project identity;
- current API, Frontend, PostgreSQL, and Caddy container/service identities;
- PostgreSQL database name/version, password-authenticated readiness, and exact migration identifiers;
- PostgreSQL, uploads, and Data Protection volume identities;
- backup marker, manifest, artifact paths, age, server-side checksums, and off-host checksums;
- pre-deployment business counts and financial control totals;
- prior image references and the exact rollback override/state copy;
- migration/admin-bootstrap switch values.

Do not print secrets, `.env` values, passwords, tokens, cookies, private keys, or connection strings.

## Post-deployment acceptance

Verify, without synthetic production transactions:

- public HTTPS homepage and API health;
- CSRF endpoint and anonymous `401` for protected account and project endpoints;
- exact immutable running images and source revision;
- PostgreSQL identity, container, migration history, and all persistent volumes unchanged;
- business counts, financial controls, users, projects, permissions, uploads and Data Protection keys preserved;
- Caddy, HTTPS, sitemap and robots routes preserved;
- no migration errors, crash loops, unexpected authorization failures, or unexpected `5xx` responses;
- post-deployment encrypted backup and independent off-host checksum verification;
- manual owner browser acceptance, recorded separately from automated checks.

## Application-only rollback

If health or integrity fails after application replacement, keep PostgreSQL and business writes protected as appropriate and use the established application-only rollback procedure or restore the timestamped persistent override backup. Roll back only the Backend and Frontend immutable image references after verifying the previous images are available. Re-run health and security checks, and record manual owner acceptance separately.

Never automatically downgrade migrations, restore PostgreSQL, delete volumes, run `docker compose down -v`, or modify historical financial data. If application-only rollback cannot be verified, stop and preserve evidence for owner/infrastructure review.

## PRO-07.4 deployment recovery note

For release `9bf3ecb786abafc1c9a3f07995f6ce55f0a5e4fd`, the original backend digest did not contain migration `20261207085215_SupplierMaterialReservations`. The corrected official GHCR backend digest was `sha256:1fc7d08a492418a0ff4e238d5df0ba52ea1e6f3d0646a3ad3f91f4f07b2d9259`; the validated frontend digest was `sha256:2653ca97277233d52f091016983a33eb5bf6b9404120b89999d40576b7f2dd2c`.

The deployment helper's first attempt aborted because a generated Compose file retained the release-directory identity (`dep03b-20261124-01`) while the requested project was `emg-dep03b`, causing network/volume identity mismatches. The helper now accepts `COMPOSE_OVERRIDE_FILE` and always uses the canonical project plus separate base/override files. Its application-only `--no-deps` path cannot recreate PostgreSQL or Caddy; this is covered by the disposable deployment safety smoke test.

During the migration invocation, Compose recreated the PostgreSQL container while reusing the original `emg-dep03b_emg_postgres_data` volume. The container identity changed, but the database remained available/healthy after the command, the volume name was preserved, and counts remained 41 projects, 16 users, 4 supplier payments and 1 contractor payment. Future migration execution must use a controlled migration container/network invocation that does not recreate the managed PostgreSQL or Caddy services.

## Final statuses

- `PRO-02 + PRO-03 — LIVE IN PRODUCTION` only after all required automated checks and owner acceptance required by the selected mode are complete.
- `DEPLOYMENT FAILED — ROLLBACK COMPLETED` only when an application-only rollback was completed and verified.
- `DEPLOYMENT BLOCKED — NO PRODUCTION MUTATION` when a preflight or authorization gate fails before replacement.
- When routine deployment has completed technically but manual owner browser acceptance is pending, report the running release and explicitly keep final acceptance pending; do not call it authenticated acceptance or claim LIVE prematurely.
