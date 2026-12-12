# PHASE 3 — TARGET ACCOUNTING RULES & CANONICAL FLOW MODEL
## Owner Funding Distribution as Actual Settlement (No Party Reservations)

> **Status (2026-12-12): SUPERSEDED BY REF-01 (Owner-Approved Pooled Project Financial Core).**
> - **Superseded rules:** Receipt-specific settlement allocation (`AdvancePaymentId`-bounded settlement capacity, manual receipt selection, and `AdvanceAllocations` workflows) and active engineer financial custody (`ReceivingCustody = 'engineer'`, `PaymentSource = 'مهندس'`, custody designations/transfers/balances) are **RETIRED** under REF-01.
> - **Current authoritative model:** Pooled project funding per `(ProjectId, Currency)` where `AvailableLiquidity = TotalOwnerReceipts + ActualProjectRefunds - ActualOfficeSpending`, only two active payment sources (`مكتب` / `من دفعات المشروع` and `مالك مباشر` / `دفع المالك مباشرة` on original fully paid work operations only), and `SupplierMaterialReservations` remains strictly protected and locked.
> - **Historical preservation:** The original PHASE-03 specification below is preserved verbatim as historical audit evidence. Do not execute the old PHASE-03 production release; see `docs/EMG-ChatGPT-Handoff.md` (REF-01 checkpoint).
> - **Strict Exclusion (unchanged):** Existing `SupplierMaterialReservations` (iron/material reservations) remain 100% untouched and out of scope.

---

## 1. Mandatory Accounting Invariants

1. **Project-Owned Receipts:** Every `AdvancePayment` (`Status = 'مرحّل'`) belongs to its `ProjectId` and `Currency` (`EGP` or `USD`), and enters either `office` custody or an active custodian `engineer`'s custody.
2. **Single Recognition:** Each owner receipt is recognized **exactly once** in `TotalIncoming` (owner funding) and in its receiving custody (`OfficeCash` or `EngineerCash`). Distributing/settling from a receipt **never** creates a second receipt or a new work expense.
3. **Allocation = Actual Settlement (Not Reservation):**
   - Distributing amount $A > 0$ from `AdvancePayment` $R$ to a **Supplier obligation**, **Contractor obligation**, or **Partyless operational obligation** executes a **single atomic transaction** that:
     1. Creates the canonical actual settlement row (`SupplierPayment`, `ContractorPayment`, or `SiteMovementSettlement`) with `AdvancePaymentId = R.Id`, `PaymentSource = (R.ReceivingCustody == 'engineer' ? 'مهندس' : 'مكتب')`, `PayingCustodianId = R.ReceivingCustodianId`, `Amount = A`, `Currency = R.Currency`, `Status = 'مرحّل'`.
     2. Creates the paired traceable `AdvanceAllocation` row (`AdvancePaymentId = R.Id`, `Amount = A`, `AccountCategory = <obligation's canonical section>`, linked to the created `SupplierPaymentId` / `ContractorPaymentId` / `SiteMovementSettlementId` and `SourceEntityType`/`SourceEntityId`).
   - **Immediate Accounting Effect:**
     - Party/obligation remaining balance drops by $A$ immediately.
     - Receipt $R$'s remaining unspent balance drops by $A$ immediately.
     - Office (or Engineer) custody cash drops by $A$ immediately.
     - `ActualOutgoingPayments` increases by $A$ immediately.
     - **Zero artificial reserved balance** is created or retained for any supplier or contractor.
4. **Many-to-Many Receipt ↔ Obligation Traceability:**
   - One receipt $R$ may fund $1..N$ settlements across different suppliers, contractors, and operational obligations, provided $\sum A_i \le R.\text{Amount}$.
   - One obligation $O$ (or party balance) may be settled by $1..M$ separate settlements from different receipts, provided $\sum A_j \le O.\text{RemainingAmount}$.
