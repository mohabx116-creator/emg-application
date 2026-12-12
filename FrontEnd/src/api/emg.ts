import axios from 'utils/axios';
import { compressEmgImage, type EmgImageCompressionOptions, type EmgImageCompressionResult } from 'utils/emgImageCompression';

export type EmgAttachmentUploadOptions = EmgImageCompressionOptions & { prepared?: boolean };

export function prepareEmgAttachment(file: File, options?: EmgImageCompressionOptions): Promise<EmgImageCompressionResult> {
  return compressEmgImage(file, options);
}

export type EmgProjectType = 'Structural' | 'Finishing';

export type EmgProject = {
  id: number;
  name: string;
  code: string;
  projectType?: EmgProjectType | null;
  officeSharePercentage?: number | null;
  executionSections?: string[];
  clientName: string;
  ownerName?: string;
  payerName?: string;
  location: string;
  status: string;
  engineerName: string;
  sections?: EmgFinalAccount['sections'];
  currencies?: EmgFinalAccount['currencies'];
  financialWarnings?: string[];
  historicalFundingUnknown?: boolean;
  historicalFundingBasis?: string;
  openMovements: number;
  totalIssued: number;
  totalReceived: number;
  totalWorks: number;
  totalPayments: number | null;
  cashBalance: number | null;
  clientBalance?: number | null;
  cashBalanceStatus: string;
  officeCashExpectation?: number | null;
  officeCashBalance?: number | null;
  totalConfirmedProjectCash?: number | null;
};

export type EmgWorkbookSheetPreview = {
  order: number;
  originalName: string;
  classification: string;
  recognized: boolean;
  isSourceData: boolean;
};

export type EmgWorkbookPreview = {
  fileName: string;
  sizeBytes: number;
  isValid: boolean;
  requiresReview: boolean;
  sheets: EmgWorkbookSheetPreview[];
  warnings: string[];
};

export type EmgWorkbookMigrationPlan = {
  mode: string;
  suggestedProjectName: string;
  suggestedProjectCode: string;
  suggestedClientName?: string;
  suggestedOwnerName?: string;
  suggestedPayerName?: string;
  suggestedLocation?: string;
  sheets: Array<{ order: number; originalName: string; classification: string; recognized: boolean; willCreateData: boolean; sourceRows: number; candidateRows: number; detectionProfile: string; confidence: string; diagnostics?: string[] }>;
  warnings: string[];
};

export type EmgFinalAccount = {
  clientBalance?: number | null;
  confirmedCashMovements?: Array<{
    currency: string;
    officeReceipts: number;
    engineerReceipts: number;
    unattributedReceipts: number;
    recordedExternalPayments: number;
    attributedReceiptsLessExternalPayments: number;
    engineerPayments?: number;
    engineerCustodyPositions?: Record<string, number>;
  }>;
  currencies?: Array<{
    currency: string;
    works: number;
    payments: number | null;
    cashBalance: number | null;
    officeFee: number;
    officePayments: number;
    officeOutstanding: number;
    referenceTransfers: number;
    actualOwnerReceipts?: number;
    actualOfficeSpending?: number;
    availableProjectLiquidity?: number;
    directOwnerPayments?: number;
    outstandingPartyLiabilities?: number;
    remainingOwnerFundingForWorks?: number;
    totalRemainingFromOwner?: number;
  }>;
  sections?: Array<{
    sectionKey?: string;
    fundingUnknown?: boolean;
    category: string;
    currency: string;
    works: number;
    allocatedFunding: number;
    fundingLessWorks: number;
    directOwnerFunding?: number;
    recognizedFunding?: number | null;
    clientBalance?: number | null;
    recognizedWorks?: number;
    allocatedReceiptFunding?: number;
    recognizedSectionFunding?: number | null;
  }>;
  financialWarnings?: string[];
  historicalFundingUnknown?: boolean;
  historicalFundingBasis?: string;
  historicalFundingAdjustments?: number;
  projectId: number;
  projectName: string;
  clientName: string;
  payerName: string;
  officeSharePercentage: number;
  totalIncoming: number;
  totalExpenses: number;
  supplierOutstanding: number;
  netBeforeOfficeShare: number;
  officeShareAmount: number;
  netAfterOfficeShare: number;
  payerBalance: number;
  balanceStatus: string;
  status: string;
  totalOutgoing?: number;
  officePaid?: number;
  officeNetDue?: number;
  officeAllocatedFunding?: number;
  officeActualPayments?: number;
  ownerPaymentsIncludingFees?: number | null;
  officeOutstandingAfterActual?: number;
  hasUnresolvedImportRecords?: boolean;
  outgoingByCategory?: Record<string, number>;
  incomingByCategory?: Record<string, number>;
  totalWorks?: number;
  totalPayments?: number | null;
  cashBalance?: number | null;
  cashBalanceStatus?: string;
  officeCashExpectation?: number | null;
  officeCashBalance?: number | null;
  totalConfirmedProjectCash?: number | null;
  siteSettlementTotal?: number;
  siteOfficeSettlementTotal?: number;
  siteOwnerSettlementTotal?: number;
};

export type EmgProjectReport = {
  projectType?: EmgProjectType | null;
  executionSections?: string[];
  finalAccount: EmgFinalAccount;
  movements: Array<{
    id: number;
    date: string;
    type: string;
    description: string;
    supplierName: string;
    currency: string;
    amount: number;
    status: string;
    reference: string;
    supplierInvoiceId?: number | null;
    supplierId?: number | null;
    contractorId?: number | null;
  }>;
  advances: Array<{
    id: number;
    date: string;
    clientName: string;
    payerName: string;
    currency: string;
    amount: number;
    allocated: number;
    remaining: number;
    status: string;
    reference: string;
  }>;
  supplierSupplies: Array<{
    id: number;
    date: string;
    supplierName: string;
    supplyType: string;
    itemName: string;
    unit: string;
    quantity: number;
    unitPrice: number;
    totalAmount: number;
    invoiceNumber: string;
  }>;
  supplierPayments: Array<{ id: number; date: string; supplierName: string; amount: number; method: string; reference: string }>;
  siteMovementSettlements: Array<{ id: number; siteMovementId: number | null; date: string; paymentSource: string; paymentMethod: string; amount: number; allocatedAmount: number; currency: string; reference: string; notes: string }>;
};

export type EmgHistoricalProjectReport = {
  projectId: number;
  totals: Array<{ ledgerStream: string; currency: string; amount: number; entryCount: number }>;
  openingBalances: Array<{ streamKey: string; currency: string; amount: number; sourceReference: string; provenanceJson: string }>;
  entries: Array<{ id: number; batchId: number; sourceFileName: string; sourceSha256: string; sheetName: string; sourceCoordinate: string; mappingFamily: string; businessEventType: string; ledgerStream: string; amount: number; currency: string; postedAtUtc: string; provenanceJson: string }>;
};

export type EmgContractorAccountBalance = {
  projectId: number;
  currency: string;
  obligation: number;
  paid: number;
  outstanding: number;
};

export type EmgContractorAccountSource = {
  contractorId: number;
  projectId: number;
  currency: string;
  sourceType: string;
  sourceId: number;
  obligation: number;
  paid: number;
  outstanding: number;
  statementId: number | null;
  movementId: number | null;
};

export type EmgContractor = {
  historicalBalances?: Array<{ projectId: number; projectName: string; currency: string; works: number; settlements: number }>;
  accountBalances?: EmgContractorAccountBalance[];
  accountSources?: EmgContractorAccountSource[];
  id: number;
  name: string;
  phone: string;
  taxNumber: string;
  notes: string;
  isActive: boolean;
};
export type EmgContract = { id: number; projectId: number; projectName: string; contractorId: number; contractorName: string; contractNumber: string; currency: string; status: string; itemCount: number };
export type EmgContractItem = { id: number; contractId: number; description: string; unit: string; approvedQuantity: number; unitRate: number; sourceReference: string; usedQuantity: number; remainingQuantity: number };
export type EmgContractorStatement = { id: number; projectId: number; projectName: string; contractorId: number; contractorName: string; contractId: number; contractNumber: string; periodFrom: string; periodTo: string; currency: string; status: string; grossAmount: number; previousPaymentsAmount: number; deductionsAmount: number; netAmount: number; sourceReference: string; lines: Array<{ id: number; contractItemId: number; description: string; sourceEntityType: string; sourceEntityId: number; quantity: number; unit: string; unitRate: number; grossAmount: number; sourceReference: string }> };
export type EmgContractorPayment = { id: number; projectId: number; projectName: string; contractorId: number; contractorStatementId: number | null; siteMovementId?: number | null; sourceEntityType?: string | null; sourceEntityId?: number | null; amount: number; currency: string; status: string; paymentDate: string; paymentMethod: string; paymentSource: string; reference: string; notes: string };
export type EmgEligibleContractorWork = { sourceEntityType: string; sourceEntityId: number; description: string; unit: string; quantity: number; unitRate: number; status: string; sourceReference: string; alreadyUsed: boolean };

export type EmgOperationalAudit = {
  projectId: number;
  excavationTotal: number;
  concreteTotal: number;
  steelTotal: number;
  finishingTotal: number;
  supplierSuppliesTotal: number;
  supplierPaymentsTotal: number;
  checks: Array<{ name: string; isValid: boolean; difference: number; message: string }>;
};

export type EmgStatementColumn = {
  column: string;
  heading: string;
  importedAmount: number | null;
  currentAmount: number | null;
  diagnosticAmount: number | null;
  unresolvedAmount: number;
  unresolvedCount: number;
  isOfficial: boolean;
  status: string;
  diagnostic: string;
};

export type EmgStatementDimension = {
  importedAmount: number;
  currentAmount: number;
  importedCount: number;
  currentCount: number;
  meaning: string;
};

