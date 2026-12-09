import { FormEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Chip,
  CircularProgress,
  Collapse,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Grid,
  IconButton,
  MenuItem,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import {
  IconCamera,
  IconCheck,
  IconChevronDown,
  IconChevronUp,
  IconCircleCheck,
  IconCircleMinus,
  IconFileTypePdf,
  IconHelmet,
  IconPhoto,
  IconReceipt,
  IconTruckDelivery,
  IconUpload,
  IconUserPlus,
  IconX
} from '@tabler/icons-react';
import {
  createEmgSupplierInvoice,
  createEmgSupplier,
  createEmgContractor,
  createEmgUnifiedOperation,
  EmgContractorDirectoryItem,
  EmgSupplierDirectoryItem,
  EmgUnifiedOperationOptions,
  EmgUnifiedOperationRequest,
  EmgUnifiedOperationResult,
  EmgUnifiedOperationSection,
  getEmgContractorDirectory,
  getEmgOperationEntryOptions,
  getEmgSupplierDirectory,
  uploadEmgAttachment
} from 'api/emg';
import { useActiveProject } from 'contexts/ActiveProjectContext';
import useAuth from 'hooks/useAuth';
import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import useVirtualKeyboardOpen from 'hooks/useVirtualKeyboardOpen';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { getLocalIsoDate } from 'utils/emgFormatting';
import { formatFinancialAmount } from '../FinancialSummary';
import PayingCustodian from '../PayingCustodian';
import { APPROVED_WORK_CATEGORIES } from '../SiteMovements/NewTransactionModalForm';

export const PREDEFINED_OPERATION_UNITS = [
  'قطعة',
  'متر',
  'م2',
  'م3',
  'طن',
  'شكارة',
  'برميل',
  'لفة',
  'نقلة',
  'يومية',
  'ساعة',
  'مقطوعية',
  'جنيه'
] as const;

export function mergeProjectUnits(serverUnits: readonly string[] | undefined): string[] {
  const seen = new Set<string>();
  const result: string[] = [];
  const push = (raw: string) => {
    const trimmed = raw.trim();
    if (!trimmed) return;
    const key = trimmed.toLocaleLowerCase();
    if (seen.has(key)) return;
    seen.add(key);
    result.push(trimmed);
  };
  (serverUnits ?? []).forEach(push);
  PREDEFINED_OPERATION_UNITS.forEach(push);
  return result;
}

type CounterpartyType = 'بدون طرف' | 'مورد' | 'مقاول';
type ValuationBasis = 'quantity' | 'direct_amount';
type PaymentMode = 'cash' | 'credit' | 'partial';

type UnifiedOperationModalProps = {
  open: boolean;
  initialProjectId?: number | null;
  initialSectionKey?: string | null;
  onClose: () => void;
  onCreated?: (result: EmgUnifiedOperationResult) => void;
};

export default function UnifiedOperationModal({
  open,
  initialProjectId,
  initialSectionKey,
  onClose,
  onCreated
}: UnifiedOperationModalProps) {
  const theme = useTheme();
  const isDark = theme.palette.mode === 'dark';
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'));
  const keyboardOpen = useVirtualKeyboardOpen(isMobile && open);
  const { user } = useAuth();
  const { projects, activeProjectId, setActiveProjectId } = useActiveProject();
  const canCreateParty = Boolean(user?.permissions?.includes('suppliers.create'));

  const [selectedProjectId, setSelectedProjectId] = useState<number | ''>(initialProjectId ?? activeProjectId ?? '');
  const [options, setOptions] = useState<EmgUnifiedOperationOptions | null>(null);
  const [loadingOptions, setLoadingOptions] = useState(false);
  const [optionsError, setOptionsError] = useState('');
  const [selectedSectionName, setSelectedSectionName] = useState('');

  const [suppliers, setSuppliers] = useState<EmgSupplierDirectoryItem[]>([]);
  const [contractors, setContractors] = useState<EmgContractorDirectoryItem[]>([]);
  const [loadingParties, setLoadingParties] = useState(false);
  const [description, setDescription] = useState('');
  const [valuationBasis, setValuationBasis] = useState<ValuationBasis>('quantity');
  const [quantity, setQuantity] = useState('');
  const [unitPrice, setUnitPrice] = useState('');
  const [directAmount, setDirectAmount] = useState('');
  const [unit, setUnit] = useState('');
  const [operationDate, setOperationDate] = useState(getLocalIsoDate());
  const [currency, setCurrency] = useState<'EGP' | 'USD'>('EGP');

  const [counterpartyType, setCounterpartyType] = useState<CounterpartyType>('بدون طرف');
  const [supplierId, setSupplierId] = useState('');
  const [contractorId, setContractorId] = useState('');
  const [quickCreateOpen, setQuickCreateOpen] = useState(false);
  const [quickCreateKind, setQuickCreateKind] = useState<'supplier' | 'contractor'>('supplier');
  const [quickCreateName, setQuickCreateName] = useState('');
  const [quickCreateSupplierType, setQuickCreateSupplierType] = useState('');
  const [quickCreatePhone, setQuickCreatePhone] = useState('');
  const [quickCreateError, setQuickCreateError] = useState('');
  const [quickCreateSaving, setQuickCreateSaving] = useState(false);

  // Site movement & settlement fields
  const [movementType, setMovementType] = useState<'مصروفات' | 'وارد'>('مصروفات');
  const [workCategory, setWorkCategory] = useState('');
  const [fundingSource, setFundingSource] = useState('');
  const [recipient, setRecipient] = useState('');
  const [paymentMode, setPaymentMode] = useState<PaymentMode>('credit');
  const [partialPaidAmount, setPartialPaidAmount] = useState('');
  const [paymentSource, setPaymentSource] = useState<'مكتب' | 'مهندس' | 'مالك مباشر'>('مكتب');
  const [payingCustodianId, setPayingCustodianId] = useState<number | null>(null);

  // Optional technical details (collapsed by default)
  const [detailsOpen, setDetailsOpen] = useState(false);
  const [reference, setReference] = useState('');
  const [details, setDetails] = useState('');
  const [calculationMethod, setCalculationMethod] = useState('كمية مباشرة');
  const [lengthVal, setLengthVal] = useState('');
  const [widthVal, setWidthVal] = useState('');
  const [depthVal, setDepthVal] = useState('');
  const [soilType, setSoilType] = useState('');
  const [concreteType, setConcreteType] = useState('');
  const [elementType, setElementType] = useState('');
  const [mixGrade, setMixGrade] = useState('');
  const [deliveryNoteNumber, setDeliveryNoteNumber] = useState('');
  const [steelOperationType, setSteelOperationType] = useState('');
  const [steelType, setSteelType] = useState('');
  const [barDiameter, setBarDiameter] = useState('');
  const [steelGrade, setSteelGrade] = useState('');
  const [areaName, setAreaName] = useState('');
  const [accountCategory, setAccountCategory] = useState('');

  const [saving, setSaving] = useState(false);
  const [feedback, setFeedback] = useState<{ severity: 'success' | 'warning' | 'error'; text: string } | null>(null);
  const [failedUploads, setFailedUploads] = useState<{
    entityType: string;
    entityId: number;
    files: Array<{ file: File; error: string }>;
  } | null>(null);
  const [retryingUploads, setRetryingUploads] = useState(false);

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const cameraInputRef = useRef<HTMLInputElement | null>(null);

  const draft = useAttachmentPreparation(`unified-op:${selectedProjectId}:${selectedSectionName}:${open}`);
  const attachments = draft.entries.map((e) => e.result?.file ?? e.original);

  const normalizeSearch = (value: string) =>
    value
      .trim()
      .toLowerCase()
      .replace(/[أإآ]/g, 'ا')
      .replace(/ة/g, 'ه')
      .replace(/ى/g, 'ي')
      .replace(/\s+/g, ' ');

  const activeSuppliers = useMemo(() => suppliers.filter((s) => s.isActive), [suppliers]);
  const activeContractors = useMemo(() => contractors.filter((c) => c.isActive), [contractors]);

  type QuickPartyOption = { id: string; name: string; subtitle?: string; phone?: string; isAddNew?: boolean };
  const ADD_NEW_PARTY_ID = '__add_new_party__';

  const supplierOptions = useMemo<QuickPartyOption[]>(() => {
    const base: QuickPartyOption[] = activeSuppliers.map((s) => ({
      id: String(s.id),
      name: s.name,
      subtitle: s.supplierType || undefined,
      phone: s.phone || undefined
    }));
    if (canCreateParty) {
      base.push({ id: ADD_NEW_PARTY_ID, name: 'إضافة مورد جديد', isAddNew: true });
    }
    return base;
  }, [activeSuppliers, canCreateParty]);

  const contractorOptions = useMemo<QuickPartyOption[]>(() => {
    const base: QuickPartyOption[] = activeContractors.map((c) => ({
      id: String(c.id),
      name: c.name,
      phone: c.phone || undefined
    }));
    if (canCreateParty) {
      base.push({ id: ADD_NEW_PARTY_ID, name: 'إضافة مقاول جديد', isAddNew: true });
    }
    return base;
  }, [activeContractors, canCreateParty]);

  const openQuickCreate = (kind: 'supplier' | 'contractor') => {
    if (!canCreateParty) return;
    setQuickCreateKind(kind);
    setQuickCreateName('');
    setQuickCreateSupplierType('');
    setQuickCreatePhone('');
    setQuickCreateError('');
    setQuickCreateOpen(true);
  };

  const saveQuickParty = async () => {
    const name = quickCreateName.trim();
    if (!name) {
      setQuickCreateError(quickCreateKind === 'supplier' ? 'اسم المورد مطلوب.' : 'اسم المقاول مطلوب.');
      return;
    }
    if (quickCreateSaving) return;
    setQuickCreateSaving(true);
    setQuickCreateError('');
    try {
      if (quickCreateKind === 'supplier') {
        const created = await createEmgSupplier({
          name,
          supplierType: quickCreateSupplierType.trim(),
          phone: quickCreatePhone.trim(),
          taxNumber: '',
          notes: ''
        });
        setSuppliers((current) => [
          ...current.filter((item) => item.id !== created.id),
          { id: created.id, name: created.name, supplierType: created.supplierType, phone: created.phone, isActive: created.isActive }
        ]);
        setSupplierId(String(created.id));
        await invalidateEmgFinancialCaches().catch(() => undefined);
        setQuickCreateOpen(false);
      } else {
        const created = await createEmgContractor({ name, phone: quickCreatePhone.trim() });
        setContractors((current) => [
          ...current.filter((item) => item.id !== created.id),
          { id: created.id, name: created.name, phone: created.phone, isActive: created.isActive }
        ]);
        setContractorId(String(created.id));
        await invalidateEmgFinancialCaches().catch(() => undefined);
        setQuickCreateOpen(false);
      }
    } catch (error: any) {
      setQuickCreateError(error?.response?.data?.message || 'تعذر إضافة الطرف.');
    } finally {
      setQuickCreateSaving(false);
    }
  };

  // Sync project when modal opens
  useEffect(() => {
    if (!open) return;
    const nextProject = initialProjectId ?? activeProjectId ?? projects[0]?.id ?? '';
    setSelectedProjectId(nextProject);
    setFeedback(null);
    setFailedUploads(null);
  }, [open, initialProjectId, activeProjectId, projects]);

  // Load shared suppliers & contractors directory when modal opens
  useEffect(() => {
    if (!open) return;
    let active = true;
    setLoadingParties(true);
    void Promise.all([
      getEmgSupplierDirectory().catch(() => [] as EmgSupplierDirectoryItem[]),
      getEmgContractorDirectory().catch(() => [] as EmgContractorDirectoryItem[])
    ])
      .then(([supplierList, contractorList]) => {
        if (!active) return;
        setSuppliers(supplierList);
        setContractors(contractorList);
      })
      .finally(() => {
        if (active) setLoadingParties(false);
      });
    return () => {
      active = false;
    };
  }, [open]);

  // Load GET /api/projects/{projectId}/operation-entry whenever selectedProjectId changes
  const loadOptions = useCallback(
    async (projectId: number) => {
      setLoadingOptions(true);
      setOptionsError('');
      try {
        const data = await getEmgOperationEntryOptions(projectId);
        setOptions(data);
        const creatable = data.sections.filter((s) => s.canCreate);
        const preferred =
          (initialSectionKey
            ? creatable.find((s) => s.key === initialSectionKey || s.name === initialSectionKey || s.operationType === initialSectionKey)
            : undefined) ?? creatable[0];
        setSelectedSectionName(preferred?.name ?? '');
      } catch (err: any) {
        setOptions(null);
        setSelectedSectionName('');
        setOptionsError(err?.response?.data?.message || 'تعذر تحميل أقسام العمليات المفعّلة لهذا المشروع.');
      } finally {
        setLoadingOptions(false);
      }
    },
    [initialSectionKey]
  );

  useEffect(() => {
    if (!open || !selectedProjectId) return;
    void loadOptions(Number(selectedProjectId));
  }, [open, selectedProjectId, loadOptions]);

  const creatableSections = useMemo(
    () => (options?.sections ?? []).filter((s) => s.canCreate),
    [options]
  );

  const selectedSection: EmgUnifiedOperationSection | null = useMemo(
    () => creatableSections.find((s) => s.name === selectedSectionName) ?? creatableSections[0] ?? null,
    [creatableSections, selectedSectionName]
  );

  const isMovementSection = selectedSection?.operationType === 'movements';
  const isExcavation = selectedSection?.operationType === 'excavation';
  const isConcrete = selectedSection?.operationType === 'concrete';
  const isSteel = selectedSection?.operationType === 'steel';
  const isFinishing = selectedSection?.operationType === 'finishing';

  // Reset stale payment modes, movement-only fields & section-specific values whenever switching sections
  const handleSelectSection = (nextSectionName: string) => {
    if (nextSectionName === selectedSectionName) return;
    setSelectedSectionName(nextSectionName);
    setPaymentMode('credit');
    setPartialPaidAmount('');
    setMovementType('مصروفات');
    setFundingSource('');
    setRecipient('');
    setCalculationMethod('كمية مباشرة');
    setLengthVal('');
    setWidthVal('');
    setDepthVal('');
    setSoilType('');
    setConcreteType('');
    setElementType('');
    setMixGrade('');
    setDeliveryNoteNumber('');
    setSteelOperationType('');
    setSteelType('');
    setBarDiameter('');
    setSteelGrade('');
    setAreaName('');
    setAccountCategory('');
    setFeedback(null);
  };

  // Enforce server-confirmed supported currencies & valuation/settlement rules when section changes
  useEffect(() => {
    if (!selectedSection) return;
    if (!isMovementSection && currency !== 'EGP') {
      setCurrency('EGP');
    }
    if (!selectedSection.supportsSettlement) {
      setPaymentMode('credit');
      setPartialPaidAmount('');
    }
    if (valuationBasis === 'direct_amount' && !selectedSection.supportsDirectAmount) {
      setValuationBasis('quantity');
    } else if (valuationBasis === 'quantity' && !selectedSection.supportsQuantity && selectedSection.supportsDirectAmount) {
      setValuationBasis('direct_amount');
    }
  }, [selectedSection, isMovementSection, currency, valuationBasis]);

  // Auto-compute measured quantity for excavation area/volume when dimensions are entered
  useEffect(() => {
    if (!isExcavation || valuationBasis !== 'quantity') return;
    const l = Number(lengthVal);
    const w = Number(widthVal);
    const d = Number(depthVal);
    if (calculationMethod === 'مساحة' && l > 0 && w > 0) {
      setQuantity(String(Number((l * w).toFixed(3))));
    } else if (calculationMethod === 'حجم' && l > 0 && w > 0 && d > 0) {
      setQuantity(String(Number((l * w * d).toFixed(3))));
    }
  }, [isExcavation, valuationBasis, calculationMethod, lengthVal, widthVal, depthVal]);

  const mergedUnits = useMemo(() => mergeProjectUnits(options?.availableUnits), [options?.availableUnits]);

  const computedTotal = useMemo(() => {
    if (valuationBasis === 'direct_amount') {
      const a = Number(directAmount);
      return Number.isFinite(a) && a > 0 ? Number(a.toFixed(2)) : 0;
    }
    const q = Number(quantity);
    const p = Number(unitPrice);
    return Number.isFinite(q) && Number.isFinite(p) && q > 0 && p >= 0 ? Number((q * p).toFixed(2)) : 0;
  }, [valuationBasis, directAmount, quantity, unitPrice]);

  const handleCounterpartySelect = (next: CounterpartyType) => {
    setCounterpartyType(next);
    if (next !== 'مورد') setSupplierId('');
    if (next !== 'مقاول') {
      setContractorId('');
    } else {
      setPaymentMode('credit');
      setPartialPaidAmount('');
    }
  };

  const resetEntryFields = (keepSectionAndProject: boolean) => {
    setDescription('');
    setQuantity('');
    setUnitPrice('');
    setDirectAmount('');
    setUnit('');
    setReference('');
    setDetails('');
    setLengthVal('');
    setWidthVal('');
    setDepthVal('');
    setSoilType('');
    setConcreteType('');
    setElementType('');
    setMixGrade('');
    setDeliveryNoteNumber('');
    setSteelOperationType('');
    setSteelType('');
    setBarDiameter('');
    setSteelGrade('');
    setAreaName('');
    setAccountCategory('');
    setPartialPaidAmount('');
    setDetailsOpen(false);
    draft.reset();
    if (!keepSectionAndProject) {
      setCounterpartyType('بدون طرف');
      setSupplierId('');
      setContractorId('');
      setWorkCategory('');
      setPaymentMode('credit');
    }
  };

  const retryFailedUploads = async () => {
    if (!failedUploads || retryingUploads) return;
    setRetryingUploads(true);
    const remaining: Array<{ file: File; error: string }> = [];
    for (const item of failedUploads.files) {
      try {
        await uploadEmgAttachment(failedUploads.entityType, failedUploads.entityId, item.file, { prepared: true });
      } catch (err: any) {
        remaining.push({ file: item.file, error: err?.response?.data?.message || err?.message || 'تعذر رفع المرفق.' });
      }
    }
    setRetryingUploads(false);
    if (remaining.length === 0) {
      setFailedUploads(null);
      setFeedback({ severity: 'success', text: 'تمت إعادة رفع جميع المرفقات بنجاح دون تكرار العملية المالية.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
    } else {
      setFailedUploads({ ...failedUploads, files: remaining });
      setFeedback({ severity: 'warning', text: `تعذر رفع ${remaining.length} مرفق: ${remaining[0].error}` });
    }
  };

  const handleSubmit = async (event: FormEvent, keepOpen = false) => {
    event.preventDefault();
    if (saving || !selectedProjectId || !selectedSection) return;
    setFeedback(null);
    setFailedUploads(null);

    if (!description.trim()) {
      setFeedback({ severity: 'error', text: 'يرجى إدخال وصف العملية.' });
      return;
    }
    if (counterpartyType === 'مورد' && !supplierId) {
      setFeedback({ severity: 'error', text: 'يرجى اختيار المورد أو تغيير نوع الطرف إلى «بدون طرف».' });
      return;
    }
    if (counterpartyType === 'مقاول' && !contractorId) {
      setFeedback({ severity: 'error', text: 'يرجى اختيار المقاول أو تغيير نوع الطرف إلى «بدون طرف».' });
      return;
    }
    if (valuationBasis === 'direct_amount') {
      const amt = Number(directAmount);
      if (!Number.isFinite(amt) || amt <= 0) {
        setFeedback({ severity: 'error', text: 'يرجى إدخال مبلغ مباشر موجب.' });
        return;
      }
    } else {
      const q = Number(quantity);
      const p = Number(unitPrice);
      if (!Number.isFinite(q) || q <= 0 || !Number.isFinite(p) || p < 0 || q * p <= 0) {
        setFeedback({ severity: 'error', text: 'يرجى إدخال كمية موجبة وسعر وحدة صحيحين.' });
        return;
      }
    }

    const canSettleHere = Boolean(
      selectedSection.supportsSettlement &&
      isMovementSection &&
      counterpartyType !== 'مقاول' &&
      movementType !== 'وارد'
    );
    const requestedPartial = Number(partialPaidAmount);
    if (canSettleHere && paymentMode === 'partial' && (!Number.isFinite(requestedPartial) || requestedPartial <= 0 || requestedPartial > computedTotal)) {
      setFeedback({ severity: 'error', text: 'يجب أن يكون مبلغ الدفع الجزئي أكبر من صفر ولا يتجاوز الإجمالي.' });
      return;
    }

    if (!draft.beginSubmit()) return;
    setSaving(true);
    try {
      let entityType = '';
      let entityId = 0;
      let createdResult: EmgUnifiedOperationResult | null = null;

      // Single canonical endpoint per operation (NEVER double-posts, NEVER routes incoming movement to supplier invoice)
      if (isMovementSection && movementType !== 'وارد' && counterpartyType === 'مورد' && supplierId && currency === 'EGP') {
        const initialPayment =
          paymentMode === 'cash' ? computedTotal : paymentMode === 'partial' ? requestedPartial : 0;
        const invoice = await createEmgSupplierInvoice({
          supplierId: Number(supplierId),
          projectId: Number(selectedProjectId),
          invoiceDate: operationDate,
          lines: [
            {
              description: description.trim(),
              unit: unit.trim() || (valuationBasis === 'direct_amount' ? 'مقطوعية' : 'قطعة'),
              quantity: valuationBasis === 'quantity' ? Number(quantity) : 1,
              unitPrice: valuationBasis === 'quantity' ? Number(unitPrice) : Number(directAmount),
              supplyType: workCategory.trim() || 'خامات'
            }
          ],
          initialPayment,
          currency: 'EGP',
          paymentMethod: paymentMode === 'credit' ? 'آجل' : 'نقدي',
          paymentReference: reference.trim() || null,
          notes: details.trim() || null,
          movementDescription: description.trim(),
          paymentSource,
          ...(paymentMode !== 'credit' && paymentSource === 'مهندس'
            ? { custody: { payingCustodianId, financedAmount: 0 } }
            : {}),
          expenseCategory: workCategory.trim() || 'خامات',
          details: details.trim() || null
        });
        entityType = 'supplier-invoice';
        entityId = invoice.id;
        createdResult = {
          entityType,
          entityId,
          projectId: Number(selectedProjectId),
          targetSection: selectedSection.name,
          operationType: 'movements',
          description: description.trim(),
          currency: 'EGP',
          valuationBasis,
          quantity: valuationBasis === 'quantity' ? Number(quantity) : null,
          unitPrice: valuationBasis === 'quantity' ? Number(unitPrice) : null,
          totalAmount: computedTotal,
          unit: unit.trim() || null,
          operationDate,
          status: 'مرحّل',
          supplierId: Number(supplierId),
          contractorId: null
        };
      } else {
        // Section-specific payload builder: NEVER send movement-only fields (details, reference, fundingSource, recipient) to specialized records!
        const payload: EmgUnifiedOperationRequest = {
          projectId: Number(selectedProjectId),
          targetSection: selectedSection.name,
          description: description.trim(),
          valuationBasis,
          operationDate,
          currency: isMovementSection ? currency : 'EGP',
          counterpartyType,
          supplierId: counterpartyType === 'مورد' && supplierId ? Number(supplierId) : null,
          contractorId: counterpartyType === 'مقاول' && contractorId ? Number(contractorId) : null,
          unit: unit.trim() || null
        };

        // Strictly omit quantity/unitPrice/dimensions for direct_amount
        if (valuationBasis === 'direct_amount') {
          payload.amount = Number(directAmount);
        } else {
          payload.quantity = Number(quantity);
          payload.unitPrice = Number(unitPrice);
        }

        if (isMovementSection) {
          payload.movementType = movementType;
          payload.workCategory = workCategory.trim() || null;
          payload.reference = reference.trim() || null;
          payload.details = details.trim() || null;
          if (movementType === 'وارد') {
            payload.fundingSource = fundingSource.trim() || null;
            payload.recipient = recipient.trim() || null;
          } else {
            payload.expenseCategory = workCategory.trim() || 'مصروفات الموقع';
            if (canSettleHere && paymentMode !== 'credit') {
              payload.initialSettlement = {
                amount: paymentMode === 'cash' ? computedTotal : requestedPartial,
                paymentDate: operationDate,
                paymentMethod: 'نقدي',
                paymentSource,
                ...(paymentSource === 'مهندس' ? { custody: { payingCustodianId, financedAmount: 0 } } : {}),
                reference: reference.trim() || null,
                notes: details.trim() || null,
                currency
              };
            }
          }
        } else {
          // Specialized sections accept notes only (no details/reference — rejected by backend contract)
          payload.notes = details.trim() || null;
          if (isExcavation) {
            if (valuationBasis === 'quantity') {
              payload.calculationMethod = calculationMethod;
              if (calculationMethod === 'مساحة' || calculationMethod === 'حجم') {
                payload.length = Number(lengthVal) || null;
                payload.width = Number(widthVal) || null;
              }
              if (calculationMethod === 'حجم') {
                payload.depth = Number(depthVal) || null;
              }
            }
            payload.soilType = soilType.trim() || null;
          } else if (isConcrete) {
            payload.concreteType = concreteType.trim() || null;
            payload.elementType = elementType.trim() || null;
            payload.mixGrade = mixGrade.trim() || null;
            payload.deliveryNoteNumber = deliveryNoteNumber.trim() || null;
          } else if (isSteel) {
            payload.operationType = steelOperationType.trim() || null;
            payload.steelType = steelType.trim() || null;
            payload.barDiameter = barDiameter.trim() || null;
            payload.grade = steelGrade.trim() || null;
            payload.deliveryNoteNumber = deliveryNoteNumber.trim() || null;
          } else if (isFinishing) {
            payload.areaName = areaName.trim() || null;
            payload.accountCategory = accountCategory.trim() || null;
          }
        }

        const res = await createEmgUnifiedOperation(payload);
        entityType = res.entityType;
        entityId = res.entityId;
        createdResult = res;
      }

      // Upload attachments using canonical entityType/entityId
      const failed: Array<{ file: File; error: string }> = [];
      if (attachments.length > 0 && entityType && entityId) {
        for (const file of attachments) {
          try {
            await uploadEmgAttachment(entityType, entityId, file, { prepared: true });
          } catch (uploadErr: any) {
            failed.push({
              file,
              error: uploadErr?.response?.data?.message || uploadErr?.message || 'تعذر رفع المرفق.'
            });
          }
        }
      }

      await invalidateEmgFinancialCaches().catch(() => undefined);
      if (createdResult) onCreated?.(createdResult);

      if (failed.length > 0) {
        setFailedUploads({ entityType, entityId, files: failed });
        setFeedback({
          severity: 'warning',
          text: `تم تسجيل العملية في «${selectedSection.name}» بنجاح، لكن تعذر رفع ${failed.length} مرفق (${failed[0].error}). يمكنك إعادة المحاولة دون تكرار العملية.`
        });
        resetEntryFields(true);
      } else if (keepOpen) {
        setFeedback({ severity: 'success', text: `تم تسجيل العملية في «${selectedSection.name}» بنجاح.` });
        resetEntryFields(true);
        void loadOptions(Number(selectedProjectId));
      } else {
        resetEntryFields(false);
        onClose();
      }
    } catch (err: any) {
      setFeedback({
        severity: 'error',
        text: err?.response?.data?.message || err?.message || 'تعذر تسجيل العملية. راجع البيانات المطلوبة.'
      });
    } finally {
      draft.endSubmit();
      setSaving(false);
    }
  };

  // Match NewTransactionModalForm visual tokens + 16px mobile input font (prevents iOS focus zoom)
  const surfaceBg = isDark ? '#0f172a' : '#f8fafc';
  const cardBg = isDark ? '#1e293b' : '#ffffff';
  const fieldBorder = isDark ? 'rgba(148, 163, 184, 0.24)' : 'rgba(15, 23, 42, 0.14)';
  const selectedCardBg = isDark ? 'rgba(37, 99, 235, 0.16)' : 'rgba(37, 99, 235, 0.08)';
  const selectedCardBorder = '#3b82f6';
  const pillInputSx = {
    '& .MuiOutlinedInput-root': {
      borderRadius: 2.25,
      bgcolor: isDark ? '#131d31' : '#ffffff',
      fontSize: { xs: '16px', sm: '0.875rem' },
      '& fieldset': { borderColor: fieldBorder },
      '&:hover fieldset': { borderColor: '#3b82f6' }
    },
    '& .MuiInputBase-input, & .MuiSelect-select, & input': {
      fontSize: { xs: '16px', sm: '0.875rem' }
    }
  };

  const canSettleCurrent = Boolean(
    selectedSection?.supportsSettlement &&
    isMovementSection &&
    counterpartyType !== 'مقاول' &&
    movementType !== 'وارد'
  );

  return (
    <>
      <Dialog
      open={open}
      onClose={() => !saving && onClose()}
      fullScreen={isMobile}
      fullWidth
      maxWidth="md"
      PaperProps={{
        sx: {
          bgcolor: surfaceBg,
          display: 'flex',
          flexDirection: 'column',
          height: isMobile ? '100dvh' : 'auto',
          maxHeight: isMobile ? '100dvh' : '92vh',
          overflow: 'hidden',
          borderRadius: isMobile ? 0 : 3
        }
      }}
    >
      <Box
        component="form"
        onSubmit={(e) => void handleSubmit(e, ((e.nativeEvent as SubmitEvent).submitter as HTMLButtonElement | null)?.value === 'another')}
        sx={{ display: 'flex', flexDirection: 'column', height: '100%', minHeight: 0, overflow: 'hidden' }}
      >
        {/* Fixed Modal Header */}
        <Box
          sx={{
            px: { xs: 2, sm: 3 },
            py: 1.75,
            borderBottom: '1px solid',
            borderColor: 'divider',
            display: 'flex',
            alignItems: 'center',
            justifyContent: 'space-between',
            gap: 1.5,
            flexShrink: 0,
            bgcolor: surfaceBg
          }}
        >
          <Stack direction="row" spacing={1.25} alignItems="center" sx={{ minWidth: 0 }}>
            <Box
              sx={{
                width: 38,
                height: 38,
                borderRadius: 2,
                display: 'grid',
                placeItems: 'center',
                bgcolor: isDark ? 'rgba(37, 99, 235, 0.2)' : 'rgba(37, 99, 235, 0.1)',
                color: '#3b82f6',
                flexShrink: 0
              }}
            >
              <IconReceipt size={20} />
            </Box>
            <Box sx={{ minWidth: 0 }}>
              <Typography variant="h4" sx={{ fontWeight: 850, lineHeight: 1.25 }}>
                تسجيل عملية جديدة
              </Typography>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 600 }} noWrap>
                {options?.projectName || projects.find((p) => p.id === selectedProjectId)?.name || 'اختر المشروع'}
              </Typography>
            </Box>
          </Stack>
          <IconButton onClick={onClose} disabled={saving} aria-label="إغلاق" size="small" sx={{ color: 'text.secondary' }}>
            <IconX size={20} />
          </IconButton>
        </Box>

        {/* Independent Scrolling Body */}
        <Box
          sx={{
            flex: 1,
            minHeight: 0,
            overflowY: 'auto',
            WebkitOverflowScrolling: 'touch',
            px: { xs: 2, sm: 3 },
            py: 2
          }}
        >
          <Stack spacing={2}>
            {feedback && (
              <Alert
                severity={feedback.severity}
                onClose={() => setFeedback(null)}
                action={
                  failedUploads ? (
                    <Button color="inherit" size="small" disabled={retryingUploads} onClick={() => void retryFailedUploads()}>
                      {retryingUploads ? 'جاري الرفع...' : 'إعادة رفع المرفقات'}
                    </Button>
                  ) : undefined
                }
              >
                {feedback.text}
              </Alert>
            )}

            {/* Project Selector (when multiple authorized projects exist) */}
            {projects.length > 1 && (
              <TextField
                select
                fullWidth
                size="small"
                label="المشروع"
                value={selectedProjectId}
                onChange={(e) => {
                  const pid = Number(e.target.value);
                  setSelectedProjectId(pid);
                  setActiveProjectId(pid);
                }}
                sx={pillInputSx}
              >
                {projects.map((p) => (
                  <MenuItem key={p.id} value={p.id}>
                    {p.name} ({p.code})
                  </MenuItem>
                ))}
              </TextField>
            )}

            {/* Dynamic Destination Section Selector from GET /api/projects/{id}/operation-entry */}
            <Box>
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.75 }}>
                القسم المستهدف *
              </Typography>
              {loadingOptions ? (
                <Stack direction="row" spacing={1} alignItems="center" sx={{ py: 1 }}>
                  <CircularProgress size={18} />
                  <Typography variant="body2" color="text.secondary">جاري تحميل الأقسام المفعّلة...</Typography>
                </Stack>
              ) : optionsError ? (
                <Alert severity="error">{optionsError}</Alert>
              ) : creatableSections.length === 0 ? (
                <Alert severity="warning">لا توجد أقسام عمليات مسموح بالتسجيل فيها على هذا المشروع.</Alert>
              ) : (
                <Stack direction="row" spacing={0.85} flexWrap="wrap" useFlexGap>
                  {creatableSections.map((sec) => {
                    const active = selectedSection?.name === sec.name;
                    return (
                      <Chip
                        key={`${sec.key}-${sec.name}`}
                        label={sec.name}
                        clickable
                        onClick={() => handleSelectSection(sec.name)}
                        color={active ? 'primary' : 'default'}
                        variant={active ? 'filled' : 'outlined'}
                        sx={{
                          fontWeight: 800,
                          minHeight: 36,
                          px: 0.5,
                          borderRadius: 2
                        }}
                      />
                    );
                  })}
                </Stack>
              )}
            </Box>

            {selectedSection && (
              <>
                {/* Date + Currency Row */}
                <Grid container spacing={1.25}>
                  <Grid size={{ xs: 7, sm: 6 }}>
                    <TextField
                      fullWidth
                      size="small"
                      type="date"
                      label="تاريخ العملية"
                      value={operationDate}
                      onChange={(e) => setOperationDate(e.target.value)}
                      InputLabelProps={{ shrink: true }}
                      sx={pillInputSx}
                    />
                  </Grid>
                  <Grid size={{ xs: 5, sm: 6 }}>
                    <TextField
                      select
                      fullWidth
                      size="small"
                      label="العملة"
                      value={isMovementSection ? currency : 'EGP'}
                      disabled={!isMovementSection}
                      onChange={(e) => setCurrency(e.target.value as 'EGP' | 'USD')}
                      sx={pillInputSx}
                    >
                      <MenuItem value="EGP">جنيه مصري (EGP)</MenuItem>
                      {isMovementSection && <MenuItem value="USD">دولار (USD)</MenuItem>}
                    </TextField>
                  </Grid>
                </Grid>

                {/* Essential Description */}
                <TextField
                  fullWidth
                  required
                  size="small"
                  label="وصف العملية *"
                  placeholder="مثال: صب قاعدة المحور A أو توريد خامات"
                  value={description}
                  onChange={(e) => setDescription(e.target.value)}
                  sx={pillInputSx}
                />

                {/* Valuation Basis Toggle (Quantity vs Direct Amount) */}
                <Box>
                  <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 0.75 }}>
                    <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                      طريقة التقييم المالي *
                    </Typography>
                    {computedTotal > 0 && (
                      <Typography variant="subtitle2" color="primary.main" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
                        الإجمالي: {formatFinancialAmount(computedTotal)} {isMovementSection ? currency : 'EGP'}
                      </Typography>
                    )}
                  </Stack>
                  <Box
                    sx={{
                      display: 'grid',
                      gridTemplateColumns:
                        selectedSection.supportsQuantity && selectedSection.supportsDirectAmount ? '1fr 1fr' : '1fr',
                      gap: 0.65,
                      p: 0.5,
                      borderRadius: 99,
                      bgcolor: cardBg,
                      border: '1px solid',
                      borderColor: fieldBorder
                    }}
                  >
                    {selectedSection.supportsQuantity && (
                      <Button
                        type="button"
                        size="small"
                        onClick={() => setValuationBasis('quantity')}
                        sx={{
                          borderRadius: 99,
                          minHeight: 36,
                          fontWeight: 800,
                          bgcolor: valuationBasis === 'quantity' ? '#2563eb' : 'transparent',
                          color: valuationBasis === 'quantity' ? '#ffffff' : 'text.secondary'
                        }}
                      >
                        بالكمية وسعر الوحدة
                      </Button>
                    )}
                    {selectedSection.supportsDirectAmount && (
                      <Button
                        type="button"
                        size="small"
                        onClick={() => setValuationBasis('direct_amount')}
                        sx={{
                          borderRadius: 99,
                          minHeight: 36,
                          fontWeight: 800,
                          bgcolor: valuationBasis === 'direct_amount' ? '#2563eb' : 'transparent',
                          color: valuationBasis === 'direct_amount' ? '#ffffff' : 'text.secondary'
                        }}
                      >
                        مبلغ مباشر (مقطوعية)
                      </Button>
                    )}
                  </Box>
                </Box>

                {/* Quantity + Unit Price + Unit OR Direct Amount + Unit */}
                {valuationBasis === 'direct_amount' ? (
                  <Grid container spacing={1.25}>
                    <Grid size={{ xs: 12, sm: 7 }}>
                      <TextField
                        fullWidth
                        required
                        size="small"
                        type="number"
                        label={`المبلغ المباشر (${isMovementSection ? currency : 'EGP'}) *`}
                        placeholder="0"
                        inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                        value={directAmount}
                        onChange={(e) => setDirectAmount(e.target.value)}
                        sx={pillInputSx}
                      />
                    </Grid>
                    <Grid size={{ xs: 12, sm: 5 }}>
                      <Autocomplete
                        freeSolo
                        fullWidth
                        size="small"
                        options={mergedUnits}
                        value={unit}
                        inputValue={unit}
                        onInputChange={(_, val) => setUnit(val)}
                        onChange={(_, val) => setUnit(typeof val === 'string' ? val : '')}
                        renderInput={(params) => (
                          <TextField {...params} label="الوحدة (اختياري)" placeholder="مقطوعية" sx={pillInputSx} />
                        )}
                      />
                    </Grid>
                  </Grid>
                ) : (
                  <Grid container spacing={1.25}>
                    <Grid size={{ xs: 6, sm: 4 }}>
                      <TextField
                        fullWidth
                        required
                        size="small"
                        type="number"
                        label="الكمية *"
                        placeholder="0"
                        inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                        value={quantity}
                        onChange={(e) => setQuantity(e.target.value)}
                        sx={pillInputSx}
                      />
                    </Grid>
                    <Grid size={{ xs: 6, sm: 4 }}>
                      <TextField
                        fullWidth
                        required
                        size="small"
                        type="number"
                        label="سعر الوحدة *"
                        placeholder="0"
                        inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                        value={unitPrice}
                        onChange={(e) => setUnitPrice(e.target.value)}
                        sx={pillInputSx}
                      />
                    </Grid>
                    <Grid size={{ xs: 12, sm: 4 }}>
                      <Autocomplete
                        freeSolo
                        fullWidth
                        size="small"
                        options={mergedUnits}
                        value={unit}
                        inputValue={unit}
                        onInputChange={(_, val) => setUnit(val)}
                        onChange={(_, val) => setUnit(typeof val === 'string' ? val : '')}
                        renderInput={(params) => (
                          <TextField {...params} label="الوحدة" placeholder="اختر أو اكتب وحدة..." sx={pillInputSx} />
                        )}
                      />
                    </Grid>
                  </Grid>
                )}

                {/* Counterparty Cards (exact NewTransactionModalForm visual pattern) */}
                <Box>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', fontWeight: 700, mb: 0.75 }}>
                    الطرف المالي (اختياري)
                  </Typography>
                  <Grid container spacing={1}>
                    {(
                      [
                        { value: 'مورد', label: 'مورد', icon: <IconTruckDelivery size={20} stroke={1.8} /> },
                        { value: 'مقاول', label: 'مقاول', icon: <IconHelmet size={20} stroke={1.8} /> },
                        { value: 'بدون طرف', label: 'بدون طرف', icon: <IconCircleMinus size={20} stroke={1.8} /> }
                      ] as const
                    ).map((card) => {
                      const selected = counterpartyType === card.value;
                      return (
                        <Grid key={card.value} size={{ xs: 4 }}>
                          <Box
                            role="button"
                            tabIndex={0}
                            onClick={() => handleCounterpartySelect(card.value)}
                            onKeyDown={(e) => {
                              if (e.key === 'Enter' || e.key === ' ') {
                                e.preventDefault();
                                handleCounterpartySelect(card.value);
                              }
                            }}
                            sx={{
                              position: 'relative',
                              p: 1.15,
                              borderRadius: 2.25,
                              border: '1.5px solid',
                              borderColor: selected ? selectedCardBorder : fieldBorder,
                              bgcolor: selected ? selectedCardBg : cardBg,
                              cursor: 'pointer',
                              display: 'flex',
                              flexDirection: 'column',
                              alignItems: 'center',
                              gap: 0.5,
                              transition: 'all 0.15s ease'
                            }}
                          >
                            <Box sx={{ color: selected ? '#3b82f6' : 'text.secondary', display: 'flex' }}>{card.icon}</Box>
                            <Typography variant="caption" sx={{ fontWeight: 800, color: selected ? '#3b82f6' : 'text.primary' }}>
                              {card.label}
                            </Typography>
                            {selected && (
                              <Box sx={{ position: 'absolute', top: 5, insetInlineEnd: 5, color: '#3b82f6', display: 'flex' }}>
                                <IconCircleCheck size={15} />
                              </Box>
                            )}
                          </Box>
                        </Grid>
                      );
                    })}
                  </Grid>
                </Box>

                {counterpartyType === 'مورد' && (
                  <Stack direction="row" spacing={1} alignItems="center">
                    <Autocomplete
                      fullWidth
                      size="small"
                      loading={loadingParties}
                      loadingText="جاري تحميل الموردين..."
                      noOptionsText="لا يوجد موردون مطابقون للبحث"
                      options={supplierOptions}
                      value={supplierOptions.find((s) => !s.isAddNew && s.id === supplierId) ?? null}
                      filterOptions={(opts, state) => {
                        const q = normalizeSearch(state.inputValue);
                        const addOpt = opts.find((o) => o.isAddNew);
                        const filtered = opts.filter((o) => {
                          if (o.isAddNew) return false;
                          if (!q) return true;
                          return (
                            normalizeSearch(o.name).includes(q) ||
                            (o.subtitle ? normalizeSearch(o.subtitle).includes(q) : false) ||
                            (o.phone ? normalizeSearch(o.phone).includes(q) : false)
                          );
                        });
                        if (filtered.length === 0) return [];
                        return addOpt ? [...filtered, addOpt] : filtered;
                      }}
                      getOptionLabel={(s) => (s.subtitle ? `${s.name} · ${s.subtitle}` : s.name)}
                      isOptionEqualToValue={(a, b) => a.id === b.id}
                      onChange={(_, val) => {
                        if (val?.isAddNew) {
                          openQuickCreate('supplier');
                          return;
                        }
                        setSupplierId(val ? val.id : '');
                      }}
                      renderOption={(props, option) => {
                        const { key, ...rest } = props;
                        return (
                          <li key={key} {...rest}>
                            {option.isAddNew ? (
                              <Stack direction="row" spacing={1} alignItems="center" sx={{ color: 'primary.main', fontWeight: 800 }}>
                                <IconUserPlus size={16} />
                                <span>{option.name}</span>
                              </Stack>
                            ) : (
                              <Box>
                                <Typography variant="body2" sx={{ fontWeight: 700 }}>{option.name}</Typography>
                                {option.subtitle && (
                                  <Typography variant="caption" color="text.secondary">{option.subtitle}</Typography>
                                )}
                              </Box>
                            )}
                          </li>
                        );
                      }}
                      renderInput={(params) => <TextField {...params} label="المورد *" placeholder="ابحث عن المورد المسجل..." sx={pillInputSx} />}
                    />
                    {canCreateParty && (
                      <Button type="button" size="small" variant="outlined" onClick={() => openQuickCreate('supplier')} sx={{ whiteSpace: 'nowrap', minHeight: 40 }}>
                        إضافة مورد جديد
                      </Button>
                    )}
                  </Stack>
                )}

                {counterpartyType === 'مقاول' && (
                  <Stack direction="row" spacing={1} alignItems="center">
                    <Autocomplete
                      fullWidth
                      size="small"
                      loading={loadingParties}
                      loadingText="جاري تحميل المقاولين..."
                      noOptionsText="لا يوجد مقاولون مطابقون للبحث"
                      options={contractorOptions}
                      value={contractorOptions.find((c) => !c.isAddNew && c.id === contractorId) ?? null}
                      filterOptions={(opts, state) => {
                        const q = normalizeSearch(state.inputValue);
                        const addOpt = opts.find((o) => o.isAddNew);
                        const filtered = opts.filter((o) => {
                          if (o.isAddNew) return false;
                          if (!q) return true;
                          return (
                            normalizeSearch(o.name).includes(q) ||
                            (o.phone ? normalizeSearch(o.phone).includes(q) : false)
                          );
                        });
                        if (filtered.length === 0) return [];
                        return addOpt ? [...filtered, addOpt] : filtered;
                      }}
                      getOptionLabel={(c) => c.name}
                      isOptionEqualToValue={(a, b) => a.id === b.id}
                      onChange={(_, val) => {
                        if (val?.isAddNew) {
                          openQuickCreate('contractor');
                          return;
                        }
                        setContractorId(val ? val.id : '');
                      }}
                      renderOption={(props, option) => {
                        const { key, ...rest } = props;
                        return (
                          <li key={key} {...rest}>
                            {option.isAddNew ? (
                              <Stack direction="row" spacing={1} alignItems="center" sx={{ color: 'primary.main', fontWeight: 800 }}>
                                <IconUserPlus size={16} />
                                <span>{option.name}</span>
                              </Stack>
                            ) : (
                              <Typography variant="body2" sx={{ fontWeight: 700 }}>{option.name}</Typography>
                            )}
                          </li>
                        );
                      }}
                      renderInput={(params) => <TextField {...params} label="المقاول *" placeholder="ابحث عن المقاول المسجل..." sx={pillInputSx} />}
                    />
                    {canCreateParty && (
                      <Button type="button" size="small" variant="outlined" onClick={() => openQuickCreate('contractor')} sx={{ whiteSpace: 'nowrap', minHeight: 40 }}>
                        إضافة مقاول جديد
                      </Button>
                    )}
                  </Stack>
                )}

                {/* Settlement controls — ONLY displayed when supported by the server contract */}
                {canSettleCurrent ? (
                  <Stack spacing={1.25}>
                    <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                      طريقة السداد
                    </Typography>
                    <Box
                      sx={{
                        display: 'grid',
                        gridTemplateColumns: 'repeat(3, 1fr)',
                        gap: 0.65,
                        p: 0.5,
                        borderRadius: 99,
                        bgcolor: cardBg,
                        border: '1px solid',
                        borderColor: fieldBorder
                      }}
                    >
                      {(
                        [
                          { value: 'cash', label: 'نقدي' },
                          { value: 'credit', label: 'آجل' },
                          { value: 'partial', label: 'جزئي' }
                        ] as const
                      ).map((opt) => (
                        <Button
                          key={opt.value}
                          type="button"
                          size="small"
                          onClick={() => setPaymentMode(opt.value)}
                          sx={{
                            borderRadius: 99,
                            minHeight: 34,
                            fontWeight: 800,
                            bgcolor: paymentMode === opt.value ? (isDark ? '#25324a' : '#1e293b') : 'transparent',
                            color: paymentMode === opt.value ? '#ffffff' : 'text.secondary'
                          }}
                        >
                          {opt.label}
                        </Button>
                      ))}
                    </Box>
                    {paymentMode === 'partial' && (
                      <TextField
                        fullWidth
                        size="small"
                        type="number"
                        label={`المبلغ المدفوع الآن (${currency})`}
                        inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }}
                        value={partialPaidAmount}
                        onChange={(e) => setPartialPaidAmount(e.target.value)}
                        sx={pillInputSx}
                      />
                    )}
                    {paymentMode !== 'credit' && (
                      <>
                        <TextField
                          select
                          fullWidth
                          size="small"
                          label="مصدر الدفع"
                          value={paymentSource}
                          onChange={(e) => setPaymentSource(e.target.value as 'مكتب' | 'مهندس' | 'مالك مباشر')}
                          sx={pillInputSx}
                        >
                          <MenuItem value="مكتب">مكتب (عهدة المكتب)</MenuItem>
                          <MenuItem value="مهندس">مهندس (عهدة مهندس الموقع)</MenuItem>
                          <MenuItem value="مالك مباشر">مالك مباشر (دفع مباشر من المالك)</MenuItem>
                        </TextField>
                        {paymentSource === 'مهندس' && (
                          <PayingCustodian projectId={Number(selectedProjectId)} value={payingCustodianId} change={setPayingCustodianId} />
                        )}
                      </>
                    )}
                  </Stack>
                ) : (
                  <Alert severity="info" sx={{ py: 0.5, fontSize: '0.8rem' }}>
                    {isMovementSection && counterpartyType === 'مقاول'
                      ? 'أعمال المقاول تُسجل كالتزام آجل هنا، ويتم سدادها لاحقاً من «كشوف وحسابات المقاولين».'
                      : 'يتم تسجيل هذا القسم كالتزام مالي معتمد في جدوله الرسمي دون تكرار، وتتم التسويات من حساب المورد أو المقاول.'}
                  </Alert>
                )}

                {/* Collapsible Optional Technical Details ("تفاصيل إضافية") */}
                <Box sx={{ border: '1px solid', borderColor: fieldBorder, borderRadius: 2.25, bgcolor: cardBg, overflow: 'hidden' }}>
                  <Button
                    type="button"
                    fullWidth
                    onClick={() => setDetailsOpen((prev) => !prev)}
                    endIcon={detailsOpen ? <IconChevronUp size={18} /> : <IconChevronDown size={18} />}
                    sx={{
                      justifyContent: 'space-between',
                      px: 2,
                      py: 1.15,
                      fontWeight: 800,
                      color: 'text.primary'
                    }}
                  >
                    تفاصيل إضافية (اختياري)
                  </Button>
                  <Collapse in={detailsOpen}>
                    <Divider />
                    <Box sx={{ p: 2 }}>
                      <Grid container spacing={1.25}>
                        {isMovementSection && (
                          <>
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField
                                select
                                fullWidth
                                size="small"
                                label="نوع الحركة"
                                value={movementType}
                                onChange={(e) => setMovementType(e.target.value as 'مصروفات' | 'وارد')}
                                sx={pillInputSx}
                              >
                                <MenuItem value="مصروفات">مصروفات / صادر</MenuItem>
                                <MenuItem value="وارد">وارد / تمويل</MenuItem>
                              </TextField>
                            </Grid>
                            {movementType === 'وارد' ? (
                              <>
                                <Grid size={{ xs: 12, sm: 6 }}>
                                  <TextField fullWidth size="small" label="مصدر التمويل" value={fundingSource} onChange={(e) => setFundingSource(e.target.value)} sx={pillInputSx} />
                                </Grid>
                                <Grid size={{ xs: 12, sm: 6 }}>
                                  <TextField fullWidth size="small" label="المستلم" value={recipient} onChange={(e) => setRecipient(e.target.value)} sx={pillInputSx} />
                                </Grid>
                              </>
                            ) : (
                              <Grid size={{ xs: 12, sm: 6 }}>
                                <Autocomplete
                                  freeSolo
                                  fullWidth
                                  size="small"
                                  options={[...APPROVED_WORK_CATEGORIES]}
                                  value={workCategory}
                                  inputValue={workCategory}
                                  onInputChange={(_, val) => setWorkCategory(val)}
                                  onChange={(_, val) => setWorkCategory(typeof val === 'string' ? val : '')}
                                  renderInput={(params) => <TextField {...params} label="تصنيف الأعمال" sx={pillInputSx} />}
                                />
                              </Grid>
                            )}
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="المرجع / رقم الإيصال" value={reference} onChange={(e) => setReference(e.target.value)} sx={pillInputSx} />
                            </Grid>
                          </>
                        )}

                        {isExcavation && (
                          <>
                            {valuationBasis === 'quantity' && (
                              <>
                                <Grid size={{ xs: 12, sm: 6 }}>
                                  <TextField
                                    select
                                    fullWidth
                                    size="small"
                                    label="طريقة القياس"
                                    value={calculationMethod}
                                    onChange={(e) => setCalculationMethod(e.target.value)}
                                    sx={pillInputSx}
                                  >
                                    <MenuItem value="كمية مباشرة">كمية مباشرة</MenuItem>
                                    <MenuItem value="مساحة">مساحة (طول × عرض)</MenuItem>
                                    <MenuItem value="حجم">حجم (طول × عرض × عمق)</MenuItem>
                                  </TextField>
                                </Grid>
                                {(calculationMethod === 'مساحة' || calculationMethod === 'حجم') && (
                                  <>
                                    <Grid size={{ xs: 4 }}>
                                      <TextField fullWidth size="small" type="number" label="الطول" value={lengthVal} onChange={(e) => setLengthVal(e.target.value)} inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }} sx={pillInputSx} />
                                    </Grid>
                                    <Grid size={{ xs: 4 }}>
                                      <TextField fullWidth size="small" type="number" label="العرض" value={widthVal} onChange={(e) => setWidthVal(e.target.value)} inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }} sx={pillInputSx} />
                                    </Grid>
                                  </>
                                )}
                                {calculationMethod === 'حجم' && (
                                  <Grid size={{ xs: 4 }}>
                                    <TextField fullWidth size="small" type="number" label="العمق" value={depthVal} onChange={(e) => setDepthVal(e.target.value)} inputProps={{ inputMode: 'decimal', min: 0, step: 'any' }} sx={pillInputSx} />
                                  </Grid>
                                )}
                              </>
                            )}
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="نوع التربة" value={soilType} onChange={(e) => setSoilType(e.target.value)} sx={pillInputSx} />
                            </Grid>
                          </>
                        )}

                        {isConcrete && (
                          <>
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="نوع الخرسانة" placeholder="خرسانة مسلحة / عادية" value={concreteType} onChange={(e) => setConcreteType(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="العنصر الإنشائي" placeholder="قواعد / أعمدة / سقف" value={elementType} onChange={(e) => setElementType(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 6 }}>
                              <TextField fullWidth size="small" label="رتبة الخلطة" placeholder="C30 / 350" value={mixGrade} onChange={(e) => setMixGrade(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 6 }}>
                              <TextField fullWidth size="small" label="رقم بون التسليم" value={deliveryNoteNumber} onChange={(e) => setDeliveryNoteNumber(e.target.value)} sx={pillInputSx} />
                            </Grid>
                          </>
                        )}

                        {isSteel && (
                          <>
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="نوع العملية" placeholder="توريد حديد" value={steelOperationType} onChange={(e) => setSteelOperationType(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 6, sm: 3 }}>
                              <TextField fullWidth size="small" label="نوع الحديد" value={steelType} onChange={(e) => setSteelType(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 6, sm: 3 }}>
                              <TextField fullWidth size="small" label="القطر" placeholder="12mm / 16mm" value={barDiameter} onChange={(e) => setBarDiameter(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 6 }}>
                              <TextField fullWidth size="small" label="الرتبة" value={steelGrade} onChange={(e) => setSteelGrade(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 6 }}>
                              <TextField fullWidth size="small" label="رقم إذن التوريد" value={deliveryNoteNumber} onChange={(e) => setDeliveryNoteNumber(e.target.value)} sx={pillInputSx} />
                            </Grid>
                          </>
                        )}

                        {isFinishing && (
                          <>
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="المنطقة / الفراغ" placeholder="الدور الأرضي / الواجهة" value={areaName} onChange={(e) => setAreaName(e.target.value)} sx={pillInputSx} />
                            </Grid>
                            <Grid size={{ xs: 12, sm: 6 }}>
                              <TextField fullWidth size="small" label="التصنيف المحاسبي" value={accountCategory} onChange={(e) => setAccountCategory(e.target.value)} sx={pillInputSx} />
                            </Grid>
                          </>
                        )}

                        <Grid size={{ xs: 12 }}>
                          <TextField fullWidth multiline minRows={2} size="small" label={isMovementSection ? 'تفاصيل وملاحظات' : 'ملاحظات'} value={details} onChange={(e) => setDetails(e.target.value)} sx={pillInputSx} />
                        </Grid>
                      </Grid>
                    </Box>
                  </Collapse>
                </Box>

                {/* Attachments Area */}
                <Box
                  sx={{
                    p: 1.5,
                    borderRadius: 2.25,
                    border: '1.5px dashed',
                    borderColor: fieldBorder,
                    bgcolor: cardBg
                  }}
                >
                  <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                    <Stack direction="row" spacing={1} alignItems="center">
                      <Box sx={{ color: '#3b82f6', display: 'flex' }}>
                        {isMobile ? <IconCamera size={20} /> : <IconUpload size={20} />}
                      </Box>
                      <Box>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                          المرفقات (اختياري)
                        </Typography>
                        <Typography variant="caption" color="text.secondary">
                          صور أو PDF — حتى 20 م.ب
                        </Typography>
                      </Box>
                    </Stack>
                    <Stack direction="row" spacing={0.75}>
                      <Button
                        type="button"
                        size="small"
                        variant="outlined"
                        startIcon={<IconCamera size={15} />}
                        onClick={() => cameraInputRef.current?.click()}
                        sx={{ borderRadius: 2, fontWeight: 700 }}
                      >
                        كاميرا
                      </Button>
                      <Button
                        type="button"
                        size="small"
                        variant="outlined"
                        startIcon={<IconPhoto size={15} />}
                        onClick={() => fileInputRef.current?.click()}
                        sx={{ borderRadius: 2, fontWeight: 700 }}
                      >
                        ملف / PDF
                      </Button>
                    </Stack>
                  </Stack>
                  <input
                    ref={cameraInputRef}
                    hidden
                    type="file"
                    accept="image/*"
                    capture="environment"
                    onChange={(e) => {
                      if (e.target.files?.length) void draft.select(Array.from(e.target.files));
                      e.target.value = '';
                    }}
                  />
                  <input
                    ref={fileInputRef}
                    hidden
                    multiple
                    type="file"
                    accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx"
                    onChange={(e) => {
                      if (e.target.files?.length) void draft.select(Array.from(e.target.files));
                      e.target.value = '';
                    }}
                  />
                  {draft.entries.length > 0 && (
                    <Box sx={{ mt: 1.25 }}>
                      <EmgAttachmentQualityControl
                        preserveOriginal={draft.originalQuality}
                        onChange={draft.changeQuality}
                        attachment={draft.entries[0]?.result}
                        disabled={saving}
                      />
                      <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ mt: 1 }}>
                        {attachments.map((file, idx) => (
                          <Chip
                            key={`${file.name}-${idx}`}
                            size="small"
                            icon={file.type === 'application/pdf' ? <IconFileTypePdf size={14} /> : <IconPhoto size={14} />}
                            label={file.name}
                            onDelete={() => draft.remove(idx)}
                          />
                        ))}
                      </Stack>
                    </Box>
                  )}
                </Box>
              </>
            )}
          </Stack>
        </Box>

        {/* Separate Non-Overlapping Save Footer (hidden on mobile while virtual keyboard is open) */}
        {!(isMobile && keyboardOpen) && (
          <Box
            data-testid="unified-operation-footer"
            sx={{
              px: { xs: 2, sm: 3 },
              py: 1.5,
              pb: { xs: 'calc(14px + env(safe-area-inset-bottom, 0px))', sm: 1.5 },
              borderTop: '1px solid',
              borderColor: 'divider',
              bgcolor: surfaceBg,
              flexShrink: 0
            }}
          >
            <Grid container spacing={1}>
              <Grid size={{ xs: 12, sm: 6 }}>
                <Button
                  fullWidth
                  type="submit"
                  disabled={saving || draft.preparing || !selectedSection}
                  variant="contained"
                  startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconCheck size={18} />}
                  sx={{
                    minHeight: 46,
                    borderRadius: 2.25,
                    fontWeight: 850,
                    bgcolor: '#2563eb',
                    color: '#ffffff',
                    '&:hover': { bgcolor: '#1d4ed8' }
                  }}
                >
                  {saving ? 'جاري الحفظ...' : 'حفظ العملية'}
                </Button>
              </Grid>
              {!isMobile && (
                <Grid size={{ xs: 12, sm: 6 }}>
                  <Button
                    fullWidth
                    type="submit"
                    value="another"
                    disabled={saving || draft.preparing || !selectedSection}
                    variant="outlined"
                    sx={{
                      minHeight: 46,
                      borderRadius: 2.25,
                      fontWeight: 800,
                      borderColor: fieldBorder,
                      color: 'text.primary'
                    }}
                  >
                    حفظ وإضافة أخرى
                  </Button>
                </Grid>
              )}
            </Grid>
          </Box>
        )}
      </Box>
      </Dialog>

    <Dialog open={quickCreateOpen} onClose={() => !quickCreateSaving && setQuickCreateOpen(false)} fullWidth maxWidth="xs">
      <DialogTitle>{quickCreateKind === 'supplier' ? 'إضافة مورد جديد' : 'إضافة مقاول جديد'}</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          {quickCreateError && <Alert severity="error">{quickCreateError}</Alert>}
          <TextField
            autoFocus
            required
            fullWidth
            size="small"
            label={quickCreateKind === 'supplier' ? 'اسم المورد' : 'اسم المقاول'}
            value={quickCreateName}
            onChange={(event) => {
              setQuickCreateName(event.target.value);
              if (quickCreateError) setQuickCreateError('');
            }}
          />
          {quickCreateKind === 'supplier' && (
            <TextField
              fullWidth
              size="small"
              label="تخصص / نوع المورد (اختياري)"
              value={quickCreateSupplierType}
              onChange={(event) => setQuickCreateSupplierType(event.target.value)}
            />
          )}
          <TextField
            fullWidth
            size="small"
            label="رقم الهاتف (اختياري)"
            value={quickCreatePhone}
            onChange={(event) => setQuickCreatePhone(event.target.value)}
          />
          <Typography variant="caption" color="text.secondary">
            ستظل بيانات العملية الحالية محفوظة وسيتم اختيار الطرف الجديد تلقائياً.
          </Typography>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={() => setQuickCreateOpen(false)} disabled={quickCreateSaving}>إلغاء</Button>
        <Button onClick={() => void saveQuickParty()} variant="contained" disabled={quickCreateSaving || !quickCreateName.trim()}>
          {quickCreateSaving ? 'جاري الحفظ...' : 'حفظ واختيار'}
        </Button>
      </DialogActions>
    </Dialog>
    </>
  );
}