5. **Partial & Full Settlements:** Any $0 < A \le \min(R.\text{Remaining}, O.\text{Remaining})$ is valid; partial settlements never force settling the full obligation or exhausting the full receipt.
6. **Strict Overpayment & Over-Allocation Prevention:** Server-side `SERIALIZABLE` / row-locked validation rejects any settlement where $A > R.\text{Remaining}$ OR $A > O.\text{Remaining}$ OR currency mismatches OR custody is insufficient (for engineer custody).
7. **Direct-Owner Payments Unchanged:** A payment with `PaymentSource = 'مالك مباشر'` has `AdvancePaymentId = NULL`, increases `TotalIncoming` (owner funding) directly, reduces party liability directly, and **never** increases or decreases `OfficeCash` or `EngineerCash`.
8. **Separation of Concepts Preserved:** Works (`TotalOutgoing`), Owner Funding (`TotalIncoming`), Supplier Liabilities, Contractor Liabilities, Actual Settlements, Office Custody, Engineer Custody, Office Share (`TotalOutgoing × OfficeSharePercentage`), and Client Balance (`TotalIncoming - TotalOutgoing`) remain strictly distinct server-calculated metrics.
9. **Reversal / Cancellation Symmetry:** Cancelling a receipt-funded settlement (with mandatory reason) atomically marks BOTH the settlement payment (`SupplierPayment`/`ContractorPayment`/`SiteMovementSettlement`) AND its paired `AdvanceAllocation` as `ملغى` with immutable `WorkflowAction` + `SecurityAuditLog`, restoring both the obligation's remaining balance, the receipt's available balance, and custody cash — while keeping the parent `AdvancePayment` receipt intact.
10. **Historical Compatibility:** Legacy `AdvanceAllocations` (including Oraby Project 84 historical section allocations and historical Excel imports) where `SupplierPaymentId IS NULL AND ContractorPaymentId IS NULL AND SiteMovementSettlementId IS NULL` continue to be honored in `IncomingByCategory` without double-counting cash or breaking historical balances.

---

## 2. Complete Accounting Flow Diagram

```mermaid
flowchart TD
    OWNER["Owner / Client"] -->|"1. Funds Project (Receipt R)"| ADV["advance_payments<br/>(Status='مرحّل', ReceivingCustody='office'|'engineer')"]
    ADV -->|"+Amount"| FUNDING["TotalIncoming (Owner Funding)"]
    ADV -->|"+Amount"| CUSTODY["OfficeCash / EngineerCash"]

    WORK["Operational Work Posted<br/>(site_movements / finishing / concrete / excavation / steel / supply)"] -->|"+TotalAmount"| WORKS["TotalOutgoing (Project Works)"]
    WORK -->|"+TotalAmount"| LIAB["Party / Obligation Liability<br/>(Supplier / Contractor / Partyless)"]
    WORKS -->|"× OfficeShare%"| FEE["Office Share Entitlement"]

    ADV -->|"2. Atomic Receipt-Funded Settlement<br/>(0 < A <= min(Receipt.Rem, Obligation.Rem))"| TX["SERIALIZABLE Transaction<br/>(Row-lock Receipt + Project Advisory Lock)"]

    TX -->|"Creates Actual Payment<br/>(AdvancePaymentId = R.Id)"| PAY{"Target Kind"}
    PAY -->|"Supplier"| SP["supplier_payments<br/>(Status='مرحّل', AdvancePaymentId=R.Id)"]
    PAY -->|"Contractor"| CP["contractor_payments<br/>(Status='مرحّل', AdvancePaymentId=R.Id)"]
    PAY -->|"Partyless"| SMS["site_movement_settlements<br/>(Status='مرحّل', AdvancePaymentId=R.Id)"]

    TX -->|"Creates Paired Traceability Link"| ALLOC["advance_allocations<br/>(AdvancePaymentId=R.Id,<br/>SupplierPaymentId / ContractorPaymentId / SiteMovementSettlementId)"]

    SP & CP & SMS -->|"-A"| LIAB
    SP & CP & SMS -->|"-A"| CUSTODY
    ALLOC -->|"-A"| RREM["Receipt Available Balance"]

    OWNER -.->|"Direct Owner Payment<br/>(PaymentSource='مالك مباشر', AdvancePaymentId=NULL)"| DIRECT["Direct Settlement<br/>(+TotalIncoming, -Liability, Custody UNCHANGED)"]

    RES["SupplierMaterialReservations<br/>(STRICTLY EXCLUDED / UNCHANGED)"]
    style RES fill:#f5f5f5,stroke:#999,stroke-dasharray: 5 5
```

```mermaid
sequenceDiagram
    actor User as Authorized User
    participant API as AdvancesController
    participant SVC as AdvancesService (Settlement)
    participant DB as PostgreSQL (SERIALIZABLE)

    User->>API: POST /api/advances/{receiptId}/settlements<br/>(targetType, targetId, amount, date, method, notes)
    API->>SVC: SettleFromAdvanceAsync(...)
    SVC->>DB: BEGIN + Row-lock advance_payments (FOR UPDATE)<br/>+ pg_advisory_xact_lock(projectId)
    SVC->>DB: Validate receipt remaining >= amount<br/>Validate obligation remaining >= amount<br/>Validate currency match & custody
    SVC->>DB: INSERT SupplierPayment / ContractorPayment / SiteMovementSettlement<br/>(AdvancePaymentId = receiptId, Status = 'مرحّل')
    SVC->>DB: INSERT AdvanceAllocation<br/>(AdvancePaymentId = receiptId, linked PaymentId, Status = 'فعّال')
    SVC->>DB: INSERT WorkflowAction + SecurityAuditLog
    SVC->>DB: COMMIT
    SVC-->>User: 200 OK (Updated Receipt Balance, Payment Summary, Updated Liability)
```