export type EmgConsolidatedStatementRow = {
  currencies?: EmgFinalAccount['currencies'];
  totalWorks: number;
  totalPayments: number | null;
  cashBalance: number | null;
  projectId: number;
  projectCode: string;
  projectName: string;
  columns: EmgStatementColumn[];
  dimensions: {
    operationalCosts: EmgStatementDimension;
    supplierSupplies: EmgStatementDimension;
    supplierPayments: EmgStatementDimension;
    ownerFunding: EmgStatementDimension;
    advanceAllocations: EmgStatementDimension;
    officePayments: EmgStatementDimension;
    unresolvedFinancialRecords: EmgStatementDimension;
    siteSettlements?: EmgStatementDimension;
  };
  officeCashExpectation?: number | null;
  officeAccrual: {
    diagnosticAmount: number | null;
    officeSharePercentage: number;
    basisAmount: number;
    isOfficial: boolean;
    status: string;
    diagnostic: string;
  };
  netTransactionDiagnostics: Array<{ scenario: string; amount: number | null; formula: string; status: string }>;
  unresolvedRecords: Array<{
    entityType: string;
    entityId: number;
    amount: number;
    status: string;
    sourceText: string;
    sourceSheet: string;
    sourceRow: number | null;
    diagnostic: string;
  }>;
  isComplete: boolean;
  completenessStatus: string;
};

export type EmgConsolidatedStatementPreview = {
  generatedAtUtc: string;
  snapshotRule: string;
  projects: EmgConsolidatedStatementRow[];
};

export type EmgReportBuilderQuery = {
  projectIds?: number[] | null;
  fromDate?: string | null;
  toDate?: string | null;
  categories?: string[] | null;
  parties?: string[] | null;
  dimensions?: string[] | null;
  detailLevel: 'totals' | 'transactions' | 'both';
  groupBy?: string[] | null;
  columns?: string[] | null;
  snapshot: 'imported' | 'current' | 'both';
  sortBy: 'project' | 'category' | 'party' | 'date' | 'amount';
  includeUnresolved: boolean;
  currency?: string;
};

export type EmgReportBuilderPresentation = 'detailed' | 'consolidated' | 'custom';

export type EmgReportBuilderPreview = {
  generatedAtUtc: string;
  query: EmgReportBuilderQuery;
  visibleColumns: string[];
  summary: Array<{
    groupKey: string;
    groupLabel: string;
    importedAmount: number;
    currentAmount: number;
    unresolvedAmount: number;
    recordCount: number;
    unresolvedCount: number;
    isComplete: boolean;
  }>;
  transactions: Array<{
    projectId: number;
    projectCode: string;
    projectName: string;
    entityType: string;
    entityId: number;
    category: string;
    dimension: string;
    party: string;
    transactionDate: string | null;
    importedAmount: number;
    currentAmount: number;
    unresolvedAmount: number;
    status: string;
    sourceText: string;
    sourceSheet: string;
    sourceRow: number | null;
    isUnresolved: boolean;
    diagnostic: string;
    currency: string;
  }>;
  warnings: string[];
  isComplete: boolean;
};

export type EmgSiteMovement = {
  id: number;
  projectId: number;
  projectName: string;
  supplierId: number | null;
  supplierName: string;
  contractorId: number | null;
  contractorName: string;
  counterpartyType: string;
  currency: string;
  fundingSource: string;
  recipient: string;
  workCategory: string;
  movementType: string;
  description: string;
  unit: string;
  quantity: number | null;
  unitPrice: number | null;
  totalAmount: number;
  movementDate: string;
  status: string;
  reference: string;
  details: string;
  expenseCategory: string;
  paidTo: string;
  paymentMethod: string;
  isPaid: boolean;
  paidAmount?: number;
  outstandingAmount?: number;
  paymentState?: string;
  settlements?: EmgSiteMovementSettlement[];
  invoiceId?: number | null;
};
export type EmgSiteMovementSettlement = {
  id: number;
  projectId: number;
  siteMovementId: number;
  amount: number;
  allocatedAmount: number;
  currency: string;
  paymentDate: string;
  paymentMethod: string;
  paymentSource: string;
  reference: string;
  notes: string;
  status: string;
  createdAtUtc: string;
};
export type EmgEntrySuggestion = {
  suggestedMovementType: string;
  suggestedEntryKind: string;
  suggestedExpenseCategory: string;
  suggestedUnit: string;
  matchedSupplierName: string | null;
  confidence: number;
  requiresConfirmation: boolean;
  alternatives: string[];
  checks: string[];
  explanation: string;
};
export type EmgAttachment = {
  id: number;
  entityType: string;
  entityId: number;
  originalFileName: string;
  contentType: string;
  sizeInBytes: number;
  uploadedByUserId: number | null;
  uploadedAtUtc: string;
};
export type EmgWorkflowResult = {
  entityType: string;
  entityId: number;
  previousStatus: string;
  currentStatus: string;
  action: string;
  actionDateUtc: string;
};
export type EmgWorkflowAudit = {
  entityType: string;
  entityId: number;
  status: string;
  canApprove: boolean;
  canPost: boolean;
  canSubmit: boolean;
  canAcceptTechnically: boolean;
  canApproveFinancially: boolean;
  canReject: boolean;
  canCorrectSupply: boolean;
  rejectionReason: string | null;
  blockingChecks: string[];
  warnings: string[];
};
export type EmgWorkflowReviewItem = {
  entityType: string;
  entityId: number;
  projectId: number;
  projectName: string;
  description: string;
  amount: number;
  status: string;
  date: string;
  hasAttachment: boolean;
  canApprove: boolean;
  canPost: boolean;
  canAcceptTechnically: boolean;
  canApproveFinancially: boolean;
  canReject: boolean;
  blockingChecks: string[];
  warnings: string[];
};

export type EmgSupplier = {
  id: number;
  name: string;
  supplierType: string;
  phone: string;
  taxNumber: string;
  notes: string;
  isActive: boolean;
  suppliesCount: number;
  totalSupplies: number;
  totalPaid: number;
  remaining: number;
};
export type EmgSupply = {
  id: number;
  supplierId: number;
  supplierName: string;
  projectId: number;
  projectName: string;
  supplyType: string;
  itemName: string;
  unit: string;
  quantity: number;
  unitPrice: number;
  totalAmount: number;
  paidAmount: number;
  remainingAmount: number;
  supplyDate: string;
  invoiceNumber: string;
  notes: string;
  status: string;
};
export type EmgSupplyCorrection = Pick<EmgSupply, 'supplyType' | 'itemName' | 'unit' | 'quantity' | 'unitPrice' | 'invoiceNumber'>;
export type EmgSupplierInvoice = {
  id: number;
  supplierId: number;
  projectId: number;
  siteMovementId: number | null;
  invoiceNumber: string;
  currency: string;
  totalAmount: number;
  paidAmount: number;
  outstandingAmount: number;
  lines: Array<{ id: number; supplyId: number; description: string; unit: string; quantity: number; unitPrice: number; totalAmount: number }>;
};
export type EmgExcavation = {
  currency?: string;
  id: number;
  projectId: number;
  projectName: string;
  supplierId: number | null;
  supplierName: string;
  calculationMethod: string;
  valuationBasis?: string;
  length: number | null;
  width: number | null;
  depth: number | null;
  calculatedQuantity: number | null;
  unit: string;
  unitPrice: number | null;
  totalAmount: number;
  soilType: string;
  description: string;
  excavationDate: string;
  status: string;
  notes: string;
};
export type EmgConcrete = {
  id: number;
  projectId: number;
  projectName: string;
  supplierId: number | null;
  supplierName: string;
  concreteType: string;
  elementType: string;
  mixGrade: string;
  valuationBasis?: string;
  quantity: number | null;
  unit: string;
  unitPrice: number | null;
  totalAmount: number;
  pourDate: string;
  deliveryNoteNumber: string;
  description: string;
  status: string;
  notes: string;
};
export type EmgFinishing = {
  id: number;
  projectId: number;
  projectName: string;
  supplierId: number | null;
  supplierName: string;
  workType: string;
  areaName: string;
  valuationBasis?: string;
  quantity: number | null;
  unit: string;
  unitPrice: number | null;
  totalAmount: number;
  workDate: string;
  description: string;
  status: string;
  notes: string;
};
export type EmgSteel = {
  id: number;
  projectId: number;
  projectName: string;
  supplierId: number | null;
  supplierName: string;
  operationType: string;
  steelType: string;
  barDiameter: string;
  grade: string;
  valuationBasis?: string;
  quantity: number | null;
  unit: string;
  unitPrice: number | null;
  totalAmount: number;
  operationDate: string;
  deliveryNoteNumber: string;
  description: string;
  status: string;
  notes: string;
};
export type EmgSupplierPayment = {
  id: number;
  supplierId: number;
  projectId: number | null;
  projectName: string;
  supplyId: number | null;
  sourceEntityType?: string | null;
  sourceEntityId?: number | null;
  amount: number;
  paymentDate: string;
  paymentMethod: string;
  reference: string;
  notes: string;
  status: string;
  paymentSource: string;
};
export type EmgSupplierObligation = {
  sourceEntityType: 'excavation' | 'concrete' | 'steel' | 'finishing';
  sourceEntityId: number;
  projectId: number;
  projectName: string;
  sectionName: string;
  description: string;
  currency: string;
  valuationBasis: string;
  quantity: number | null;
  unitPrice: number | null;
  unit: string;
  totalAmount: number;
  paidAmount: number;
  remainingAmount: number;
  obligationDate: string;
  status: string;
};
export type EmgSupplierCredit = {
  resolutionId: number;
  projectId: number;
  currency: string;
  remainingAmount: number;
};
export type EmgAdvance = {
  currency: string;
  id: number;
  projectId: number;
  projectName: string;
  clientName: string;
  payerName: string;
  amount: number;
  allocatedAmount: number;
  remainingAmount: number;
  unallocatedAmount: number;
  dueFromPayer: number;
  balanceStatus: string;
  paymentDate: string | null;
  paymentMethod: string;
  reference: string;
  status: string;
  notes: string;
  receivingCustody?: 'office' | 'engineer' | null;
  receivingCustodianId?: number | null;
  receivingCustodyBasis?: 'explicit' | 'policy_default' | 'historical_unattributed' | null;
  linkedSettlementAmount?: number;
  legacyAllocatedAmount?: number;
};
export type EmgAdvanceAllocation = {
  id: number;
  advancePaymentId: number;
  siteMovementId: number | null;
  supplierPaymentId: number | null;
  contractorPaymentId?: number | null;
  siteMovementSettlementId?: number | null;
  sourceEntityType?: string | null;
  sourceEntityId?: number | null;
  accountCategory: string;
  amount: number;
  allocationDate: string;
  notes: string;
};

