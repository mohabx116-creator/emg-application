# 04 — تدقيق قاعدة البيانات والعلاقات (Database & Relationships Audit)

## 1. جرد الكيانات والهجرات الحالية

- **إجمالي الكيانات في `BackEnd/src/EMG.Domain/Entities`:** `44` كيانًا.
- **إجمالي هجرات EF Core في `BackEnd/src/EMG.Infrastructure/Db/Migrations`:** `49` هجرة (آخرها `20261207085215_SupplierMaterialReservations` المطبقة على الإنتاج).

### تصنيف الكيانات الـ 44 حسب الدور الوظيفي
1. **النواة التشغيلية للمشروعات والأعمال (10):** `Project`, `ProjectTypeCatalog`, `ProjectWorkCategory`, `ProjectExecutionSection`, `SiteMovement`, `ExcavationRecord`, `ConcreteRecord`, `SteelRecord`, `FinishingRecord`, `Attachment`.
2. **الموردون والفواتير والحجوزات (8):** `Supplier`, `SupplierSupply`, `SupplierInvoice`, `SupplierInvoiceLine`, `SupplierPayment`, `SupplierMaterialReservation`, `SupplierMaterialReservationDelivery`, `SupplierMaterialReservationEvent`.
3. **المقاولون والعقود والمستخلصات (5):** `Contractor`, `ContractorContract`, `ContractorContractItem`, `ContractorStatement`, `ContractorStatementLine`, `ContractorPayment` (6 كيانات).
4. **التمويل والعهدة والتسويات (6):** `AdvancePayment`, `AdvanceAllocation`, `CustodyTransfer`, `SiteMovementSettlement`, `SiteMovementSettlementAllocation`, `OfficeFeePayment`, `FinancialResolution` (7 كيانات).
5. **متابعة التنفيذ وسجل الحركات (5):** `ProjectExecutionUpdate`, `ProjectExecutionProgressEvent`, `ProjectExecutionWeightConfiguration`, `ProjectExecutionCamera`, `WorkflowAction`.
6. **البيانات التاريخية والاستيراد (8):** `HistoricalImportBatch`, `HistoricalImportRecord`, `HistoricalImportAuditEvent`, `HistoricalPostedEntry`, `HistoricalWorkLine`, `HistoricalFundingLine`, `HistoricalSettlement`, `HistoricalOpeningBalance`.

---

## 2. عيب حرج P0 — تغيير مخطط غير مهاجر في شجرة العمل المحلية

كشف فحص `git diff` في شجرة العمل الحالية عن تعديل غير ملتزم في:
- `BackEnd/src/EMG.Domain/Entities/AdvanceAllocation.cs`: إضافة `SourceEntityType` (`string?`) و`SourceEntityId` (`int?`).
- `BackEnd/src/EMG.Infrastructure/Db/EmgDbContext.cs` (السطران `719`, `727`): تعريف طول `MaxLength(40)` وفهرس مركب `(SourceEntityType, SourceEntityId)` على جدول `advance_allocations`.

**المشكلة:** لم تُنشأ هجرة EF Core (`Migration`) مطابقة لهذا التعديل (`49` هجرة فقط دون أي ملف هجرة جديد).
- **الأثر:** تمر اختبارات SQLite (`EnsureCreatedAsync`) لأنها تبني الجداول من الموديل مباشرة، لكن عند التشغيل على **PostgreSQL حقيقي** ستفشل جميع الاستعلامات على `advance_allocations` فورًا بالخطأ `42703: column a.SourceEntityType does not exist`.
- **الإجراء المطلوب:** قبل أي دمج أو نشر، إما إنشاء هجرة إضافية معتمدة (`AddAdvanceAllocationSourceLink`) أو التراجع عن الحقلين إذا لم تكن هناك حاجة تشغيلية فعلية لهما.

---

## 3. تقييم العلاقات والازدواجيات

| الملاحظة | التفاصيل التقنية | التصنيف |
|---|---|---|
| **ازدواجية التمثيل بين `SupplierInvoice.SiteMovementId` و`SupplierSupply.InvoiceId`** | فاتورة المورد تنشئ `SiteMovement` واحدًا (إجمالي) + عدة `SupplierSupply` (بند لكل سطر عبر `SupplierInvoiceLine`). هذا مقصود لتجنب تكرار الأعمال في `FinalAccounts`، لكنه يتطلب حذرًا دائمًا (`InvoiceId == null`) في كل تقرير. | **مقبول مع ضابط توثيق صارم** |
| **حقول ارتباط متعددة الأشكال (`SourceEntityType`/`SourceEntityId`)** | مستخدمة في `SupplierPayment`, `ContractorPayment`, `ContractorStatementLine`, `FinancialResolution`, وحاليًا `AdvanceAllocation`. مرنة لكنها بلا قيد FK على مستوى قاعدة البيانات، لذا تعتمد على التحقق في طبقة الخدمة. | **مقبول (يتطلب اختبارات تكامل مستمرة)** |
| **كثرة كيانات الاستيراد التاريخي (8 كيانات)** | `HistoricalOpeningBalance` يُحفظ عند الاستيراد ويُعرض فقط في `ReportsService.GetHistoricalProjectReportAsync` (`ReportsService.cs:38`) ولا يدخل في أي حساب مالي؛ كما لا يوجد FK يربط `HistoricalWorkLine` بـ `HistoricalImportRecord` أو `HistoricalPostedEntry`. | **تعقيد تاريخي — يُحفظ للقراءة دون توسيع** |
| **غياب FK من `HistoricalSettlement` إلى `HistoricalWorkLine`** | قيد أصيل في بيانات Excel الأصلية (التسويات التاريخية لم تكن مرتبطة بسطر عمل محدد). | **علاقة تاريخية غير مدعومة أصلاً — لا يُوصى بإضافة Schema اصطناعي** |
| **العلاقة `SupplierMaterialReservationDelivery` ↔ `SupplierSupply`** | علاقة FK صريحة 1:1 (`SupplierSupplyId` + `ReservationId`)، و`SupplierSupply.ReservationId` يؤكد نفس الحجز. | **نموذجي وواضح** |