---

## 3. Complete Numeric Verification — Mandatory 500,000 EGP Scenario

### Initial State (Works Posted + 3 Owner Receipts Received)
- **Project Works (`TotalOutgoing`):** `100,000 + 80,000 + 120,000 + 70,000` = **`370,000 EGP`**
  - Supplier A: `100,000 EGP` remaining
  - Supplier B: `80,000 EGP` remaining
  - Contractor A: `120,000 EGP` remaining
  - Contractor B: `70,000 EGP` remaining
- **Owner Receipts (`TotalIncoming`, all `office` custody):**
  - Receipt 1 (`R1`): `200,000 EGP` (available `200,000`)
  - Receipt 2 (`R2`): `150,000 EGP` (available `150,000`)
  - Receipt 3 (`R3`): `150,000 EGP` (available `150,000`)
  - **Total Funding:** **`500,000 EGP`** | **Office Cash:** **`500,000 EGP`** | **Client Balance:** **`+130,000 EGP`**

### Step-by-Step Settlement Execution

| Step | Receipt | Target Party | Settlement Amount | Payment Row Created | R1 Rem | R2 Rem | R3 Rem | Sup A Rem | Sup B Rem | Con A Rem | Con B Rem | Office Cash |
|---:|---|---|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 0 | — | Initial State | `0` | — | `200,000` | `150,000` | `150,000` | `100,000` | `80,000` | `120,000` | `70,000` | `500,000` |
| 1 | `R1` | Supplier A (partial) | `30,000` | `SP#1 (Adv=R1)` | `170,000` | `150,000` | `150,000` | `70,000` | `80,000` | `120,000` | `70,000` | `470,000` |
| 2 | `R1` | Supplier B (full) | `80,000` | `SP#2 (Adv=R1)` | `90,000` | `150,000` | `150,000` | `70,000` | **`0`** | `120,000` | `70,000` | `390,000` |
| 3 | `R1` | Contractor A (partial) | `90,000` | `CP#1 (Adv=R1)` | **`0`** | `150,000` | `150,000` | `70,000` | `0` | `30,000` | `70,000` | `300,000` |
| 4 | `R2` | Supplier A (partial) | `40,000` | `SP#3 (Adv=R2)` | `0` | `110,000` | `150,000` | `30,000` | `0` | `30,000` | `70,000` | `260,000` |
| 5 | `R2` | Contractor A (final) | `30,000` | `CP#2 (Adv=R2)` | `0` | `80,000` | `150,000` | `30,000` | `0` | **`0`** | `70,000` | `230,000` |
| 6 | `R2` | Contractor B (full) | `70,000` | `CP#3 (Adv=R2)` | `0` | `10,000` | `150,000` | `30,000` | `0` | `0` | **`0`** | `160,000` |
| 7 | `R3` | Supplier A (final) | `30,000` | `SP#4 (Adv=R3)` | `0` | `10,000` | `120,000` | **`0`** | **`0`** | **`0`** | **`0`** | **`130,000`** |

### Final Reconciliation Proof (After Step 7)
- **Total Works:** `370,000 EGP` (unchanged)
- **Total Owner Funding:** `500,000 EGP` (recognized once; zero duplicate receipts)
- **Total Actual Settlements:** `30k + 80k + 90k + 40k + 30k + 70k + 30k` = **`370,000 EGP`** (`180,000` SupplierPayments + `190,000` ContractorPayments)
- **Supplier A / Supplier B / Contractor A / Contractor B Remaining:** **`0` / `0` / `0` / `0`**
- **Artificial Party-Reserved Balances:** **`0`**
- **Unspent Receipt Balances:** `R1 = 0`, `R2 = 10,000`, `R3 = 120,000` → Sum = **`130,000 EGP`**
- **Office Custody Cash (`500,000 - 370,000`):** **`130,000 EGP`** (exact 1:1 parity with sum of unspent receipt balances!)
- **Client Accounting Balance (`500,000 - 370,000`):** **`+130,000 EGP`**
- **Traceability:** Supplier A's `100,000` settlement traces to `R1 (30k)` + `R2 (40k)` + `R3 (30k)`; Contractor A's `120,000` traces to `R1 (90k)` + `R2 (30k)`; every receipt traces to its exact child payments.
