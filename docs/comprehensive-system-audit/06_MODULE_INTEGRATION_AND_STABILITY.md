# 06 — تكامل الوحدات والاستقرار والأداء (Module Integration & Stability)

## 1. خريطة التكامل بين الوحدات (27 وحدة خلفية ↔ 27 وحدة واجهة)

| محور التكامل | الوضع الحالي | نقاط القوة | نقاط الضعف / التعارضات |
|---|---|---|---|
| **حسابات الأطراف ↔ سيولة المشروع (`AdvancesService.Ledger`)** | متصل عبر `ReadCanonicalPartyLiquidityAsync` (`AdvancesService.Ledger.cs:209`). | توحيد مصدر أرصدة الموردين والمقاولين والائتمان المتاح وتقليل أوامر EF من `95,500` إلى `57,609` في اختبار الـ 100 مشروع. | عند استدعاء `ReportsService` في اختبارات الوحدة بدون تمرير `suppliers`/`contractors` (`suppliers is null \|\| contractors is null`), يعيد `ReadCanonicalPartyLiquidityAsync` أصفارًا صامتة (`AdvancesService.Ledger.cs:222`). |
| **التسويات المباشرة ↔ تخصيص الدفعات (`Uncommitted Local Diff`)** | تعديلات محلية كبيرة في `AdvancesService.Targets.cs` (+95), `FinalAccountsService.cs` (+299), `SuppliersService.cs` (+122), `UnifiedOperationModal.tsx` (+186), وحوارين جديدين (`DirectOperationSettlementDialog.tsx`, `FundingAllocationDialog.tsx`). | ربط مباشر ومبسط بين العملية وتخصيص التمويل/التسوية من نفس الشاشة. | **عيب P0:** الحقلان `AdvanceAllocation.SourceEntityType/SourceEntityId` مضافان بلا Migration، ولم يُنفّذ اختبار PostgreSQL/Playwright متكامل بعد على الشجرة المحلية المجمعة. |
| **تقارير التشطيبات (`ReportsController` ↔ `FinishingWorkbookProjection`)** | `ReportsController.FinishingPeriod` (`ReportsController.cs:36-46`) ما زال يستدعي `FinishingReport.Build(project, from, to)`. | فحص الصلاحيات (`reports.view`, `reports.export`) ونطاق المشروع والتحقق من `from > to` موجودة وسليمة. | `GetFinishingWorkbookProjectionAsync` معزول وغير متصل بـ `ReportsController` ولا بقالب `FinishingProjectReportTemplate.xlsx` بعد. |
| **الصلاحيات والعزل الأمني (`Security`)** | الترحيل المباشر بدون طوابير موافقة (قرار المالك 2026-12-07)، مع الحفاظ على `PermissionAuthorize`, `AccessibleProjectIds`, `CustodyAssignmentGuard`, `Serializable` transactions, وCSRF. | عزل صارم بين المشروعات ومنع تجاوز الحجز المقيد عبر `WorkflowService` أو `FinancialResolutionService`. | يجب التأكد من استمرار اختبار عزل الصلاحيات على أي endpoint جديد يضاف لتقارير التشطيبات. |
| **التزامن (`Concurrency`)** | `IsolationLevel.Serializable` + `CustodyAssignmentGuard.LockProjectAsync` في عمليات الدفع، الحجز، الاستلام، والاسترداد. | محمي ضد السباق المالي (تم اختباره على PostgreSQL في `PRO-08.3` و`run_pro08_reservation_qa.ps1`). | اختبارات التزامن تعتمد على PostgreSQL ولا تعمل في SQLite in-memory. |
| **الأداء (`Performance`)** | قراءة مشروع واحد: `~193ms`؛ المحفظة غير المفلترة (100 مشروع): `~3.96s` على Windows/PG. | مقبول بعد التجميع في `0052665`، ولا توجد قفزات N+1 خطرة في المسار المنشور. | في `ReportsService.FinishingProjection.cs`، يتم استدعاء `GetProjectReportAsync` (الذي يستدعي `AdvancesService.GetLedgerAsync` داخليًا في السطر 132 من `ReportsService.cs`) ثم يُعاد استدعاء `AdvancesService.GetLedgerAsync` **مرة ثانية** في السطر 19 من `ReportsService.FinishingProjection.cs`! |

---

## 2. عيب أداء وتكرار غير ضروري (P2) في `ReportsService.FinishingProjection.cs`

- في `ReportsService.cs:132`: `GetProjectReportAsync` ينشئ `new AdvancesService(db, suppliers, contractors).GetLedgerAsync(...)`.
- في `ReportsService.FinishingProjection.cs:16-20`: `GetFinishingWorkbookProjectionAsync` يستدعي `GetProjectReportAsync(...)` ثم **ينشئ ويستدعي `AdvancesService.GetLedgerAsync(...)` مرة ثانية بالكامل** لنفس المشروع في نفس الطلب!
- **التبسيط المقترح:** تمرير بيانات الدفتر أو إعادة استخدامها دون استدعاء `GetLedgerAsync` مرتين في نفس طلب التقرير.
