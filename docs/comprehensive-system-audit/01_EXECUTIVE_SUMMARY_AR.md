# 01 — الملخص التنفيذي للتدقيق الشامل للنظام ونموذج العمل (EMG)

> **تاريخ التدقيق:** 2026-12-09  
> **الوضع:** تدقيق قراءة فقط (Strictly Read-Only — بدون أي تعديل على الكود أو قاعدة البيانات أو القوالب أو النشر)  
> **الفرع والالتزام:** `main` عند `357454c` (+ 32 ملفًا معدّلًا و8 ملفات جديدة غير ملتزمة في شجرة العمل المحلية، جميعها محفوظة كما هي)  
> **الحكم العام:** **`PARTIALLY ALIGNED — IMPORTANT GAPS` (متوافق جزئيًا مع نموذج العمل الأصلي — توجد فجوات مهمة محددة يجب إغلاقها قبل الإطلاق)**

---

## 1. الإجابات المباشرة على الأسئلة الـ 12 الإلزامية

1. **هل ما زال EMG متوافقًا مع نموذج عمل شركة المقاولات الأصلي؟**  
   **نعم في الجوهر.** النظام يحافظ على الفصل المحاسبي الأصلي بين: الأعمال المنفذة (`الصادر`)، تمويل المالك والدفعات (`الوارد`)، التوزيعات على البنود (`التخصيص`)، السداد الفعلي والعهدة (`المكتب` و`المهندس`)، الحجوزات المقيدة للخامات، وحساب نسبة المكتب.
2. **هل يعكس التنفيذ الحالي مسارات العمل الأصلية في Excel بشكل صحيح؟**  
   **بدرجة كبيرة في النواة المحاسبية، وجزئيًا في تقارير التشطيبات.** تم تصحيح فصل جداول التمويل الثلاثة (الدفعات الرئيسية مقابل مصفوفة التوزيع مقابل تحويلات العملات)، وعزل عيوب معادلات Excel التاريخية دون إخفائها. لكن قالب تقرير التشطيبات الجديد (`FinishingProjectReportTemplate.xlsx`) وإسقاطه (`FinishingWorkbookProjection`) ما زالا غير مكتملين في طبقة التسويات غير المنسوبة وغير موصولين بمسار التصدير الفعلي بعد.
3. **هل الحسابات المحاسبية الأساسية مركزية ومتسقة؟**  
   **نعم على مستوى المشروع والسيولة (`FinalAccountsService` + `AdvancesService.GetLedgerAsync` + `SuppliersService` + `ContractorSourcePayments`)، لكن ظهرت بداية ازدواجية خطرة في `ReportsService.FinishingProjection.cs`** عبر دالة `LoadExplicitLineSettlementsAsync` التي أعادت كتابة استعلامات تسوية جزئية وأخطأت في اسم نوع الكيان (`"site-movement-settlement"` بدلًا من `"site-settlement"`).
4. **هل أدخلت المهام المكتملة تعقيدًا غير ضروري؟**  
   **نعم في موضعين محددين:**
   - وجود **ثلاث طبقات تقارير/تصدير متوازية** لمشروعات التشطيبات (`FinishingReport.cs` القديم، `XlsxBuilder.cs` الإنشائي، و`ReportsService.FinishingProjection.cs` الجديد).
   - تعدد كيانات الاستيراد التاريخي (8 كيانات `Historical*` في `EMG.Domain/Entities`) بينما `HistoricalOpeningBalance` يُستخدم فقط للعرض المرجعي ولا يدخل في الحسابات التشغيلية.
5. **هل توجد حسابات محاسبية مكررة أو مصادر حقيقة متوازية؟**  
   **نعم (جزئيًا):**
   - `ReportsService.FinishingProjection.cs` (`LoadExplicitLineSettlementsAsync`) تعيد حساب تسويات الموردين وحركات الموقع بدل إعادة استخدام قواعد `SuppliersService.GetObligationsAsync` و`ContractorSourcePayments`.
   - على مستوى المشروع، نجح PRO-08.4 في إزالة الازدواجية وتوحيد القراءة في `AdvancesService.ReadCanonicalPartyLiquidityAsync`.
