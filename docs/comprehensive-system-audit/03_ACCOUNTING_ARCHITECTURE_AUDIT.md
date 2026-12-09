# 03 — تدقيق البنية المحاسبية ومصادر الحقيقة (Accounting Architecture Audit)

## 1. جدول مصادر الحقيقة المحاسبية المعيارية

| القيمة المحاسبية | المصدر المعياري الحالي (Authoritative Source) | المستهلكون الحاليون | هل توجد حسابات مكررة؟ | التوصية |
|---|---|---|---|---|
| **تسويات الموردين الفعالة** | `SuppliersService.GetObligationsAsync` (`BackEnd/.../SuppliersService.cs:248`) | `AdvancesService.ReadCanonicalPartyLiquidityAsync`, `PartyAccountsController` | **نعم جزئيًا:** `ReportsService.FinishingProjection.cs` (`LoadExplicitLineSettlementsAsync`) يعيد استعلام `SupplierPayments` و`FinancialResolutions` يدويًا ويغفل `SourceEntityType/SourceEntityId` و`reallocation`. | **إعادة استخدام** قواعد `SuppliersService` أو توحيد مساعد مشترك واحد. |
| **الالتزامات المستحقة للموردين** | `SuppliersService.GetObligationsAsync` (`RemainingAmount`) | `AdvancesService.ReadCanonicalPartyLiquidityAsync`, `FinishingWorkbookProjection` (مستوى العملة) | لا على مستوى العملة؛ القسم في `FinishingProjection` ما زال `0m`. | **إعادة استخدام** (2B.2D). |
| **تسويات المقاولين الفعالة** | `ContractorStatementService.GetContractorsAsync` + `ContractorSourcePayments.EffectiveAmountAsync` (`ContractorSourcePayments.cs:14`) | `AdvancesService.ReadCanonicalPartyLiquidityAsync`, `PartyAccountsController` | **غائبة** عن `LoadExplicitLineSettlementsAsync` في `FinishingProjection`. | **إعادة استخدام** `ContractorSourcePayments`. |
| **تمويل المالك (الإيصالات + المباشر)** | `FinalAccountsService.GetAsync` + `AdvancesService.GetLedgerAsync` + `ReadDirectOwnerStatementRowsAsync` | شاشة الدفعات، كشف الحساب النهائي، `FinishingWorkbookProjection` | لا — `FinishingWorkbookProjection` يعيد استخدام `ledger` و`report.FinalAccount` مباشرة. | **الإبقاء وإعادة الاستخدام**. |
| **عهدة المكتب (`OfficeCash`)** | `FinalAccountsService.GetAsync` (`ConfirmedCashMovements.ConfirmedOfficePosition`) + `CustodyTransferReader` | `AdvancesService.GetLedgerAsync`, `FinishingWorkbookProjection` | لا. | **الإبقاء وإعادة الاستخدام**. |
| **عهدة المهندسين (`EngineerCash` / `EngineerCustodyPositions`)** | `FinalAccountsService.GetAsync` (`ConfirmedEngineerPosition`, `EngineerCustodyPositions`) | `AdvancesService.GetLedgerAsync`, `FinishingWorkbookProjection` | لا. | **الإبقاء وإعادة الاستخدام**. |
| **رصيد حجز الخامات المقيد** | `AdvancesService.GetLedgerAsync` (`SupplierMaterialReservations.RemainingFundedAmount` حيث `Status == "فعّال"`) | `AdvancesService.GetLedgerAsync`, `FinishingWorkbookProjection`, `PartyAccountsController` | لا. | **الإبقاء وإعادة الاستخدام**. |
| **الرصيد المحاسبي للعميل** | `FinalAccountsService.GetAsync` (`Currencies[*].CashBalance`, يحترم `HistoricalFundingUnknown`) | كل الشاشات والتقارير و`FinishingWorkbookProjection` | لا. | **الإبقاء وإعادة الاستخدام**. |
| **استحقاق ومدفوعات نسبة المكتب** | `FinalAccountsService.GetAsync` (`OfficeFee`, `OfficeAllocatedFunding`, `OfficeActualPayments`, `OfficeOutstandingAfterActual`) | `AdvancesService.GetLedgerAsync`, `FinishingWorkbookProjection` | لا (تم تصحيح خلط المخصّص بالمدفوع الفعلي في PRO-08.4). | **الإبقاء وإعادة الاستخدام**. |
| **الحركات النقدية الفعلية** | `FinalAccountsService.GetAsync` (`ConfirmedCashMovements`) + `PartyAccountsController.ProjectAccount` (`CashEffect`) | `AdvancesService.GetLedgerAsync`, `PartyAccountsController` | لا. | **الإبقاء وإعادة الاستخدام**. |

