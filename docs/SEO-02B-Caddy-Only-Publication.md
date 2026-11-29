# EMG SEO-02B — Caddy-Only Publication Record

Execution date: 2026-11-29 (UTC)

This record documents the owner-authorized isolated publication of the committed
SEO static assets. No application container was replaced or restarted, no
database write was made, and no migration was applied.

## Production baseline

- Stack: `emg-dep03b`
- Frontend container: `d1dfa60d9440`, image digest
  `sha256:d33e019dc21b19bc57c5eca23195296491a3fba896e26f661a1d361784ca4753`,
  source `465cdbb08e1d7bef3dbab43833a0a279f9889b4b`
- Backend container: `44ea78b74d37`, image digest
  `sha256:2593f3731a5e576459381dd03cec9133cd56a1e0b08464612769c3df3e7ff1b2`,
  source `d8489fe15328999d1d5c355b6fa176bfb342db91`
- PostgreSQL: database `emg`, user `emg`, schema `public`, PostgreSQL `16.16`
- Applied EF migration IDs exactly matched the first 31 migration IDs in the
  current source. The two later current-main migrations remain unapplied:
  `20261129185131_SiteMovementSettlements` and
  `20261129212410_ContractorPaymentLifecycle`.

## Publication procedure

The committed files were copied to `/opt/emg/seo-public` with these verified
SHA-256 values:

```text
C6BAE0504C0270CA4B0A45BA5492EA24F8754F42132768202CBE3CA3849B3534  sitemap.xml
F22425FABD581E2D04EC698B61ADACC980C340B249C8A8605DD3A87C33B0DBE3  robots.txt
```

The active Caddy configuration was backed up before activation:

```text
/etc/caddy/Caddyfile.seo-02b-backup-20261129T225622Z
SHA-256: 6745dcd6c49fa5465ca4bd178908a3d05782f6b040b990a17b8828a73608e06c
```

The dedicated directory uses root ownership with only the `caddy` group able
to traverse/read it: `/opt/emg` `0710`, `/opt/emg/seo-public` `0750`, and both
files `0640`. The existing `/opt/emg` directory was not made world-readable.

Caddy now serves only `/sitemap.xml` and `/robots.txt` directly from that
directory. All non-public paths, including unlisted paths, receive:

```text
X-Robots-Tag: noindex, nofollow, noarchive
```

Public homepage and required static assets remain excluded from that header.
The existing API, profile-image proxy rules, TLS handling, and application
reverse proxy were preserved. Caddy was validated and gracefully reloaded;
application containers were not restarted.

## Production verification

Passed from the VPS after reload:

- `/` — HTTP 200, no `X-Robots-Tag`
- `/sitemap.xml` — HTTP 200, `text/xml`, valid XML, homepage only
- `/robots.txt` — HTTP 200, `text/plain`, correct sitemap reference
- `/login`, `/emg/dashboard`, `/account/password-change`, and an unlisted
  private path — HTTP 200 shell with `X-Robots-Tag`
- `/api/health` — HTTP 200
- Unauthenticated `/api/account/me` — HTTP 401
- Container IDs, image digests, and start times unchanged
- PostgreSQL migration history unchanged and exactly matched the baseline

An owner-authorized authenticated `/api/account/me` acceptance could not be
executed because `/run/emg-deploy/auth.cookies` is absent. Creating a fresh
session would require credentials and would write authentication state, which
was outside this no-database-write execution. This item remains pending owner
verification.

## Rollback

```bash
sudo cp /etc/caddy/Caddyfile.seo-02b-backup-20261129T225622Z /etc/caddy/Caddyfile
sudo caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile
sudo systemctl reload caddy
```

The static directory can remain inaccessible through Caddy after rollback or
be removed separately under owner approval. Do not restart the application
containers or touch PostgreSQL for this rollback.
