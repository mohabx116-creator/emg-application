# PRO-02 permission usage inventory

The security seeder defines these 144 codes, including generated currency variants. Each may be referenced by existing role grants and historical role-change audit entries. The inventory records repository evidence; production grant counts were outside the authorized scope. Legacy entries are retained in storage. The workflow service constructs codes from entity type, transition and currency at runtime.

| Permission | Classification | Backend evidence | Frontend evidence | Test references |
|---|---|---|---|---|
| custody.designate | Active | UsersController.cs | ProjectDetails/index.tsx | AuthSecurityRegressionTests.cs |
| custody.view | Active | CustodyTransfersController.cs | ProjectDetails/index.tsx | CustodyTransferTests.cs |
| custody.transfer-own | Active | CustodyTransfersController.cs | — | — |
| custody.transfer-project | Active | CustodyTransfersController.cs | — | CustodyTransferTests.cs |
| custody.approve | Active | WorkflowService / custody and transaction services | — | CustodyTransferTests.cs |
| custody.reject | Active | WorkflowService / custody and transaction services | — | — |
| custody.cancel | Active | WorkflowService / custody and transaction services | — | — |
| final-accounts.office-fees.pay | Active | OfficeFeePaymentsController.cs | ProjectDetails/OfficeFeePayments.tsx | — |
| projects.view | Active | ProjectsController.cs, UnifiedOperationEntryController.cs | hooks/useEmgData.ts, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx, landing/HeaderSection.tsx | SecuritySeederPreservationTests.cs, UnitTest1.cs |
| projects.create | Active | ProjectsController.cs, UniversalImportsController.cs | Projects/index.tsx | ProjectTypesTests.cs |
| projects.update | Active | ProjectsController.cs, EfProjectsRepository.cs | Projects/index.tsx | ProjectTypesTests.cs |
| users.manage | Active | — | Users/index.tsx, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| roles.manage | Active | — | routes/MainRoutes.tsx, EMG/index.tsx | — |
| data.migrate | Active | ImportsController.cs, HistoricalBeneficiaryCorrectionController.cs, HistoricalBulkMigrationController.cs, HistoricalImportPostingController.cs, UniversalImportsController.cs | Imports/Landing.tsx, Imports/index.tsx, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| project-imports.approve | Active | ProjectsController.cs | — | — |
| project-imports.reject | Active | ProjectsController.cs | — | — |
| project-imports.import-approved-history | Active | ImportsController.cs, WorkbookImportService.ApprovedHistory.cs, HistoricalImportPostingController.cs, ReviewedWorkbookImportsController.cs | Imports/Landing.tsx, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | ApprovedHistoryImportTests.cs |
| suppliers.manage | Active | ContractorsController.cs | SiteMovements/index.tsx, contractorstatements/index.tsx, hooks/useEmgData.ts, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| site-movements.manage | Active | — | SiteMovementDetails/index.tsx, menu-items/emg.ts, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| advances.manage | Active | — | EMG/WorkSectionShell.tsx, hooks/useEmgData.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | WorkflowAuthorizationTests.cs |
| work-items.manage | Active | EfProjectsRepository.cs, WorkCategoriesController.cs | Projects/index.tsx, SiteMovements/NewTransactionModalForm.tsx, SiteMovements/index.tsx | ProjectTypesTests.cs |
| final-accounts.view | Active | AccountingClassificationController.cs, FinalAccountsController.cs, OfficeFeePaymentsController.cs | ProjectDetails/index.tsx | — |
| reports.view | Active | ConsolidatedStatementsController.cs, ContractorsController.cs, ReportBuilderController.cs, ReportsController.cs | ConsolidatedStatement/index.tsx, ProjectDetails/index.tsx, ReportBuilder/index.tsx, Reports/index.tsx, ReportsDetails/index.tsx, contractorstatements/index.tsx, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | ContractorStatementTests.cs, ProjectSectionAccessTests.cs, ReportBuilderXlsxTests.cs |
| attachments.manage | Legacy | — | — | — |
| attendance.manage | Active | — | Attendance/index.tsx, hooks/useEmgData.ts, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| notifications.view | Active | NotificationsController.cs | NotificationSection/index.tsx, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| workflow.execute | Legacy | — | — | — |
| transactions.correct | Active | OfficeFeePaymentsController.cs, SiteMovementsController.cs, SupplierInvoiceService.cs, TransactionsController.cs, ITransactionCorrectionService.cs, TransactionCorrectionService.cs, WorkflowController.cs, WorkflowService.cs | AdvanceDetails/index.tsx, Attendance/index.tsx, ProjectDetails/OfficeFeePayments.tsx, SiteMovementDetails/index.tsx, contractorstatements/index.tsx | DirectPostingTests.cs, SupplierSupplyWorkflowTests.cs |
| transactions.cancel | Active | OfficeFeePaymentsController.cs, SiteMovementsController.cs, SupplierInvoiceService.cs, TransactionsController.cs, ITransactionCorrectionService.cs, TransactionCorrectionService.cs | AdvanceDetails/index.tsx, Attendance/index.tsx, ProjectDetails/OfficeFeePayments.tsx, SiteMovementDetails/index.tsx, SiteMovements/index.tsx, contractorstatements/index.tsx | — |
| transactions.history | Active | WorkflowController.cs | — | — |
| search.view | Active | SearchController.cs | — | — |
| execution-monitoring.view | Active | AttachmentsService.cs, ExecutionMediaController.cs, ExecutionMonitoringController.cs, ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx, ProjectDetails/index.tsx, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/EngineerMobileDashboard.tsx | SecuritySeederPreservationTests.cs |
| execution-monitoring.updates-create | Active | AttachmentsService.cs, ExecutionMediaController.cs, ExecutionMonitoringController.cs, ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| execution-monitoring.updates-edit-own | Active | ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| execution-monitoring.updates-manage | Active | ExecutionMonitoringController.cs, ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| execution-monitoring.progress-record | Active | ExecutionMonitoringController.cs, ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| execution-monitoring.weights-manage | Active | ExecutionMonitoringController.cs, ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| execution-monitoring.cameras-view | Active | ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| execution-monitoring.cameras-manage | Active | ExecutionMonitoringController.cs, ExecutionMonitoringService.cs | ExecutionMonitoring/index.tsx | — |
| projects.archive | Legacy | — | — | — |
| projects.export | Legacy | — | — | — |
| users.view | Active | UsersController.cs | Projects/index.tsx, Users/index.tsx, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| users.create | Active | UsersController.cs | — | — |
| users.update | Active | UsersController.cs | — | — |
| users.deactivate | Legacy | — | — | — |
| users.assign-project | Active | EfProjectsRepository.cs, UsersController.cs | Projects/index.tsx | ProjectTypesTests.cs |
| users.reset-password | Active | UsersController.cs | — | — |
| roles.view | Active | RolesController.cs | menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| roles.update | Active | RolesController.cs | — | — |
| site-movements.view | Active | ProjectWorkController.cs, SiteMovementSettlementsController.cs, SiteMovementsController.cs | ProjectDetails/index.tsx, contractorstatements/index.tsx, menu-items/emg.ts, routes/ProductionMainRoutes.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | ProjectSectionAccessTests.cs, WorkflowAuthorizationTests.cs |
| site-movements.create | Active | CustodyTransfersController.cs, EntryIntelligenceController.cs, UnifiedOperationEntryService.cs, SiteMovementSettlementsController.cs, SiteMovementsController.cs | SiteMovementDetails/index.tsx, SiteMovements/index.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| site-movements.update | Active | — | SiteMovementDetails/index.tsx | — |
| site-movements.submit | Active | WorkflowService / custody and transaction services | — | — |
| site-movements.approve | Active | WorkflowService / custody and transaction services | — | WorkflowAuthorizationTests.cs |
| site-movements.reject | Active | WorkflowService / custody and transaction services | — | WorkflowAuthorizationTests.cs |
| site-movements.post | Active | WorkflowService / custody and transaction services | — | — |
| site-movements.export | Legacy | — | — | — |
| suppliers.view | Active | ContractorsController.cs, HistoricalAccountsController.cs, SuppliersController.cs | SiteMovements/index.tsx, hooks/useEmgData.ts, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | SupplierSupplyWorkflowTests.cs |
| suppliers.create | Active | ContractorsController.cs, SuppliersController.cs | SiteMovements/index.tsx, Suppliers/index.tsx, contractorstatements/index.tsx | — |
| suppliers.update | Legacy | — | — | — |
| suppliers.supplies-create | Active | SuppliersController.cs | SupplierDetails/index.tsx | — |
| suppliers.payments-create | Active | CustodyTransfersController.cs, ContractorsController.cs, SuppliersController.cs | SupplierDetails/index.tsx, contractorstatements/index.tsx | — |
| suppliers.submit | Active | WorkflowService / custody and transaction services | — | — |
| suppliers.approve | Active | WorkflowService / custody and transaction services | — | SecuritySeederPreservationTests.cs, SupplierSupplyWorkflowTests.cs |
| suppliers.supplies-accept-technical | Active | WorkflowService / custody and transaction services | — | SupplierSupplyWorkflowTests.cs |
| suppliers.supplies-approve-financial | Active | WorkflowService / custody and transaction services | — | SupplierSupplyWorkflowTests.cs |
| suppliers.reject | Active | WorkflowService / custody and transaction services | — | — |
| suppliers.post | Active | ContractorsController.cs | contractorstatements/index.tsx | ContractorStatementTests.cs |
| suppliers.export | Legacy | — | — | — |
| advances.view | Active | AdvancesController.cs | ProjectDetails/index.tsx, EMG/WorkSectionShell.tsx, hooks/useEmgData.ts, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, EMG/index.tsx | — |
| advances.create | Active | AdvancesController.cs | Advances/index.tsx | — |
| advances.allocate | Active | AdvancesController.cs | AdvanceDetails/index.tsx | AdvanceAllocationTargetsTests.cs |
| advances.submit | Active | WorkflowService / custody and transaction services | — | WorkflowAuthorizationTests.cs |
| advances.approve | Active | WorkflowService / custody and transaction services | — | — |
| advances.reject | Active | WorkflowService / custody and transaction services | — | — |
| advances.post | Active | WorkflowService / custody and transaction services | — | — |
| advances.export | Legacy | — | — | — |
| work-items.view | Active | WorkCategoriesController.cs | SiteMovements/index.tsx | — |
| work-items.create | Legacy | — | — | — |
| work-items.update | Legacy | — | — | — |
| work-items.approve | Legacy | — | — | — |
| excavation.view | Active | ExcavationController.cs, ProjectWorkController.cs | ProjectDetails/index.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | ProjectSectionAccessTests.cs |
| excavation.create | Active | ExcavationController.cs, UnifiedOperationEntryService.cs | Excavation/index.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| excavation.update | Legacy | — | — | — |
| excavation.submit | Active | WorkflowService / custody and transaction services | — | — |
| excavation.approve | Active | WorkflowService / custody and transaction services | — | — |
| excavation.reject | Active | WorkflowService / custody and transaction services | — | — |
| excavation.post | Active | WorkflowService / custody and transaction services | — | — |
| concrete.view | Active | ConcreteController.cs, ProjectWorkController.cs | ProjectDetails/index.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | ProjectSectionAccessTests.cs |
| concrete.create | Active | ConcreteController.cs, UnifiedOperationEntryService.cs | Concrete/index.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| concrete.update | Legacy | — | — | — |
| concrete.submit | Active | WorkflowService / custody and transaction services | — | — |
| concrete.approve | Active | WorkflowService / custody and transaction services | — | — |
| concrete.reject | Active | WorkflowService / custody and transaction services | — | — |
| concrete.post | Active | WorkflowService / custody and transaction services | — | — |
| steel.view | Active | ProjectWorkController.cs, SteelController.cs | ProjectDetails/index.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | ProjectSectionAccessTests.cs |
| steel.create | Active | UnifiedOperationEntryService.cs, SteelController.cs | Steel/index.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| steel.update | Legacy | — | — | — |
| steel.submit | Active | WorkflowService / custody and transaction services | — | — |
| steel.approve | Active | WorkflowService / custody and transaction services | — | — |
| steel.reject | Active | WorkflowService / custody and transaction services | — | — |
| steel.post | Active | WorkflowService / custody and transaction services | — | — |
| finishing.view | Active | FinishingController.cs, ProjectWorkController.cs | ProjectDetails/index.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | ProjectSectionAccessTests.cs |
| finishing.create | Active | FinishingController.cs, UnifiedOperationEntryService.cs | Finishing/index.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| finishing.update | Legacy | — | — | — |
| finishing.submit | Active | WorkflowService / custody and transaction services | — | — |
| finishing.approve | Active | WorkflowService / custody and transaction services | — | — |
| finishing.reject | Active | WorkflowService / custody and transaction services | — | — |
| finishing.post | Active | WorkflowService / custody and transaction services | — | — |
| final-accounts.approve | Legacy | — | — | — |
| final-accounts.export | Legacy | — | — | — |
| reports.export | Active | ContractorsController.cs, ReportBuilderController.cs, ReportsController.cs | ProjectDetails/index.tsx, ReportBuilder/index.tsx, ReportsDetails/index.tsx, contractorstatements/index.tsx | ReportBuilderXlsxTests.cs |
| attachments.view | Active | AttachmentsController.cs, AttachmentsService.cs | — | AttachmentScopeTests.cs |
| attachments.upload | Active | AttachmentsController.cs, AttachmentsService.cs | — | AttachmentScopeTests.cs |
| attachments.delete | Legacy | — | — | — |
| attendance.view | Active | AttendanceController.cs | hooks/useEmgData.ts, menu-items/emg.ts, routes/MainRoutes.tsx, routes/ProductionMainRoutes.tsx, emg/MobileBottomNav.tsx, EMG/EngineerMobileDashboard.tsx, EMG/index.tsx | — |
| attendance.check-in | Active | AttendanceController.cs | Attendance/index.tsx | — |
| attendance.check-out | Active | AttendanceController.cs | Attendance/index.tsx | — |
| advances.approve.usd | Active | WorkflowService / custody and transaction services | — | — |
| advances.approve.eur | Active | WorkflowService / custody and transaction services | — | — |
| advances.post.usd | Active | WorkflowService / custody and transaction services | — | — |
| advances.post.eur | Active | WorkflowService / custody and transaction services | — | — |
| site-movements.approve.usd | Active | WorkflowService / custody and transaction services | — | WorkflowAuthorizationTests.cs |
| site-movements.approve.eur | Active | WorkflowService / custody and transaction services | — | WorkflowAuthorizationTests.cs |
| site-movements.post.usd | Active | WorkflowService / custody and transaction services | — | — |
| site-movements.post.eur | Active | WorkflowService / custody and transaction services | — | — |
| suppliers.approve.usd | Active | WorkflowService / custody and transaction services | — | — |
| suppliers.approve.eur | Active | WorkflowService / custody and transaction services | — | — |
| suppliers.post.usd | Active | WorkflowService / custody and transaction services | — | — |
| suppliers.post.eur | Active | WorkflowService / custody and transaction services | — | — |
| custody.transfer-own.usd | Active | WorkflowService / custody and transaction services | — | — |
| custody.transfer-own.eur | Active | WorkflowService / custody and transaction services | — | — |
| custody.transfer-project.usd | Active | WorkflowService / custody and transaction services | — | — |
| custody.transfer-project.eur | Active | WorkflowService / custody and transaction services | — | — |
| custody.approve.usd | Active | WorkflowService / custody and transaction services | — | — |
| custody.approve.eur | Active | WorkflowService / custody and transaction services | — | — |
| custody.cancel.usd | Active | WorkflowService / custody and transaction services | — | — |
| custody.cancel.eur | Active | WorkflowService / custody and transaction services | — | — |
| final-accounts.office-fees.pay.usd | Active | Currency-specific grant for final-accounts.office-fees.pay | — | — |
| final-accounts.office-fees.pay.eur | Active | Currency-specific grant for final-accounts.office-fees.pay | — | — |
| transactions.correct.usd | Active | Currency-specific grant for transactions.correct | — | — |
| transactions.correct.eur | Active | Currency-specific grant for transactions.correct | — | — |
| transactions.cancel.usd | Active | Currency-specific grant for transactions.cancel | — | — |
| transactions.cancel.eur | Active | Currency-specific grant for transactions.cancel | — | — |