export type EmgSettlementTarget = {
  targetKind: 'supplier' | 'contractor' | 'partyless';
  sourceEntityType: string;
  sourceEntityId: number;
  partyId: number | null;
  partyName: string;
  description: string;
  accountCategory: string;
  currency: string;
  totalAmount: number;
  paidAmount: number;
  remainingAmount: number;
  businessDate: string | null;
};

export type EmgAdvanceSettlementTargetsResponse = {
  advancePaymentId: number;
  projectId: number;
  currency: string;
  receiptAmount: number;
  linkedSettlementsTotal: number;
  legacyAllocationsTotal: number;
  remainingReceiptCapacity: number;
  payingCustody: 'office' | 'engineer';
  payingCustodianId: number | null;
  availableCustodyCash: number;
  maxDistributableAmount: number;
  targets: EmgSettlementTarget[];
};

export type EmgReceiptSettlementItemInput = {
  targetKind: 'supplier' | 'contractor' | 'partyless';
  sourceEntityType: string;
  sourceEntityId: number;
  amount: number;
  reference?: string;
  notes?: string;
};

export type EmgAdvanceSettlementHistoryRow = {
  allocationId: number;
  targetKind: 'supplier' | 'contractor' | 'partyless';
  paymentEntityType: string;
  paymentId: number;
  sourceEntityType?: string | null;
  sourceEntityId?: number | null;
  partyId: number | null;
  partyName: string;
  obligationDescription: string;
  accountCategory: string;
  amount: number;
  currency: string;
  paymentDate: string;
  paymentSource: string;
  payingCustodianId: number | null;
  reference: string;
  notes: string;
  status: string;
};

export type EmgAdvanceAllocationTarget = {
  kind: string;
  id: number;
  description: string;
  currency: string;
  amount: number;
  remaining: number;
  accountCategory?: string | null;
};
export type EmgAttendance = {
  id: number;
  userId: number;
  userName: string;
  attendanceDate: string;
  checkInAtUtc: string;
  checkOutAtUtc: string | null;
  status: string;
  notes: string;
};
export type EmgNotification = {
  id: number;
  type: string;
  title: string;
  message: string;
  entityType: string;
  entityId: number | null;
  isRead: boolean;
  createdAtUtc: string;
};
export type EmgSearchResult = {
  entityType: string;
  entityId: number;
  title: string;
  subtitle: string;
  projectId: number | null;
  status: string;
};
export type EmgProfile = {
  id: number;
  userName: string;
  email: string;
  displayName: string;
  profileImagePath: string | null;
  mustChangePassword: boolean;
};
export type EmgUser = {
  id: number;
  userName: string;
  email: string;
  displayName: string;
  isActive: boolean;
  mustChangePassword: boolean;
  roles: string[];
  projectIds: number[];
};
export type EmgPermission = {
  id: number;
  code: string;
  displayName: string;
  scope?: 'all' | 'assigned' | 'own';
};
export type EmgRole = { id: number; name: string; displayName: string; permissions: EmgPermission[] };
export type EmgSecurityAuditLog = {
  id: number;
  action: string;
  entityType: string;
  entityId: number | null;
  details: string;
  createdAtUtc: string;
  userName: string;
};

export async function getEmgProjects(): Promise<EmgProject[]> {
  const response = await axios.get<EmgProject[]>('/api/projects');
  return response.data;
}

export async function getEmgConsolidatedStatementPreview(): Promise<EmgConsolidatedStatementPreview> {
  return (await axios.get<EmgConsolidatedStatementPreview>('/api/reports/consolidated/master-statement/preview')).data;
}

export async function runEmgReportBuilder(query: EmgReportBuilderQuery): Promise<EmgReportBuilderPreview> {
  return (await axios.post<EmgReportBuilderPreview>('/api/reports/builder/preview', query)).data;
}

