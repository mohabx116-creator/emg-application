# ORABY-REBUILD — ROLLBACK & RECOVERY PLAN (PHASE 1.1)

## 1. Verified Recovery Points (Executed 2026-12-09)
- **Pre-Rebuild Encrypted Backup (`emg-20261209T132932+0200`):**
  - VPS: `/opt/emg/backups/manual/emg-20261209T132932+0200` (`COMPLETE` + `SHA256SUMS` OK)
  - Off-Host: `E:\mohabx_116\EMG-backups\manual\emg-20261209T132932+0200` (all 4 local SHA-256 verified):
    - `emg.dataprotection.tar.gz.age`: `1A2BD927729FE8520A254D281F89D6911A5C59C853EC91E44C6B64632E32C329`
    - `emg.postgres.dump.age`: `BB538CFBB623DCEE5685A320AE1A9CAA8F6B467D87925D7120666FF174404376`
    - `emg.recovery-config.tar.gz.age`: `B427510CAD8CCCFFCBEE4B8BE515ECDBE99DC1AB14D8EE789C10A1B98C64D04A`
    - `emg.uploads.tar.gz.age`: `9171CAC75500A16E3BE2EB75D64C1A5AFBC3BF6DEC1E7D01947EDEFDF59D05D4`
- **Post-Rebuild Encrypted Backup (`emg-20261209T133933+0200`):**
  - VPS: `/opt/emg/backups/manual/emg-20261209T133933+0200` (`COMPLETE` + `SHA256SUMS` OK)
  - Off-Host: `E:\mohabx_116\EMG-backups\manual\emg-20261209T133933+0200` (all 4 local SHA-256 verified):
    - `emg.dataprotection.tar.gz.age`: `44ED5C0E3C75FE07B4FE24A96D5E86C08052878D672288203C549EB807E1F7C0`
    - `emg.postgres.dump.age`: `D912DCEEA12FEEE2BADFB31A9CAE788370DC9CD87E7853FBA4F3766911FDED09`
    - `emg.recovery-config.tar.gz.age`: `7D635FB516A314EA716AF5033398ABA189944601C6D2C6F6662A70205AB5B094`
    - `emg.uploads.tar.gz.age`: `D5C26D0570FC136B36A550D7097A1767CA4B6D92EDD2158A0F94BEC6FC94E775`

## 2. Failure During Phase-2 SQL Execution (Automatic Zero-Impact Rollback)
- Because all Phase-2 database mutations run inside a **single `SERIALIZABLE` transaction**, any SQL error, constraint violation, or assertion failure triggers an immediate automatic `ROLLBACK;` leaving LIVE PostgreSQL 100% untouched (and file cleanup does not run until after `COMMIT` succeeds).
- **Verified in PG16 QA (Phase 1.1):** Intentional transaction rollback test confirmed `OfficeSharePercentage` remained `5.00%`, zero new contractors/suppliers persisted, and all pre-rebuild Project 84 rows and attachments `#93..#99` remained 100% intact.

## 3. Post-Commit Rollback (Explicit Owner Authorization Required)
If post-rebuild verification fails or the owner requests reverting to the pre-rebuild state:
1. Stop `emg-dep03b-api-1` briefly to prevent concurrent writes.
2. Decrypt `emg.postgres.dump.age` into a temporary recovery stream using the authorized age key on `srv2193601` and restore `emg` database (or restore only Project 84 rows + newly added unused parties if other projects had concurrent writes — never overwrite other projects' newer writes silently!).
3. Restore the 7 removed files from `emg.uploads.tar.gz.age` if needed.
4. Restart `emg-dep03b-api-1` and verify health (`200`), control counts, and Project 84 pre-rebuild state (`OfficeSharePercentage = 5.00%`, `15` `site_movements`, `1` cancelled `site_movement_settlements`, `28` `finishing_records`, `0` P84 `supplier_payments`/`contractor_payments`, `8` `advance_payments`, `33` `advance_allocations`, `7` legacy attachments `#93..#99`).
5. **Never execute automatic database restores without explicit owner authorization.**