---

## 2. نتائج الفحوص الـ 10 المحاسبية الحرجة

1. **عدم خصم استردادات وأرصدة الموردين مرتين:** **سليم في `SuppliersService` و`PartyAccountsController`**, لكن `LoadExplicitLineSettlementsAsync` في `FinishingProjection` لا يغطي `SourceEntityType` ولا `reallocation`.
2. **عدم خصم العكس (`reversal`) مرة ثانية:** **سليم** — `FinancialResolutionService.ReverseSourceAsync` يغيّر حالة الدفع الأصلي إلى `"ملغى"`، وكل القراءات تستبعد `"ملغى"` وتخصم فقط `refund` و`credit`.
3. **إعادة التخصيص الكاملة مقابل الجزئية (`reallocation`):** **مُحصّن في `ContractorSourcePayments.EffectiveAmountAsync` و`SuppliersService`**، لكنه **مخاطر ازدواجية عالية** في 2B.2D لأن `FinancialResolutionService.ReallocateAsync` (الأسطر 106–111 و122–126) يعدّل `payment.SupplyId` / `payment.ContractorStatementId` مباشرة عند التخصيص الكامل مع حفظ سجل `FinancialResolution`.
4. **عدم اعتبار تمويل حجز الخامة تسويةً مكتملة للمورد:** **سليم** — `SourceEntityType == "supplier-reservation"` مستبعد من تسويات الموردين في `SuppliersService` و`PartyAccountsController` و`FinishingProjection`.
5. **الاعتراف باستهلاك استلام الحجز مرة واحدة فقط:** **سليم** — `SupplierMaterialReservationDelivery` (`مرحّل`/`معتمد`) يُحسب كـ `SettlementEffect` بدون أثر نقدي جديد (`CashEffect = 0`).
6. **عدم تكرار التسديد المباشر للمالك فوق الدفع الأصلي:** **سليم** في `AdvancesService` و`FinalAccountsService` — `DirectOwnerSettlements` قراءة إسقاطية من `SupplierPayments`/`ContractorPayments`/`SiteMovementSettlements` (`PaymentSource == "مالك مباشر"`).
7. **عهدة المكتب والمهندس قنوات تمويل وليست دفعات مكررة:** **سليم** — `PaymentSource` و`PayingCustodianId` خصائص على نفس سجل الدفع.
8. **عدم اختراع توزيعات سطرية لمستخلصات المقاولين متعددة البنود:** **سليم حاليًا** ومطلوب تثبيته في 2B.2D بتوجيهها إلى `UnattributedSettlements`.
9. **عزل التسويات التاريخية غير المرتبطة:** **سليم** في `PartyAccountsController` و`ContractorStatementService`؛ ومطلوب إظهارها كـ `UnattributedSettlements` في `FinishingWorkbookProjection`.
10. **الحفاظ على إشارة الأرصدة السالبة وعدم تصفيرها اصطناعيًا:** **سليم** في `CashBalance` و`SplitQuantities` و`BuildPeriodItems` (2B.2C) و`PartyCashPosition`.

---

## 3. عيب P0 محاسبي مكتشف في النموذج الأولي لـ `FinishingProjection`

في `BackEnd/src/EMG.WebApi/Modules/Reports/Services/ReportsService.FinishingProjection.cs` السطر `358`:
```csharp
.Where(r => r.OriginalPaymentEntityType == "site-movement-settlement" && r.ResolutionType is "refund" or "credit")
```
بينما `FinancialResolutionService.cs` السطر `86` يحفظ القيمة `"site-settlement"`. النتيجة: أي استرداد أو رصيد دائن على `SiteMovementSettlement` يتم تجاهله تمامًا في `LineEffectiveSettlement`!