export async function downloadEmgReportBuilderWorkbook(query: EmgReportBuilderQuery, presentation: EmgReportBuilderPresentation): Promise<void> {
  let workbook: Blob;
  try {
    const response = await axios.post<Blob>('/api/reports/builder/export.xlsx', { query, presentation }, { responseType: 'blob', timeout: 180_000 });
    workbook = response.data;
  } catch (reason) {
    let message = 'تعذّر إنشاء ملف Excel. تحقق من الفلاتر وصلاحية التصدير.';
    if (reason instanceof Blob && reason.type.includes('json')) {
      const error = await reason.text().then(text => JSON.parse(text)).catch(() => null);
      if (typeof error?.message === 'string') message = error.message;
    }
    throw new Error(message);
  }
  if (workbook.type !== 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' || workbook.size === 0) {
    throw new Error('استجابة التصدير ليست ملف Excel صالحًا.');
  }
  const url = URL.createObjectURL(workbook);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = 'emg-financial-report.xlsx';
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  anchor.remove();
  window.setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export async function previewEmgWorkbook(file: File): Promise<EmgWorkbookPreview> {
  const body = new FormData();
  body.append('file', file);
  return (await axios.post<EmgWorkbookPreview>('/api/imports/workbook-preview', body, { timeout: 300_000 })).data;
}

export async function buildEmgNewProjectPlan(file: File): Promise<EmgWorkbookMigrationPlan> {
  const body = new FormData();
  body.append('file', file);
  return (await axios.post<EmgWorkbookMigrationPlan>('/api/imports/new-project-plan', body, { timeout: 300_000 })).data;
}

export async function buildEmgExistingProjectPlan(file: File, projectId: number): Promise<EmgWorkbookMigrationPlan> {
  const body = new FormData();
  body.append('file', file);
  body.append('projectId', String(projectId));
  return (await axios.post<EmgWorkbookMigrationPlan>('/api/imports/existing-project-plan', body, { timeout: 300_000 })).data;
}

export async function commitEmgNewProject(file: File, values: { name?: string; code?: string; clientName?: string; location?: string; engineerName?: string }) {
  const body = new FormData();
  body.append('file', file);
  if (values.name) body.append('projectName', values.name);
  if (values.code) body.append('projectCode', values.code);
  if (values.clientName) body.append('clientName', values.clientName);
  if (values.location) body.append('location', values.location);
  if (values.engineerName) body.append('engineerName', values.engineerName);
  return (await axios.post<{ projectId: number; name: string; code: string; sourceFileName: string; attachmentId: number; status: string; siteMovementsImported: number; excavationRecordsImported: number; concreteRecordsImported: number; steelRecordsImported: number; finishingRecordsImported: number; supplierSuppliesImported: number; supplierPaymentsImported: number; advancePaymentsImported: number; advanceAllocationsImported: number }>('/api/imports/commit-new-project', body, { timeout: 300_000 })).data;
}

export async function commitEmgExistingProject(file: File, projectId: number) {
  const body = new FormData();
  body.append('file', file);
  body.append('projectId', String(projectId));
  return (await axios.post<{ projectId: number; name: string; code: string; sourceFileName: string; attachmentId: number; status: string; siteMovementsImported: number; excavationRecordsImported: number; concreteRecordsImported: number; steelRecordsImported: number; finishingRecordsImported: number; supplierSuppliesImported: number; supplierPaymentsImported: number; advancePaymentsImported: number; advanceAllocationsImported: number }>('/api/imports/existing-project-update', body, { timeout: 300_000 })).data;
}

export type EmgApprovedHistoryResult = {
  projectId: number;
  name: string;
  code: string;
  sourceFileName: string;
  attachmentId: number;
  siteMovementsImported: number;
  supplierSuppliesImported: number;
  supplierPaymentsImported: number;
  advancePaymentsImported: number;
};

export async function commitEmgApprovedHistory(file: File, projectId: number | null, closedThrough: string, confirmedApproved: boolean) {
  const form = new FormData();
  form.append('file', file);
  if (projectId !== null) form.append('projectId', String(projectId));
  form.append('closedThrough', closedThrough);
  form.append('confirmedApproved', String(confirmedApproved));
  return (await axios.post<EmgApprovedHistoryResult>('/api/imports/approved-history', form, { timeout: 300_000 })).data;
}

export async function createEmgProject(payload: Record<string, unknown>): Promise<EmgProject> {
  const response = await axios.post<EmgProject>('/api/projects', payload);
  return response.data;
}

export async function getEmgProject(id: number): Promise<EmgProject> {
  const response = await axios.get<EmgProject>(`/api/projects/${id}`);
  return response.data;
}

export async function updateEmgProject(id: number, payload: Record<string, unknown>): Promise<EmgProject> {
  return (await axios.put<EmgProject>(`/api/projects/${id}`, payload)).data;
}

export async function getEmgProjectReport(id: number): Promise<EmgProjectReport> {
  const response = await axios.get<EmgProjectReport>(`/api/reports/projects/${id}`);
  return response.data;
}

export async function getEmgHistoricalProjectReport(id: number): Promise<EmgHistoricalProjectReport> {
  return (await axios.get<EmgHistoricalProjectReport>(`/api/reports/projects/${id}/historical`)).data;
}

export async function getEmgProjectAudit(id: number): Promise<EmgOperationalAudit> {
  const response = await axios.get<EmgOperationalAudit>(`/api/reports/projects/${id}/audit`);
  return response.data;
}

export async function getEmgRoleAudit(): Promise<EmgSecurityAuditLog[]> {
  const response = await axios.get<EmgSecurityAuditLog[]>('/api/roles/audit');
  return response.data;
}

export type EmgFinishingLine = {
  section: string;
  item: string;
  party: string;
  unit: string;
  rate: number | null;
  currency: string;
  date: string | null;
  quantity: number | null;
  value: number;
  source: string;
  id: number;
  reference: string;
};

export type EmgFinishingPeriodItem = {
  section: string;
  item: string;
  party: string;
  unit: string;
  rate: number | null;
  currency: string;
  previousQuantity: number | null;
  currentQuantity: number | null;
  cumulativeQuantity: number | null;
  undatedQuantity: number | null;
  previousValue: number;
  currentValue: number;
  cumulativeValue: number;
  undatedValue: number;
};

export type EmgFinishingReport = {
  from: string | null;
  to: string | null;
  executionSections: string[];
  finalAccount: EmgFinalAccount;
  items: EmgFinishingPeriodItem[];
  lines: EmgFinishingLine[];
};

export async function getEmgFinishingReport(id: number, from?: string, to?: string): Promise<EmgFinishingReport> {
  const params: Record<string, string> = {};
  if (from) params.from = from;
  if (to) params.to = to;
  const response = await axios.get<EmgFinishingReport>(`/api/reports/projects/${id}/finishing`, { params });
  return response.data;
}

export async function downloadEmgFinishingWorkbook(id: number, from?: string, to?: string): Promise<void> {
  const params: Record<string, string> = {};
  if (from) params.from = from;
  if (to) params.to = to;
  const response = await axios.get(`/api/reports/projects/${id}/finishing.xlsx`, {
    params,
    responseType: 'blob',
    timeout: 180_000
  });
  const url = URL.createObjectURL(response.data);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = `project-${id}-finishing.xlsx`;
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  window.setTimeout(() => {
    URL.revokeObjectURL(url);
    anchor.remove();
  }, 1000);
}

export async function downloadEmgProjectWorkbook(id: number): Promise<void> {
  const response = await axios.get(`/api/reports/projects/${id}.xlsx`, { responseType: 'blob', timeout: 180_000 });
  const url = URL.createObjectURL(response.data);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = `project-${id}-report.xlsx`;
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  window.setTimeout(() => {
    URL.revokeObjectURL(url);
    anchor.remove();
  }, 1000);
}
export async function downloadEmgProjectMovementsCsv(id: number): Promise<void> {
  const response = await axios.get(`/api/reports/projects/${id}/movements.csv`, { responseType: 'blob' });
  const url = URL.createObjectURL(response.data);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = `project-${id}-movements.csv`;
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  window.setTimeout(() => {
    URL.revokeObjectURL(url);
    anchor.remove();
  }, 1000);
}

export async function getEmgSiteMovements(projectId: number): Promise<EmgSiteMovement[]> {
  const response = await axios.get<EmgSiteMovement[]>('/api/site-movements', { params: { projectId } });
  return response.data;
}
export async function getEmgSiteMovement(id: number): Promise<EmgSiteMovement> {
  return (await axios.get<EmgSiteMovement>(`/api/site-movements/${id}`)).data;
}
export async function getEmgSiteMovementSettlements(id: number): Promise<EmgSiteMovementSettlement[]> {
  return (await axios.get<EmgSiteMovementSettlement[]>(`/api/site-movements/${id}/settlements`)).data;
}
export async function createEmgSiteMovementSettlement(id: number, payload: Record<string, unknown>): Promise<EmgSiteMovementSettlement> {
  return (await axios.post<EmgSiteMovementSettlement>(`/api/site-movements/${id}/settlements`, payload)).data;
}
export async function updateEmgSiteMovement(id: number, payload: Record<string, unknown>): Promise<EmgSiteMovement> {
  return (await axios.put<EmgSiteMovement>(`/api/site-movements/${id}`, payload)).data;
}
export async function deleteEmgSiteMovement(id: number): Promise<void> {
  await axios.delete(`/api/site-movements/${id}`);
}
export async function correctEmgTransaction(entityType: string, entityId: number, values: Record<string, unknown>, reason: string, previewStateVersion?: string): Promise<void> {
  await axios.put(`/api/transactions/${encodeURIComponent(entityType)}/${entityId}`, { values, reason, previewStateVersion });
}
export type EmgTransactionImpactPreview = {
  entityType: string; entityId: number; originalAmount: number; proposedAmount: number; existingPayments: number;
  remainingLiability: number; existingAllocations: number; currentWorks: number; proposedWorks: number;
  ownerFundingImpact: number; officeCustodyImpact: number; engineerCustodyImpact: number; partyLiabilityImpact: number;
  requiresResolution: boolean; blockingDependencies: string[]; stateVersion: string;
};
export async function previewEmgTransaction(entityType: string, entityId: number, values: Record<string, unknown>): Promise<EmgTransactionImpactPreview> {
  return (await axios.post<EmgTransactionImpactPreview>(`/api/transactions/${encodeURIComponent(entityType)}/${entityId}/impact-preview`, { values, reason: 'معاينة مالية' })).data;
}
export async function createEmgFinancialResolution(entityType: string, entityId: number, payload: Record<string, unknown>): Promise<Record<string, unknown>> {
  return (await axios.post(`/api/transactions/${encodeURIComponent(entityType)}/${entityId}/resolution`, payload)).data;
}
export async function cancelEmgSupplierSupplyWithResolution(supplyId: number, payload: Record<string, unknown>): Promise<Record<string, unknown>> {
  return (await axios.post(`/api/transactions/supplier-supply/${supplyId}/cancel-with-resolution`, payload)).data;
}
export async function consumeEmgCredit(resolutionId: number, amount: number, reason: string, targetEntityType: string, targetEntityId: number): Promise<Record<string, unknown>> {
  return (await axios.post(`/api/transactions/resolutions/${resolutionId}/consume`, { amount, reason, targetEntityType, targetEntityId })).data;
}
export async function deleteEmgTransaction(entityType: string, entityId: number, reason = 'إلغاء من شاشة العمليات', previewStateVersion?: string): Promise<void> {
  const stateVersion = previewStateVersion ?? (await previewEmgTransaction(entityType, entityId, {})).stateVersion;
  await axios.delete(`/api/transactions/${encodeURIComponent(entityType)}/${entityId}`, { data: { reason, previewStateVersion: stateVersion } });
}
export async function cancelEmgTransaction(entityType: string, entityId: number, reason: string, previewStateVersion?: string): Promise<void> {
  await deleteEmgTransaction(entityType, entityId, reason, previewStateVersion);
}
export async function getEmgAttachments(entityType: string, entityId: number): Promise<EmgAttachment[]> {
  return (await axios.get<EmgAttachment[]>(`/api/attachments/${entityType}/${entityId}`)).data;
}
export async function getEmgWorkflowHistory(entityType: string, entityId: number): Promise<EmgWorkflowResult[]> {
  return (await axios.get<EmgWorkflowResult[]>(`/api/workflow/${entityType}/${entityId}/history`)).data;
}
export async function getEmgWorkflowAudit(entityType: string, entityId: number): Promise<EmgWorkflowAudit> {
  return (await axios.get<EmgWorkflowAudit>(`/api/workflow/${entityType}/${entityId}/audit`)).data;
}
export async function downloadEmgAttachment(id: number, fileName: string): Promise<void> {
  const response = await axios.get(`/api/attachments/${id}/download`, { responseType: 'blob' });
  const url = URL.createObjectURL(response.data);
  const anchor = document.createElement('a');
  anchor.href = url;
  anchor.download = fileName;
  anchor.style.display = 'none';
  document.body.appendChild(anchor);
  anchor.click();
  window.setTimeout(() => {
    URL.revokeObjectURL(url);
    anchor.remove();
  }, 1000);
}
export async function getEmgAttachmentPreviewUrl(id: number): Promise<string> {
  const response = await axios.get(`/api/attachments/${id}/download`, { responseType: 'blob' });
  return URL.createObjectURL(response.data);
}

export async function createEmgSiteMovement(payload: Record<string, unknown>): Promise<EmgSiteMovement> {
  const response = await axios.post<EmgSiteMovement>('/api/site-movements', payload);
  return response.data;
}
export async function createEmgSiteMovementBatch(payload: { movements: Record<string, unknown>[]; initialSettlement?: Record<string, unknown> | null }): Promise<EmgSiteMovement[]> {
  const response = await axios.post<EmgSiteMovement[]>('/api/site-movements/batch', payload);
  return response.data;
}
export async function createEmgSupplierInvoice(payload: Record<string, unknown>): Promise<EmgSupplierInvoice> {
  const response = await axios.post<EmgSupplierInvoice>('/api/suppliers/invoices', payload);
  return response.data;
}
export async function deleteEmgSupplierInvoice(id: number): Promise<void> {
  await axios.delete(`/api/suppliers/invoices/${id}`);
}
export async function suggestEmgEntry(payload: Record<string, unknown>): Promise<EmgEntrySuggestion> {
  const response = await axios.post<EmgEntrySuggestion>('/api/intelligence/entry/suggest', payload);
  return response.data;
}
export async function uploadEmgAttachment(
  entityType: string,
  entityId: number,
  file: File,
  options?: EmgAttachmentUploadOptions
): Promise<void> {
  const prepared = options?.prepared
    ? { file, originalBytes: file.size, preparedBytes: file.size, compressed: false, status: 'unchanged' as const }
    : await compressEmgImage(file, options);
  const body = new FormData();
  body.append('file', prepared.file);
  await axios.post(`/api/attachments/${entityType}/${entityId}`, body, {
    timeout: 60_000,
    headers: { Accept: 'application/json' }
  });
}
export async function executeEmgWorkflow(entityType: string, entityId: number, action: string, notes?: string): Promise<void> {
  await axios.post(`/api/workflow/${entityType}/${entityId}/${encodeURIComponent(action)}`, { notes: notes || null });
}

export async function correctEmgSupply(id: number, correction: EmgSupplyCorrection): Promise<void> {
  await axios.post(`/api/workflow/supplier-supply/${id}/correction`, correction);
}

export type EmgSupplierDirectoryItem = { id: number; name: string; supplierType: string; phone: string; isActive: boolean };
export type EmgContractorDirectoryItem = { id: number; name: string; phone: string; isActive: boolean };

export async function getEmgSupplierDirectory(search?: string): Promise<EmgSupplierDirectoryItem[]> {
  const response = await axios.get<EmgSupplierDirectoryItem[]>('/api/suppliers/directory', { params: search ? { search } : undefined });
  return response.data;
}

export async function getEmgContractorDirectory(search?: string): Promise<EmgContractorDirectoryItem[]> {
  const response = await axios.get<EmgContractorDirectoryItem[]>('/api/contractors/directory', { params: search ? { search } : undefined });
  return response.data;
}

export async function getEmgSuppliers(): Promise<EmgSupplier[]> {
  const response = await axios.get<EmgSupplier[]>('/api/suppliers');
  return response.data;
}

export async function createEmgSupplier(payload: Record<string, unknown>): Promise<EmgSupplier> {
  const response = await axios.post<EmgSupplier>('/api/suppliers', payload);
  return response.data;
}

export async function getEmgSupplier(id: number): Promise<EmgSupplier> {
  return (await axios.get<EmgSupplier>(`/api/suppliers/${id}`)).data;
}
export async function getEmgSupplierSupplies(id: number): Promise<EmgSupply[]> {
  return (await axios.get<EmgSupply[]>(`/api/suppliers/${id}/supplies`)).data;
}
export async function getEmgSupplierObligations(id: number): Promise<EmgSupplierObligation[]> {
  return (await axios.get<EmgSupplierObligation[]>(`/api/suppliers/${id}/obligations`)).data;
}
export async function getEmgSupplierPayments(id: number): Promise<EmgSupplierPayment[]> {
  return (await axios.get<EmgSupplierPayment[]>(`/api/suppliers/${id}/payments`)).data;
}
export async function getEmgSupplierCredits(id: number): Promise<EmgSupplierCredit[]> {
  return (await axios.get<EmgSupplierCredit[]>(`/api/suppliers/${id}/credits`)).data;
}
export async function createEmgSupply(id: number, payload: Record<string, unknown>): Promise<EmgSupply> {
  return (await axios.post<EmgSupply>(`/api/suppliers/${id}/supplies`, payload)).data;
}
export async function createEmgSupplierPayment(id: number, payload: Record<string, unknown>): Promise<EmgSupplierPayment> {
  return (await axios.post<EmgSupplierPayment>(`/api/suppliers/${id}/payments`, payload)).data;
}
export async function getEmgContractors(): Promise<EmgContractor[]> { return (await axios.get<EmgContractor[]>('/api/contractors')).data; }
export type EmgWorkCategory = { id: number; projectId: number | null; name: string; classification: string; isActive: boolean };
export async function getEmgWorkCategories(projectId?: number, classification?: string): Promise<EmgWorkCategory[]> {
  return (await axios.get<EmgWorkCategory[]>('/api/work-categories', { params: { projectId, classification } })).data;
}
export async function createEmgWorkCategory(payload: Record<string, unknown>): Promise<EmgWorkCategory> {
  return (await axios.post<EmgWorkCategory>('/api/work-categories', payload)).data;
}
export async function createEmgContractor(payload: Record<string, unknown>): Promise<EmgContractor> { return (await axios.post<EmgContractor>('/api/contractors', payload)).data; }
export async function getEmgContractorContracts(projectId?: number, contractorId?: number): Promise<EmgContract[]> { return (await axios.get<EmgContract[]>('/api/contractors/contracts', { params: { projectId, contractorId } })).data; }
export async function createEmgContract(contractorId: number, payload: Record<string, unknown>): Promise<EmgContract> { return (await axios.post<EmgContract>(`/api/contractors/${contractorId}/contracts`, payload)).data; }
export async function getEmgContractItems(contractId: number): Promise<EmgContractItem[]> { return (await axios.get<EmgContractItem[]>(`/api/contractors/contracts/${contractId}/items`)).data; }
export async function getEmgEligibleContractorWork(contractId: number): Promise<EmgEligibleContractorWork[]> { return (await axios.get<EmgEligibleContractorWork[]>(`/api/contractors/contracts/${contractId}/eligible-work`)).data; }
export async function createEmgContractItem(contractId: number, payload: Record<string, unknown>): Promise<EmgContractItem> { return (await axios.post<EmgContractItem>(`/api/contractors/contracts/${contractId}/items`, payload)).data; }
export async function getEmgContractorStatements(projectId?: number): Promise<EmgContractorStatement[]> { return (await axios.get<EmgContractorStatement[]>('/api/contractors/statements', { params: { projectId } })).data; }
export async function getEmgContractorPayments(projectId?: number, contractorId?: number): Promise<EmgContractorPayment[]> { return (await axios.get<EmgContractorPayment[]>('/api/contractors/payments', { params: { projectId, contractorId } })).data; }
export async function createEmgContractorDraft(payload: Record<string, unknown>): Promise<EmgContractorStatement> { return (await axios.post<EmgContractorStatement>('/api/contractors/statements/draft', payload)).data; }
export async function createEmgContractorStatement(payload: Record<string, unknown>): Promise<EmgContractorStatement> { return (await axios.post<EmgContractorStatement>('/api/contractors/statements', payload)).data; }
export async function createEmgContractorPayment(contractorId: number, payload: Record<string, unknown>): Promise<EmgContractorPayment> { return (await axios.post<EmgContractorPayment>(`/api/contractors/${contractorId}/payments`, payload)).data; }
export async function cancelEmgContractorStatementWithResolution(statementId: number, payload: Record<string, unknown>): Promise<Record<string, unknown>> { return (await axios.post(`/api/transactions/contractor-statement/${statementId}/cancel-with-resolution`, payload)).data; }
export async function consumeEmgContractorCredit(resolutionId: number, amount: number, reason: string, targetStatementId: number): Promise<Record<string, unknown>> { return consumeEmgCredit(resolutionId, amount, reason, 'contractor-statement', targetStatementId); }
export async function downloadEmgContractorDraft(id: number): Promise<Blob> { return (await axios.get(`/api/contractors/statements/${id}.xlsx`, { responseType: 'blob', timeout: 180_000 })).data; }
export async function getEmgExcavation(projectId: number): Promise<EmgExcavation[]> {
  return (await axios.get<EmgExcavation[]>('/api/excavation', { params: { projectId } })).data;
}
export async function createEmgExcavation(payload: Record<string, unknown>): Promise<EmgExcavation> {
  return (await axios.post<EmgExcavation>('/api/excavation', payload)).data;
}
export async function getEmgConcrete(projectId: number): Promise<EmgConcrete[]> {
  return (await axios.get<EmgConcrete[]>('/api/concrete', { params: { projectId } })).data;
}
export async function createEmgConcrete(payload: Record<string, unknown>): Promise<EmgConcrete> {
  return (await axios.post<EmgConcrete>('/api/concrete', payload)).data;
}
export async function getEmgFinishing(projectId: number): Promise<EmgFinishing[]> {
  return (await axios.get<EmgFinishing[]>('/api/finishing', { params: { projectId } })).data;
}
export async function createEmgFinishing(payload: Record<string, unknown>): Promise<EmgFinishing> {
  return (await axios.post<EmgFinishing>('/api/finishing', payload)).data;
}
export async function getEmgSteel(projectId: number): Promise<EmgSteel[]> {
  return (await axios.get<EmgSteel[]>('/api/steel', { params: { projectId } })).data;
}
export async function createEmgSteel(payload: Record<string, unknown>): Promise<EmgSteel> {
  return (await axios.post<EmgSteel>('/api/steel', payload)).data;
}
export type EmgAdvanceLiquidityDetail = {
  recognizedOwnerFunding: number | null;
  officeReceipts: number;
  engineerReceipts: number;
  unattributedReceipts: number;
  directOwnerSettlements: number;
  activeAllocations: number;
  unallocatedReceiptCapacity: number | null;
  recognizedWorks: number;
  effectiveSettlements: number;
  actualOutgoingPayments: number;
  actualRefundsToOffice: number;
  actualRefundsToEngineers: number;
  totalActualCustodyRefunds: number;
  netActualCustodyExpenditure: number;
  restrictedMaterialReservationBalance: number;
  officeCash: number;
  engineerCash: number;
  combinedConfirmedCustody: number;
  clientAccountingBalance: number | null;
  officeFeeEntitlement: number;
  officeFeePayments: number;
  outstandingSupplierObligations: number | null;
  outstandingContractorObligations: number | null;
  unrestrictedPartyCredit: number | null;
  historicalFundingUnknown: boolean;
  warnings: string[];
  engineerCustodyPositions?: Record<string, number> | null;
};
export type EmgAdvanceCurrencyTotal = {
  currency: string;
  works: number;
  payments: number | null;
  allocated: number | null;
  cashBalance: number | null;
  liquidity?: EmgAdvanceLiquidityDetail | null;
};
export type EmgAdvanceLedger = {
  fundingEntries: Array<{ kind: 'advance' | 'historical' | 'direct'; advance: EmgAdvance | null;
    historical: EmgAdvanceLedger['historical'][number] | null; direct: EmgAdvanceLedger['directFunding'][number] | null }>;
  allocationEntries: Array<{ projectId: number; currency: string; allocation: EmgAdvanceAllocation | null;
    historical: EmgAdvanceLedger['historical'][number] | null }>;
  directFunding: Array<{ id: number; projectId: number; projectName: string; source: string; party: string; date: string | null; amount: number; currency: string; reference: string }>;
  receipts: EmgAdvance[];
  historical: Array<{ id: number; projectId: number; projectName: string; workbook: string; sheet: string; cell: string;
    date: string | null; description: string; category: string; amount: number; currency: string; basis: string;
    fundsProject: boolean; isAllocation: boolean; receiptId: number | null }>;
  totals: EmgAdvanceCurrencyTotal[];
  warnings: string[];
};
export async function getEmgAdvanceLedger(
  projectId?: number,
  currency?: 'EGP' | 'USD' | '',
  signal?: AbortSignal
): Promise<EmgAdvanceLedger> {
  const params: Record<string, string | number> = {};
  if (projectId) params.projectId = projectId;
  if (currency) params.currency = currency;
  const { data } = await axios.get<EmgAdvanceLedger>('/api/advances/ledger', { params, signal });
  if (!Array.isArray(data.fundingEntries) || !Array.isArray(data.allocationEntries)) throw new Error('تعذر تحميل دفتر الدفعات المحدث.');
  return data;
}
export type EmgProjectLiquiditySnapshot = {
  projectId: number;
  currency: string;
  totalReceipts: number;
  actualOfficeSpending: number;
  actualRefunds: number;
  netOfficeSpending: number;
  availableLiquidity: number;
};

export async function getEmgProjectLiquidity(projectId: number, currency = 'EGP'): Promise<EmgProjectLiquiditySnapshot> {
  return (await axios.get<EmgProjectLiquiditySnapshot>(`/api/advances/projects/${projectId}/liquidity`, { params: { currency } })).data;
}

export async function getEmgAdvances(projectId?: number): Promise<EmgAdvance[]> {
  return (await axios.get<EmgAdvance[]>('/api/advances', { params: projectId ? { projectId } : undefined })).data;
}
export async function createEmgAdvance(payload: Record<string, unknown>): Promise<EmgAdvance> {
  return (await axios.post<EmgAdvance>('/api/advances', payload)).data;
}
export async function getReceivingCustodians(projectId: number) {
  return (await axios.get<{ id: number; displayName: string }[]>('/api/advances/receiving-custodians', { params: { projectId } })).data;
}
export async function getEmgAdvance(id: number): Promise<EmgAdvance> {
  return (await axios.get<EmgAdvance[]>('/api/advances')).data.find((item) => item.id === id) as EmgAdvance;
}
export async function getEmgAdvanceAllocations(id: number): Promise<EmgAdvanceAllocation[]> {
  return (await axios.get<EmgAdvanceAllocation[]>(`/api/advances/${id}/allocations`)).data;
}
export async function getEmgAdvanceAllocationTargets(id: number): Promise<EmgAdvanceAllocationTarget[]> {
  return (await axios.get<EmgAdvanceAllocationTarget[]>(`/api/advances/${id}/allocation-targets`)).data;
}
export async function allocateEmgAdvance(id: number, payload: Record<string, unknown>): Promise<EmgAdvanceAllocation> {
  return (await axios.post<EmgAdvanceAllocation>(`/api/advances/${id}/allocations`, payload)).data;
}
export async function correctEmgAdvanceAllocation(advanceId: number, allocationId: number, payload: Record<string, unknown>): Promise<EmgAdvanceAllocation> {
  return (await axios.put<EmgAdvanceAllocation>(`/api/advances/${advanceId}/allocations/${allocationId}`, payload)).data;
}
export async function cancelEmgAdvanceAllocation(advanceId: number, allocationId: number, reason: string): Promise<void> {
  await axios.delete(`/api/advances/${advanceId}/allocations/${allocationId}`, { data: { reason } });
}
export async function getEmgAdvanceSettlementTargets(advanceId: number): Promise<EmgAdvanceSettlementTargetsResponse> {
  return (await axios.get<EmgAdvanceSettlementTargetsResponse>(`/api/advances/${advanceId}/settlement-targets`)).data;
}
export async function getEmgAdvanceSettlements(advanceId: number): Promise<EmgAdvanceSettlementHistoryRow[]> {
  return (await axios.get<EmgAdvanceSettlementHistoryRow[]>(`/api/advances/${advanceId}/settlements`)).data;
}
export async function settleFromEmgAdvance(
  advanceId: number,
  payload: { items: EmgReceiptSettlementItemInput[]; paymentDate?: string; paymentMethod?: string; notes?: string }
): Promise<{
  advancePaymentId: number;
  totalSettledInRequest: number;
  remainingReceiptCapacityAfter: number;
  availableCustodyCashAfter: number;
}> {
  return (await axios.post(`/api/advances/${advanceId}/settlements`, payload)).data;
}
export async function getTodayAttendance(): Promise<EmgAttendance | null> {
  const response = await axios.get<EmgAttendance | null>('/api/attendance/today', {
    validateStatus: (status) => status === 200 || status === 204
  });
  return response.status === 204 ? null : response.data;
}
export async function checkInAttendance(notes?: string): Promise<EmgAttendance> {
  return (await axios.post<EmgAttendance>('/api/attendance/check-in', { notes })).data;
}
export async function checkOutAttendance(notes?: string): Promise<EmgAttendance> {
  return (await axios.post<EmgAttendance>('/api/attendance/check-out', { notes })).data;
}
export async function getEmgAttendance(date?: string, userId?: number): Promise<EmgAttendance[]> {
  return (await axios.get<EmgAttendance[]>('/api/attendance', { params: { date, userId } })).data;
}
export async function getEmgNotifications(unreadOnly = false): Promise<EmgNotification[]> {
  return (await axios.get<EmgNotification[]>('/api/notifications', { params: { unreadOnly } })).data;
}
export async function markEmgNotificationRead(id: number): Promise<void> {
  await axios.post(`/api/notifications/${id}/read`);
}
export async function markAllEmgNotificationsRead(): Promise<void> {
  await axios.post('/api/notifications/read-all');
}
export async function searchEmg(query: string): Promise<EmgSearchResult[]> {
  return (await axios.get<EmgSearchResult[]>('/api/search', { params: { q: query } })).data;
}
export async function getEmgProfile(): Promise<EmgProfile> {
  return (await axios.get<EmgProfile>('/api/account/profile')).data;
}
export async function updateEmgProfile(displayName: string): Promise<EmgProfile> {
  return (await axios.put<EmgProfile>('/api/account/profile', { displayName })).data;
}
export async function changeEmgPassword(currentPassword: string, newPassword: string): Promise<void> {
  await axios.post('/api/account/change-password', { currentPassword, newPassword });
}
export async function uploadEmgProfileImage(file: File): Promise<EmgProfile> {
  const body = new FormData();
  body.append('file', file);
  return (await axios.post<EmgProfile>('/api/account/profile-image', body)).data;
}
export async function getEmgUsers(): Promise<EmgUser[]> {
  return (await axios.get<EmgUser[]>('/api/users')).data;
}
export async function deleteUnusedEmgUser(userId: number, reason: string): Promise<void> {
  if (!reason.trim()) throw new Error('سبب الأرشفة مطلوب.');
  await axios.delete(`/api/users/${userId}`, { data: { reason, confirm: true } });
}
export async function createEmgUser(payload: Record<string, unknown>): Promise<EmgUser> {
  return (await axios.post<EmgUser>('/api/users', payload)).data;
}
export async function updateEmgUser(id: number, payload: Record<string, unknown>): Promise<EmgUser> {
  return (await axios.put<EmgUser>(`/api/users/${id}`, payload)).data;
}
export async function assignEmgUserProject(userId: number, projectId: number): Promise<void> {
  await axios.post(`/api/users/${userId}/projects/${projectId}`);
}
export async function unassignEmgUserProject(userId: number, projectId: number): Promise<void> {
  await axios.delete(`/api/users/${userId}/projects/${projectId}`);
}
export async function resetEmgUserPassword(userId: number, password?: string): Promise<void> {
  await axios.post(`/api/users/${userId}/reset-password`, { password });
}
export async function getEmgRoles(): Promise<EmgRole[]> {
  return (await axios.get<EmgRole[]>('/api/roles')).data;
}
export async function getEmgPermissions(): Promise<EmgPermission[]> {
  return (await axios.get<EmgPermission[]>('/api/roles/permissions')).data;
}
export async function updateEmgRolePermissions(
  roleId: number,
  permissionIds: number[],
  grants?: Array<{ permissionId: number; scope: string }>
): Promise<void> {
  await axios.put(`/api/roles/${roleId}/permissions`, { permissionIds, grants });
}

export type EmgUnifiedOperationSection = {
  key: string;
  name: string;
  operationType: string;
  canCreate: boolean;
  supportsQuantity: boolean;
  supportsDirectAmount: boolean;
  supportsSettlement: boolean;
  requiredFields: string[];
};

export type EmgUnifiedOperationOptions = {
  projectId: number;
  projectName: string;
  projectType: string | null;
  legacyProject: boolean;
  sections: EmgUnifiedOperationSection[];
  availableUnits: string[];
};

export type EmgUnifiedOperationRequest = {
  projectId: number;
  targetSection: string;
  description: string;
  valuationBasis?: 'quantity' | 'direct_amount';
  quantity?: number | null;
  unitPrice?: number | null;
  amount?: number | null;
  unit?: string | null;
  operationDate?: string | null;
  currency?: string | null;
  supplierId?: number | null;
  contractorId?: number | null;
  counterpartyType?: string | null;
  accountCategory?: string | null;
  movementType?: string | null;
  expenseCategory?: string | null;
  workCategory?: string | null;
  details?: string | null;
  reference?: string | null;
  calculationMethod?: string | null;
  length?: number | null;
  width?: number | null;
  depth?: number | null;
  soilType?: string | null;
  concreteType?: string | null;
  elementType?: string | null;
  mixGrade?: string | null;
  deliveryNoteNumber?: string | null;
  operationType?: string | null;
  steelType?: string | null;
  barDiameter?: string | null;
  grade?: string | null;
  areaName?: string | null;
  notes?: string | null;
  fundingSource?: string | null;
  recipient?: string | null;
  paidTo?: string | null;
  paymentMethod?: string | null;
  isPaid?: boolean | null;
  initialSettlement?: Record<string, unknown> | null;
  paymentState?: 'paid_from_project' | 'paid_by_owner' | 'credit' | 'partial' | null;
  paidAmount?: number | null;
};

export type EmgUnifiedOperationResult = {
  entityType: string;
  entityId: number;
  projectId: number;
  targetSection: string;
  operationType: string;
  description: string;
  currency: string;
  valuationBasis: string;
  quantity: number | null;
  unitPrice: number | null;
  totalAmount: number;
  unit: string | null;
  operationDate: string;
  status: string;
  supplierId: number | null;
  contractorId: number | null;
  paymentState?: string;
  paidAmount?: number;
  remainingAmount?: number;
};

export async function getEmgOperationEntryOptions(projectId: number): Promise<EmgUnifiedOperationOptions> {
  return (await axios.get<EmgUnifiedOperationOptions>(`/api/projects/${projectId}/operation-entry`)).data;
}

export async function createEmgUnifiedOperation(payload: EmgUnifiedOperationRequest): Promise<EmgUnifiedOperationResult> {
  return (await axios.post<EmgUnifiedOperationResult>('/api/operations', payload)).data;
}

// ======================== PRO-09A Project Execution Monitoring ========================

export type EmgExecutionSection = {
  id: number;
  stableKey: string;
  name: string;
  classification: string;
  isEnabled: boolean;
  completionPercentage: number | null;
  isExplicitZero: boolean;
  rawWeight: number;
  normalizedWeight: number;
};

export type EmgExecutionWeight = {
  sectionId: number;
  rawWeight: number;
};

export type EmgExecutionWeightConfiguration = {
  version: number;
  createdAtUtc: string;
  reason: string | null;
  sections: EmgExecutionWeight[];
};

export type EmgExecutionSummary = {
  projectId: number;
  state: 'complete' | 'incomplete' | 'unconfigured' | string;
  overallProgress: number | null;
  confirmedContribution: number;
  assessmentCoverage: number;
  isComplete: boolean;
  weights: EmgExecutionWeightConfiguration | null;
  sections: EmgExecutionSection[];
};

export type EmgExecutionProgressHistory = {
  id: number;
  sectionId: number;
  sectionName: string;
  previousPercentage: number | null;
  newPercentage: number;
  authorId: number;
  executionDate: string;
  recordedAtUtc: string;
  relatedUpdateId: number | null;
  weightConfigurationVersion: number;
  calculatedProjectProgress: number | null;
  assessmentCoverage: number;
  isCorrection: boolean;
  correctionReason: string | null;
};

export type EmgExecutionUpdate = {
  id: number;
  projectId: number;
  sectionId: number | null;
  sectionName: string | null;
  sectionStableKey: string | null;
  title: string | null;
  description: string | null;
  externalVideoUrl: string | null;
  completionPercentage: number | null;
  executionDate: string;
  authorId: number;
  authorDisplayName: string;
  concurrencyVersion: number;
  createdAtUtc: string;
  updatedAtUtc: string;
  isPublished: boolean;
  isHidden: boolean;
  awaitingMedia: boolean;
  attachmentIds: number[];
};

export type EmgCreateExecutionUpdateRequest = {
  sectionId?: number | null;
  title?: string | null;
  description?: string | null;
  externalVideoUrl?: string | null;
  completionPercentage?: number | null;
  executionDate?: string | null;
  awaitingMedia?: boolean;
};

export type EmgEditExecutionUpdateRequest = {
  title?: string | null;
  description?: string | null;
  externalVideoUrl?: string | null;
  executionDate?: string | null;
  concurrencyVersion: number;
};

export type EmgHideExecutionUpdateRequest = {
  reason: string;
  concurrencyVersion: number;
};

export type EmgRecordExecutionProgressRequest = {
  percentage: number;
  executionDate?: string | null;
  isCorrection: boolean;
  correctionReason?: string | null;
};

export type EmgUpdateExecutionWeightsRequest = {
  sections: EmgExecutionWeight[];
  reason?: string | null;
};

export type EmgExecutionCamera = {
  id: number;
  projectId: number;
  displayName: string;
  viewingUrl: string;
  description: string | null;
  locationLabel: string | null;
  isOwnerVisible: boolean;
  isActive: boolean;
};

export type EmgCreateExecutionCameraRequest = {
  displayName: string;
  viewingUrl: string;
  description?: string | null;
  locationLabel?: string | null;
  isOwnerVisible?: boolean;
};

export type EmgUpdateExecutionCameraRequest = {
  displayName: string;
  viewingUrl: string;
  description?: string | null;
  locationLabel?: string | null;
  isOwnerVisible: boolean;
  isActive: boolean;
};

export async function getEmgExecutionSummary(projectId: number): Promise<EmgExecutionSummary> {
  return (await axios.get<EmgExecutionSummary>(`/api/projects/${projectId}/execution/summary`)).data;
}

export async function initializeEmgExecutionSections(projectId: number): Promise<EmgExecutionSummary> {
  return (await axios.post<EmgExecutionSummary>(`/api/projects/${projectId}/execution/sections/initialize`)).data;
}

export async function getEmgExecutionUpdates(projectId: number, page = 1, pageSize = 50): Promise<EmgExecutionUpdate[]> {
  return (await axios.get<EmgExecutionUpdate[]>(`/api/projects/${projectId}/execution/updates`, { params: { page, pageSize } })).data;
}

export async function getEmgExecutionHistory(projectId: number, sectionId?: number | null): Promise<EmgExecutionProgressHistory[]> {
  return (
    await axios.get<EmgExecutionProgressHistory[]>(`/api/projects/${projectId}/execution/history`, {
      params: sectionId ? { sectionId } : undefined
    })
  ).data;
}

export async function createEmgExecutionUpdate(
  projectId: number,
  payload: EmgCreateExecutionUpdateRequest
): Promise<EmgExecutionUpdate> {
  return (await axios.post<EmgExecutionUpdate>(`/api/projects/${projectId}/execution/updates`, payload)).data;
}

export async function editEmgExecutionUpdate(
  projectId: number,
  updateId: number,
  payload: EmgEditExecutionUpdateRequest
): Promise<EmgExecutionUpdate> {
  return (await axios.put<EmgExecutionUpdate>(`/api/projects/${projectId}/execution/updates/${updateId}`, payload)).data;
}

export async function hideEmgExecutionUpdate(
  projectId: number,
  updateId: number,
  payload: EmgHideExecutionUpdateRequest
): Promise<void> {
  await axios.post(`/api/projects/${projectId}/execution/updates/${updateId}/hide`, payload);
}

export async function recordEmgExecutionProgress(
  projectId: number,
  sectionId: number,
  payload: EmgRecordExecutionProgressRequest
): Promise<EmgExecutionSummary> {
  return (await axios.post<EmgExecutionSummary>(`/api/projects/${projectId}/execution/progress/${sectionId}`, payload)).data;
}

export async function updateEmgExecutionWeights(
  projectId: number,
  payload: EmgUpdateExecutionWeightsRequest
): Promise<EmgExecutionWeightConfiguration> {
  return (await axios.put<EmgExecutionWeightConfiguration>(`/api/projects/${projectId}/execution/weights`, payload)).data;
}

export async function getEmgExecutionCameras(projectId: number): Promise<EmgExecutionCamera[]> {
  return (await axios.get<EmgExecutionCamera[]>(`/api/projects/${projectId}/execution/cameras`)).data;
}

export async function createEmgExecutionCamera(
  projectId: number,
  payload: EmgCreateExecutionCameraRequest
): Promise<EmgExecutionCamera> {
  return (await axios.post<EmgExecutionCamera>(`/api/projects/${projectId}/execution/cameras`, payload)).data;
}

export async function updateEmgExecutionCamera(
  projectId: number,
  cameraId: number,
  payload: EmgUpdateExecutionCameraRequest
): Promise<EmgExecutionCamera> {
  return (await axios.put<EmgExecutionCamera>(`/api/projects/${projectId}/execution/cameras/${cameraId}`, payload)).data;
}

export async function getEmgExecutionUpdateMedia(updateId: number): Promise<EmgAttachment[]> {
  return (await axios.get<EmgAttachment[]>(`/api/execution-updates/${updateId}/media`)).data;
}

export async function uploadEmgExecutionUpdateMedia(
  updateId: number,
  file: File,
  options?: { prepared?: boolean; preserveOriginal?: boolean; onUploadProgress?: (pct: number) => void }
): Promise<EmgAttachment> {
  const preparedFile = options?.prepared
    ? file
    : (await prepareEmgAttachment(file, { preserveOriginal: options?.preserveOriginal })).file;
  const body = new FormData();
  body.append('file', preparedFile, preparedFile.name);
  return (
    await axios.post<EmgAttachment>(`/api/execution-updates/${updateId}/media`, body, {
      onUploadProgress: options?.onUploadProgress
        ? (event) => {
            if (event.total && event.total > 0) {
              options.onUploadProgress?.(Math.min(100, Math.round((event.loaded * 100) / event.total)));
            }
          }
        : undefined
    })
  ).data;
}

export async function downloadEmgExecutionUpdateMedia(updateId: number, attachmentId: number): Promise<Blob> {
  return (await axios.get(`/api/execution-updates/${updateId}/media/${attachmentId}/download`, { responseType: 'blob' })).data;
}

// ========================= PRO-07: Unified Party Accounts & Material Reservations =========================

export type EmgPartyKind = 'supplier' | 'contractor';

export type EmgPartyCurrencySummary = {
  currency: string;
  obligations: number;
  effectivePaid: number;
  outstandingLiability: number;
  availableCredit: number;
  owedToCompany: number;
  owedByCompany: number;
  restrictedAdvanceBalance: number;
  reservedQuantity: number;
};

export type EmgPartyAccountRow = {
  partyId: number;
  name: string;
  authorizedProjectCount: number;
  balances: EmgPartyCurrencySummary[];
  accountStatus: 'outstanding' | 'credit' | 'settled' | string;
};

export type EmgPartyAccountPage = {
  items: EmgPartyAccountRow[];
  page: number;
  pageSize: number;
  totalItems: number;
  summary: EmgPartyCurrencySummary[];
};

export type EmgPartyProjectRow = {
  projectId: number;
  name: string;
  balances: EmgPartyCurrencySummary[];
};

export type EmgPartyProjectPage = {
  partyId: number;
  name: string;
  items: EmgPartyProjectRow[];
  page: number;
  pageSize: number;
  totalItems: number;
  summary: EmgPartyCurrencySummary[];
};

export type EmgPartyActionContext = {
  correctionGrant: boolean;
  cancellationGrant: boolean;
  previewUrl: string;
  requiresCurrentValidation: boolean;
};

export type EmgPartyTransactionRow = {
  sourceType: string;
  sourceId: number;
  partyId: number;
  projectId: number;
  currency: string;
  effectiveDate: string | null;
  status: string;
  category: string;
  amount: number;
  obligationEffect: number;
  settlementEffect: number;
  cashEffect: number;
  relatedSourceType?: string | null;
  relatedSourceId?: number | null;
  reference?: string | null;
  actions?: EmgPartyActionContext | null;
  description?: string | null;
  section?: string | null;
};

export type EmgPartyCashPosition = {
  currency: string;
  actualPaid: number;
  actualRefunded: number;
  netCashPaid: number;
};

export type EmgPartyPeriodBalance = {
  currency: string;
  openingBalance: number | null;
  periodObligations: number;
  periodSettlements: number;
  periodCash: number;
  closingBalance: number | null;
  completeness: 'complete' | 'incomplete_history' | string;
};

export type EmgPartySectionBreakdown = {
  section: string;
  currency: string;
  totalWorks: number;
  count: number;
};

export type EmgPartyProjectLiquidity = {
  currency: string;
  availableLiquidity: number;
};

export type EmgProjectPartyAccount = {
  partyId: number;
  partyName: string;
  projectId: number;
  projectName: string;
  current: EmgPartyCurrencySummary[];
  period: EmgPartyPeriodBalance[];
  completeness: 'complete' | 'incomplete_history' | string;
  items: EmgPartyTransactionRow[];
  page: number;
  pageSize: number;
  totalItems: number;
  cash: EmgPartyCashPosition[];
  historyLimitations: string[];
  sectionBreakdown?: EmgPartySectionBreakdown[];
  availableProjectLiquidity?: EmgPartyProjectLiquidity[];
};

export type EmgProjectOutstandingLiability = {
  partyId: number;
  partyName: string;
  partyType: 'supplier' | 'contractor';
  currency: string;
  outstandingAmount: number;
};

export type EmgUnifiedPartySettleResult = {
  paymentId: number;
  entityType: string;
  partyId: number;
  projectId: number;
  currency: string;
  amount: number;
  remainingOutstanding: number;
  remainingProjectLiquidity: number;
};

export type EmgPartyAccountQuery = {
  search?: string;
  projectId?: number;
  currency?: string;
  page?: number;
  pageSize?: number;
  sort?: 'name' | 'id';
  direction?: 'asc' | 'desc';
};

export type EmgProjectPartyAccountQuery = {
  from?: string;
  to?: string;
  currency?: string;
  category?: string;
  page?: number;
  pageSize?: number;
  sort?: 'date' | 'id';
  direction?: 'asc' | 'desc';
};

export async function getEmgPartyAccounts(kind: EmgPartyKind, query?: EmgPartyAccountQuery): Promise<EmgPartyAccountPage> {
  const segment = kind === 'contractor' ? 'contractors' : 'suppliers';
  return (await axios.get<EmgPartyAccountPage>(`/api/${segment}/accounts`, { params: query })).data;
}

export async function getEmgPartyAccount(kind: EmgPartyKind, partyId: number, query?: EmgPartyAccountQuery): Promise<EmgPartyProjectPage> {
  const segment = kind === 'contractor' ? 'contractors' : 'suppliers';
  return (await axios.get<EmgPartyProjectPage>(`/api/${segment}/${partyId}/account`, { params: query })).data;
}

export async function getEmgProjectPartyAccount(
  kind: EmgPartyKind,
  partyId: number,
  projectId: number,
  query?: EmgProjectPartyAccountQuery
): Promise<EmgProjectPartyAccount> {
  const segment = kind === 'contractor' ? 'contractors' : 'suppliers';
  return (await axios.get<EmgProjectPartyAccount>(`/api/${segment}/${partyId}/projects/${projectId}/account`, { params: query })).data;
}

export async function settleEmgPartyProject(
  kind: EmgPartyKind,
  partyId: number,
  projectId: number,
  payload: { amount: number; currency: string; paymentDate?: string; notes?: string | null; reference?: string | null }
): Promise<EmgUnifiedPartySettleResult> {
  const segment = kind === 'contractor' ? 'contractors' : 'suppliers';
  return (await axios.post<EmgUnifiedPartySettleResult>(`/api/${segment}/${partyId}/projects/${projectId}/settle`, payload)).data;
}

export async function getEmgProjectOutstandingLiabilities(projectId: number): Promise<EmgProjectOutstandingLiability[]> {
  return (await axios.get<EmgProjectOutstandingLiability[]>(`/api/projects/${projectId}/outstanding-liabilities`)).data;
}

export async function closeEmgProject(projectId: number): Promise<{ projectId: number; status: string }> {
  return (await axios.post<{ projectId: number; status: string }>(`/api/projects/${projectId}/close`)).data;
}

export async function reopenEmgProject(projectId: number): Promise<{ projectId: number; status: string }> {
  return (await axios.post<{ projectId: number; status: string }>(`/api/projects/${projectId}/reopen`)).data;
}

export async function returnEmgOperation(
  entityType: string,
  entityId: number,
  payload: {
    returnAmount?: number | null;
    returnQuantity?: number | null;
    returnDate?: string | null;
    cashRefunded: boolean;
    refundAmount?: number | null;
    reason?: string | null;
  }
) {
  return (await axios.post(`/api/operations/${entityType}/${entityId}/return`, payload)).data;
}

export async function downloadEmgProjectPartyAccountXlsx(
  kind: EmgPartyKind,
  partyId: number,
  projectId: number,
  query?: Pick<EmgProjectPartyAccountQuery, 'from' | 'to' | 'currency' | 'category' | 'sort' | 'direction'>
): Promise<Blob> {
  const segment = kind === 'contractor' ? 'contractors' : 'suppliers';
  return (
    await axios.get(`/api/${segment}/${partyId}/projects/${projectId}/account.xlsx`, {
      params: query,
      responseType: 'blob',
      timeout: 180_000
    })
  ).data;
}

export type EmgSupplierMaterialDelivery = {
  id: number;
  supplierSupplyId: number;
  amount: number;
  quantity: number;
  unitPrice: number;
  status: string;
};

export type EmgSupplierMaterialReservation = {
  id: number;
  supplierId: number;
  projectId: number;
  currency: string;
  mode: 'monetary' | 'fixed-quantity' | string;
  reservationNumber: string;
  materialName: string;
  unit: string;
  originalFundedAmount: number;
  remainingFundedAmount: number;
  reservedQuantity: number | null;
  receivedQuantity: number;
  fixedUnitPrice: number | null;
  status: string;
  deliveries: EmgSupplierMaterialDelivery[];
  pendingAllocatedAmount: number;
  availableFundedAmount: number;
  pendingAllocatedQuantity: number;
  availableQuantity: number;
};

export type EmgCreateSupplierMaterialReservationRequest = {
  projectId: number;
  currency: string;
  mode: 'monetary' | 'fixed-quantity';
  reservationNumber: string;
  materialName: string;
  unit: string;
  fundedAmount: number;
  reservedQuantity?: number | null;
  fixedUnitPrice?: number | null;
  businessDate?: string | null;
  agreementReference?: string | null;
  notes?: string | null;
  paymentSource: 'مكتب' | 'مالك مباشر' | 'مهندس';
  custody?: { payingCustodianId: number | null; financedAmount: number } | null;
};

export type EmgDeliverSupplierMaterialRequest = {
  quantity: number;
  unitPrice: number;
  amount: number;
  deliveryDate?: string | null;
  reference?: string | null;
  notes?: string | null;
};

export type EmgRefundSupplierMaterialRequest = {
  amount: number;
  reason: string;
  resolutionDate?: string | null;
  reference?: string | null;
  evidence?: string | null;
  receivingCustodianId?: number | null;
  directOwnerRecipient: boolean;
};

export async function getEmgSupplierReservations(supplierId: number, projectId?: number): Promise<EmgSupplierMaterialReservation[]> {
  const query = projectId == null ? '' : `?projectId=${encodeURIComponent(projectId)}`;
  return (await axios.get<EmgSupplierMaterialReservation[]>(`/api/suppliers/${supplierId}/reservations${query}`)).data;
}

export async function getEmgSupplierReservation(supplierId: number, reservationId: number): Promise<EmgSupplierMaterialReservation> {
  return (await axios.get<EmgSupplierMaterialReservation>(`/api/suppliers/${supplierId}/reservations/${reservationId}`)).data;
}

export async function createEmgSupplierReservation(
  supplierId: number,
  payload: EmgCreateSupplierMaterialReservationRequest
): Promise<EmgSupplierMaterialReservation> {
  return (await axios.post<EmgSupplierMaterialReservation>(`/api/suppliers/${supplierId}/reservations`, payload)).data;
}

export async function deliverEmgSupplierReservation(
  supplierId: number,
  reservationId: number,
  payload: EmgDeliverSupplierMaterialRequest
): Promise<EmgSupplierMaterialReservation> {
  return (await axios.post<EmgSupplierMaterialReservation>(`/api/suppliers/${supplierId}/reservations/${reservationId}/deliveries`, payload)).data;
}

export async function refundEmgSupplierReservation(
  supplierId: number,
  reservationId: number,
  payload: EmgRefundSupplierMaterialRequest
): Promise<EmgSupplierMaterialReservation> {
  return (await axios.post<EmgSupplierMaterialReservation>(`/api/suppliers/${supplierId}/reservations/${reservationId}/refund`, payload)).data;
}

export async function cancelEmgSupplierReservation(
  supplierId: number,
  reservationId: number,
  reason: string
): Promise<void> {
  await axios.post(`/api/suppliers/${supplierId}/reservations/${reservationId}/cancel`, { reason });
}

export async function reverseEmgSupplierReservationDelivery(
  supplierId: number,
  reservationId: number,
  deliveryId: number,
  reason: string
): Promise<EmgSupplierMaterialReservation> {
  return (
    await axios.post<EmgSupplierMaterialReservation>(
      `/api/suppliers/${supplierId}/reservations/${reservationId}/deliveries/${deliveryId}/reverse`,
      { reason }
    )
  ).data;
}
