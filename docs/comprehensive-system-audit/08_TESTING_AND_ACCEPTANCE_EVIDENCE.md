# 08 — مراجعة الاختبارات وأدلة القبول (Testing & Acceptance Evidence)

## 1. جرد منظومة الاختبارات الحالية

- **اختبارات الوحدة/التكامل (`BackEnd/tests/EMG.WebApi.Tests`):** `49` ملف اختبار xUnit (تعمل غالبًا على SQLite in-memory، وبعضها محكوم ببيئة PostgreSQL مثل `WorkflowAtomicTransitionTests` و`AdvanceAllocationIntegrityTests`).
- **اختبارات القبول الحقيقية على PostgreSQL (`BackEnd/tests/acceptance/`):** `signed_cash.py`, `supplier_lifecycle.py`, `contractor_lifecycle.py`, `user_archival.py`, `run_pro08_reservation_qa.ps1` وغيرها.
- **اختبارات المتصفح الحقيقية (`FrontEnd/tests/`):** Playwright (`pro07-party-accounts-browser-acceptance.mjs`, `unified-operation-browser-acceptance.mjs`, `user-archival-browser-acceptance.mjs`, `pro04-frontend-acceptance.mjs`).

---

## 2. التمييز الدقيق بين ما تم التحقق منه فعليًا وما لم يُختبر بعد

| الحزمة / الدليل | النوع | النتيجة الموثقة | حدود الدليل (مهم) |
|---|---|---|---|
| **`FinishingProjectionIdentityTests` (R1–R5)** | xUnit / SQLite in-memory | **21 / 21 PASS** (تم تشغيله والتحقق منه في هذه الجلسة) | يختبر الهويات والأب على بيانات تركيبية في SQLite فقط؛ لا يختبر PostgreSQL ولا تصدير XLSX. |
| **`FinishingProjectionQuantityPeriodTests` (2B.2C)** | xUnit / SQLite in-memory | **7 / 7 PASS** (تم تشغيله والتحقق منه في هذه الجلسة) | يختبر الكميات والفترات والسالبة والمقطوعيات وبدون تاريخ؛ لا يختبر التسويات (2B.2D). |
| **`ReportBuilderTests` + `ReportsControllerFailClosedTests`** | xUnit / SQLite | **9 / 9 PASS** (إجمالي الحزمة المركزة **37 / 37 PASS**) | يغطي فشل الإغلاق ومنع التصدير عند تجاوز السعة. |
| **بناء الخلفية `EMG.WebApi` (Release)** | `dotnet build -c Release` | **PASS — 0 Errors** (8 تحذيرات قديمة) | البناء الناجح لا يثبت توافق المخطط مع PostgreSQL! |
| **حزمة قبول PRO-07.4 / PRO-08 على PostgreSQL 16 + Playwright** | PostgreSQL + API + Browser + XLSX | **PASS** (مسجل على `bde6ad3` / `efaf957` / `9bf3ecb`) | **تمت قبل التعديلات المحلية الـ 32 غير الملتزمة**؛ ولم تُشغّل بعد إضافة `AdvanceAllocation.SourceEntityType/SourceEntityId` أو حوارات الواجهة الجديدة. |
| **التعديلات المحلية غير الملتزمة (`32` ملفًا معدّلًا + `8` جديدة)** | PostgreSQL / Browser / CI | **لم تُختبر على PostgreSQL أو المتصفح بعد** | وجود نقص Migration لـ `AdvanceAllocation` يعني أن أي تشغيل على PostgreSQL سيفشل فورًا حتى تُضاف الهجرة. |
| **القبول اليدوي للمالك على الإنتاج (`PRO-04`, `PRO-07.4`, `P84`)** | فحص يدوي للمالك على `emg-juzor.online` | **معلق (Pending)** | الفحوص التقنية (`health 200`, `csrf 200`, `401`) لا تغني عن القبول اليدوي للمالك. |
| **مطابقة كامل المصنفات الأصلية الـ 38** | Excel Originals | **جزئي محليًا (مصنف Q315 فقط متاح في Git)** | بقية الـ 39 مصنفًا موثقة في تقارير التدقيق السابقة ولكنها غير متاحة في شجرة Git الحالية للتحقق المباشر. |