6. **هل تم تنفيذ مجالات التعديل الـ 14 بشكل صحيح؟**  
   - **8 / 14 مرحلة** نُفّذت ونُشرت على الإنتاج (`PRO-01A`, `PRO-01B`, `PRO-06`, `PRO-09A`, `PRO-02`, `PRO-03`, `PRO-04`, `PRO-07` + هوتفيكس عرابي P84)، مع بقاء القبول اليدوي للمالك معلقًا على آخر نشر.
   - **1 / 14 مرحلة (`PRO-08`)** مكتملة على مستوى الخلفية ومقبولة على PostgreSQL، وتنتظر ربط الواجهة والتغييرات غير الملتزمة الحالية.
   - **5 / 14 مراحل** لم تُنفّذ بعد (`PRO-05`, `PRO-09B`, `PRO-10`, `PRO-11`, `PRO-12`).
7. **هل الوحدات الرئيسية متكاملة بشكل سليم؟**  
   **نعم في المسارات المنشورة، لكن توجد فجوة تكامل حرجة في شجرة العمل المحلية غير الملتزمة:** إضافة حقول `SourceEntityType` و`SourceEntityId` في `AdvanceAllocation.cs` و`EmgDbContext.cs` **بدون هجرة EF Core (`Migration`)**، مما سيكسر أي تشغيل على PostgreSQL فعلي.
8. **هل البنية الحالية مستقرة وقابلة للصيانة؟**  
   **مستقرة وقابلة للصيانة بشرط وقف التوسع في الطبقات الموازية.** وجود 44 كيانًا و27 وحدة خلفية و27 وحدة واجهة ما زال ضمن نطاق يمكن إدارته، لكن توحيد طبقة التسويات وإزالة المسار القديم لتقارير التشطيبات بعد اعتماد الجديد أمر ضروري للحفاظ على البساطة.
9. **ما هي العيوب الحرجة (P0) المتبقية فعليًا؟**
   - **P0-1:** عمودان جديدان وفهرس جديد في `AdvanceAllocation` / `EmgDbContext` بدون Migration (`42703` مؤكد على PostgreSQL).
   - **P0-2:** خطأ اسم نوع الكيان `"site-movement-settlement"` بدلًا من `"site-settlement"` في `LoadExplicitLineSettlementsAsync` (`ReportsService.FinishingProjection.cs:358`) يؤدي إلى تجاهل الاستردادات والأرصدة الدائنة على تسويات حركات الموقع.
10. **ما الذي يمكن تبسيطه دون التضحية بوظيفة مفيدة؟**
    - استبدال `FinishingReport.cs` القديم بـ `FinishingWorkbookProjection` فور اكتمال 2B.2D وربط قالب التشطيبات بدل الإبقاء على مسارين.
    - توحيد قراءة تسويات الأسطر في `FinishingProjection` لتستدعي/تعيد استخدام قواعد `SuppliersService` و`ContractorSourcePayments` بدل إعادة كتابة الاستعلامات.
11. **ما هي التحسينات القيّمة التي يجب الحفاظ عليها؟**
    - إقرار الترحيل المباشر (قرار المالك 2026-12-07) بإلغاء طوابير المراجعة والحدود المالية مع الحفاظ على الصلاحيات ونطاق المشروع والعهدة والذرية.
    - نموذج `FinancialResolution` الموحّد للاسترداد والرصيد الدائن والعكس وإعادة التخصيص.
    - حجوزات الخامات المقيدة (`SupplierMaterialReservation` + `Delivery`) التي تفصل التمويل النقدي المقيد عن الاستهلاك الفعلي.
    - توحيد هويات المصدر والأب `R1–R5` (`21/21 PASS`) وتصنيف الكميات والفترات `2B.2C` (`37/37 PASS`).
    - التنقل المراعي لنوع المشروع (تشطيبات مقابل إنشائي) من هوتفيكس عرابي P84.
