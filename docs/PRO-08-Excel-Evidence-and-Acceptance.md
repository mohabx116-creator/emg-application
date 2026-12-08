# PRO-08 Excel Evidence and Acceptance

## Available original evidence

The current workspace contains one original workbook, read-only:

`docs/اعمال المواقع/للصناعات ق315 منطقه الصناعيه ال710 اسلام عدوي.xlsx`

Its workbook XML contains the sheets `اعمال الحفر`, `اعمال الخرسانات`, `اعمال توريد الحديد`, `خاص باعمال الموقع`, `دفعات تحت الحساب`, `كشف حساب نهائي`, `حساب المباني`, `المحاره` and `مرفقات`.

The separately named historical files `191.xlsx`, `Q315` and `عرابي.xlsx` were not present in this checkout. Complete historical workbook parity is therefore not certified.

## Inspected funding sheet evidence

The available workbook's `دفعات تحت الحساب` sheet was inspected from the stored worksheet XML. Stored values and formulas were kept separate:

| Cell | Stored value | Formula | Interpretation |
|---|---:|---|---|
| `N22` | `95000` | none | Existing workbook funding-schedule value. |
| `J148` | `9936400` | `SUM(B148:I148)` | Allocation row total. |
| `K151` | `10300020` | `SUM(K4:K149)` | Main payment schedule total. |
| `O150` | `7985420` | `SUM(N5:N149)` | Independent schedule total; not additional funding without a source link. |
| `Q150` | `18056` | `SUM(O5:O149)` | Independent USD schedule; isolated from EGP. |
| `M19`, `O22` | unavailable in this workbook copy | unavailable | Not inferred or replaced with zero. |

The known historical audit references for workbook 191 and the Q315 workbook remain unavailable until those source files are supplied. Broken or absent formulas are not treated as accounting evidence.

## Implemented reconciliation rule

The API ledger and all allocation summaries count only active (`فعّال`) allocations. Cancelling an allocation releases attribution only; it does not create cash, funding, expense or payment. The focused regression fixture verifies a 100 EGP receipt with a 30 EGP active and 20 EGP cancelled allocation returns:

- active allocated: 30 EGP;
- unallocated capacity: 70 EGP;
- due from payer: 0 EGP;
- physical cash: unchanged.

## Acceptance status

Focused backend test: `AdvanceAllocationIntegrityTests` — 3 passed, 0 failed, 0 skipped. The disposable PostgreSQL concurrency test remains environment-gated when `EMG_P0_TEST_POSTGRES` is absent and is not counted as passed here. Full PRO-08 funding/custody/reservation acceptance and new Excel exports require a dedicated disposable PostgreSQL campaign and are not claimed by this document.

The backend ledger now exposes additive per-currency liquidity details from the existing final-account and confirmed-custody readers, including active allocations, unallocated capacity, office/engineer cash, restricted reservation balance and historical warnings. No workbook cell meaning was changed.

PRO-08.3 correction note: portfolio aggregation now preserves `Liquidity` and nullable unknowns instead of constructing empty aggregate objects. Effective settlements are calculated separately from physical outgoing custody payments; reservation delivery amounts are used for effective settlement while the reservation funding payment remains an actual outgoing movement.