12. **ما هو الحد الأدنى من العمل المتبقي لتحقيق هدف المشروع الأصلي؟**
    1. إنشاء هجرة EF Core لـ `AdvanceAllocation.SourceEntityType/SourceEntityId` (أو مراجعة لزومها).
    2. إصلاح `LoadExplicitLineSettlementsAsync` (`"site-settlement"` + استكمال 2B.2D بإعادة استخدام القواعد المعيارية وترحيل ما لا يرتبط بسطر إلى `UnattributedSettlements`).
    3. ربط `FinishingWorkbookProjection` بقالب `FinishingProjectReportTemplate.xlsx` وتوصيله بـ `ReportsController` وإلغاء `FinishingReport.cs` القديم.
    4. استكمال اختبار PostgreSQL + المتصفح للتغييرات غير الملتزمة ثم إغلاق المراحل المتبقية حسب أولوية المالك (`PRO-08` واجهة، ثم `PRO-05`, `PRO-09B`, `PRO-10`, `PRO-11`, `PRO-12`).

---

## 2. حدود الوصول والأدلة المفقودة (مُصرّح بها صراحةً)

- المسار الخارجي `E:\EMG-master-audit-20261122-01` **غير موجود** على هذا الجهاز (`Test-Path` = `False`).
- مجلد `docs/اعمال المواقع/` يحتوي محليًا على **مصنف أصلي واحد فقط**: `للصناعات ق315 منطقه الصناعيه ال710 اسلام عدوي.xlsx` (تم فحصه مباشرة بـ `openpyxl` بالوضعين `data_only=False` و`data_only=True`). بقية المصنفات الـ 39 (بما فيها `191.xlsx` و`شيت مجمع تجريبى.xlsx` و`مستخلص الفطيم.xlsx`) غير موجودة في نسخة Git المحلية طبقًا لسياسة عدم رفع بيانات العملاء الخاصة، وقد استُند في تحليلها إلى تقارير التدقيق الجنائي الموثقة داخل `docs/historical-data-audit/` و`docs/final-owner-acceptance/`.
- لم يتم الوصول إلى قاعدة بيانات الإنتاج أو `emg_restore`.

---

## 3. فهرس تقارير التدقيق

1. [01_EXECUTIVE_SUMMARY_AR.md](01_EXECUTIVE_SUMMARY_AR.md) — الملخص التنفيذي والحكم العام.
2. [02_ORIGINAL_BUSINESS_MODEL_AND_EXCEL_PARITY.md](02_ORIGINAL_BUSINESS_MODEL_AND_EXCEL_PARITY.md) — نموذج العمل الأصلي ومطابقة Excel.
3. [03_ACCOUNTING_ARCHITECTURE_AUDIT.md](03_ACCOUNTING_ARCHITECTURE_AUDIT.md) — تدقيق البنية المحاسبية ومصادر الحقيقة.
4. [04_DATABASE_AND_RELATIONSHIPS_AUDIT.md](04_DATABASE_AND_RELATIONSHIPS_AUDIT.md) — تدقيق قاعدة البيانات والعلاقات والهجرة المفقودة.
5. [05_FOURTEEN_MODIFICATIONS_STATUS.md](05_FOURTEEN_MODIFICATIONS_STATUS.md) — حالة مجالات التعديل الـ 14 المعتمدة.
6. [06_MODULE_INTEGRATION_AND_STABILITY.md](06_MODULE_INTEGRATION_AND_STABILITY.md) — تكامل الوحدات والاستقرار والأداء.
7. [07_SIMPLICITY_AND_COMPLEXITY_REVIEW.md](07_SIMPLICITY_AND_COMPLEXITY_REVIEW.md) — مراجعة البساطة والتعقيد والازدواجية.
8. [08_TESTING_AND_ACCEPTANCE_EVIDENCE.md](08_TESTING_AND_ACCEPTANCE_EVIDENCE.md) — مراجعة الاختبارات وأدلة القبول.
9. [09_FINDINGS_AND_DEFECT_REGISTER.csv](09_FINDINGS_AND_DEFECT_REGISTER.csv) — سجل العيوب والملاحظات المصنف (P0–P3).
10. [10_MINIMAL_RECOMMENDED_ACTION_PLAN.md](10_MINIMAL_RECOMMENDED_ACTION_PLAN.md) — أقل خطة عمل آمنة ومقترحة.
