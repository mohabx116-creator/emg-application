import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';
import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Alert,
  Avatar,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControl,
  Grid,
  IconButton,
  InputAdornment,
  InputLabel,
  MenuItem,
  Select,
  Skeleton,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tabs,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import {
  IconArrowRight,
  IconBuilding,
  IconDownload,
  IconEdit,
  IconEye,
  IconFileDescription,
  IconPaperclip,
  IconPlus,
  IconRefresh,
  IconSearch,
  IconTrash,
  IconUserPlus,
  IconX
} from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  createEmgContract,
  createEmgContractItem,
  createEmgContractor,
  createEmgContractorDraft,
  createEmgContractorStatement,
  createEmgContractorPayment,
  cancelEmgContractorStatementWithResolution,
  consumeEmgCredit,
  correctEmgTransaction,
  deleteEmgTransaction,
  downloadEmgAttachment,
  downloadEmgContractorDraft,
  executeEmgWorkflow,
  getEmgAttachmentPreviewUrl,
  getEmgAttachments,
  getEmgContractItems,
  getEmgContractorContracts,
  getEmgContractorStatements,
  getEmgContractorPayments,
  getEmgContractors,
  getEmgEligibleContractorWork,
  getEmgSiteMovements,
  previewEmgTransaction,
  uploadEmgAttachment,
  type EmgAttachment,
  type EmgContract,
  type EmgContractItem,
  type EmgContractor,
  type EmgContractorAccountSource,
  type EmgContractorPayment,
  type EmgContractorStatement,
  type EmgEligibleContractorWork,
  type EmgSiteMovement
} from 'api/emg';
import { invalidateEmgFinancialCaches, useEmgProjectsCache } from 'hooks/useEmgData';
import ConfirmDialog from 'ui-component/emg/ConfirmDialog';
import FinancialResolutionDialog, { type FinancialResolutionSuccess } from 'ui-component/emg/FinancialResolutionDialog';
import { formatEmgMoney, getLocalIsoDate } from 'utils/emgFormatting';

type DraftLineInput = {
  id: string;
  contractItemId: number;
  workKey: string;
  sourceEntityType: string;
  sourceEntityId: number;
  quantity: string;
  unitRate: number;
  sourceReference: string;
};

function createEmptyDraftLine(): DraftLineInput {
  return {
    id: `${Date.now()}-${Math.random().toString(36).slice(2, 6)}`,
    contractItemId: 0,
    workKey: '',
    sourceEntityType: 'site-movement',
    sourceEntityId: 0,
    quantity: '',
    unitRate: 0,
    sourceReference: ''
  };
}

const isFinanciallyEffectiveStatement = (status: string) => status === 'معتمد' || status === 'مرحّل';

import HistoricalAccountDetails from '../HistoricalAccountDetails';

export default function ContractorStatements() {
  const { user } = useAuth();
  const canManage = !!user?.permissions?.includes('suppliers.manage');
  const canCreate = !!user?.permissions?.includes('suppliers.create');
  const canExport = !!user?.permissions?.includes('reports.export');
  const canPay = !!user?.permissions?.includes('suppliers.payments-create');
  const canReport = !!user?.permissions?.includes('reports.view');
  const canPostStatement = !!user?.permissions?.includes('suppliers.post');
  const canCorrectPayment = hasPermission(user, 'transactions.correct');
  const canCancelPayment = hasPermission(user, 'transactions.cancel');
  const paymentLock = useRef(false);
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const { data: projects = [] } = useEmgProjectsCache(true);

  const [contractors, setContractors] = useState<EmgContractor[]>([]);
  const [allContracts, setAllContracts] = useState<EmgContract[]>([]);
  const [statements, setStatements] = useState<EmgContractorStatement[]>([]);
  const [payments, setPayments] = useState<EmgContractorPayment[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [message, setMessage] = useState('');

  // List filters
  const [search, setSearch] = useState('');
  const [projectFilter, setProjectFilter] = useState<number | ''>('');

  // Selected contractor detail view
  const [selectedContractorId, setSelectedContractorId] = useState<number | null>(null);
  const [detailTab, setDetailTab] = useState(0);

  // Detail sub-data for selected contract
  const [selectedContractId, setSelectedContractId] = useState<number>(0);
  const [contractItems, setContractItems] = useState<EmgContractItem[]>([]);
  const [eligibleWork, setEligibleWork] = useState<EmgEligibleContractorWork[]>([]);

  // Dialogs
  const [addContractorOpen, setAddContractorOpen] = useState(false);
  const [newContractorName, setNewContractorName] = useState('');
  const [newContractorPhone, setNewContractorPhone] = useState('');

  const [addContractOpen, setAddContractOpen] = useState(false);
  const [newContractProjectId, setNewContractProjectId] = useState<number | ''>('');
  const [newContractNumber, setNewContractNumber] = useState('');

  const [newItemDesc, setNewItemDesc] = useState('');
  const [newItemUnit, setNewItemUnit] = useState('');
  const [newItemQty, setNewItemQty] = useState('');
  const [newItemRate, setNewItemRate] = useState('');

  // Multi-line statement creation dialog
  const [createStmtOpen, setCreateStmtOpen] = useState(false);
  const [stmtContractId, setStmtContractId] = useState<number>(0);
  const [stmtPeriodFrom, setStmtPeriodFrom] = useState(getLocalIsoDate());
  const [stmtPeriodTo, setStmtPeriodTo] = useState(getLocalIsoDate());
  const [stmtLines, setStmtLines] = useState<DraftLineInput[]>([createEmptyDraftLine()]);
  const [saving, setSaving] = useState(false);
  const [paymentOpen, setPaymentOpen] = useState(false);
  const [paymentProjectId, setPaymentProjectId] = useState<number | ''>('');
  const [paymentSourceKey, setPaymentSourceKey] = useState<string>('');
  const [paymentAmount, setPaymentAmount] = useState('');
  const [payingId, setPayingId] = useState<number | null>(null);
  const [paymentSource, setPaymentSource] = useState<'مكتب' | 'مالك مباشر' | 'مهندس'>('مكتب');
  const [paymentDate, setPaymentDate] = useState(getLocalIsoDate());
  const [paymentReference, setPaymentReference] = useState('');
  const [paymentMethod, setPaymentMethod] = useState('نقدي');
  const [editPayment, setEditPayment] = useState<EmgContractorPayment | null>(null);
  const [editPaymentAmount, setEditPaymentAmount] = useState('');
  const [editPaymentDate, setEditPaymentDate] = useState(getLocalIsoDate());
  const [editPaymentReference, setEditPaymentReference] = useState('');
  const [pendingCancelPayment, setPendingCancelPayment] = useState<EmgContractorPayment | null>(null);
  const [resolutionPayment, setResolutionPayment] = useState<EmgContractorPayment | null>(null);
  const [resolutionStatement, setResolutionStatement] = useState<EmgContractorStatement | null>(null);
  const [resolutionMode, setResolutionMode] = useState<'deduction' | 'work' | 'cancel' | 'credit'>('cancel');
  const [resolutionAmount, setResolutionAmount] = useState('');
  const [resolutionRefund, setResolutionRefund] = useState('0');
  const [resolutionCredit, setResolutionCredit] = useState('0');
  const [resolutionReason, setResolutionReason] = useState('');
  const [resolutionUnderlying, setResolutionUnderlying] = useState(true);
  const [resolutionPreview, setResolutionPreview] = useState<any>(null);
  const [resolutionTargetId, setResolutionTargetId] = useState<number | ''>('');
  const [movementDetailsMap, setMovementDetailsMap] = useState<Record<number, EmgSiteMovement>>({});
  const [attachmentsTarget, setAttachmentsTarget] = useState<{ entityType: 'contractor-payment' | 'contractor-statement'; entityId: number; title: string } | null>(null);
  const [entityAttachments, setEntityAttachments] = useState<EmgAttachment[]>([]);
  const [attachmentsLoading, setAttachmentsLoading] = useState(false);
  const [attachmentUploading, setAttachmentUploading] = useState(false);
  const [attachmentError, setAttachmentError] = useState('');
  const [failedAttachmentFile, setFailedAttachmentFile] = useState<File | null>(null);
  const [previewAttachment, setPreviewAttachment] = useState<{ file: EmgAttachment; url: string } | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      setError('');
      const [c, contractsList, s, p] = await Promise.all([
        getEmgContractors(),
        getEmgContractorContracts(),
        canReport ? getEmgContractorStatements() : Promise.resolve([]),
        canReport ? getEmgContractorPayments() : Promise.resolve([])
      ]);
      setContractors(c);
      setAllContracts(contractsList);
      setStatements(s);
      setPayments(p);
    } catch {
      setError('تعذر تحميل بيانات كشوف المقاولين.');
    } finally {
      setLoading(false);
    }
  }, [canReport]);

  useEffect(() => {
    void load();
  }, [load]);

  // Load items & eligible work whenever active contract changes
  const activeContractIdForLoad = createStmtOpen ? stmtContractId : selectedContractId;
  useEffect(() => {
    if (!activeContractIdForLoad) {
      setContractItems([]);
      setEligibleWork([]);
      return;
    }
    let active = true;
    void Promise.all([getEmgContractItems(activeContractIdForLoad), canReport ? getEmgEligibleContractorWork(activeContractIdForLoad) : Promise.resolve([])])
      .then(([loadedItems, loadedWork]) => {
        if (!active) return;
        setContractItems(loadedItems);
        setEligibleWork(loadedWork);
      })
      .catch(() => { if (active) setError('تعذر تحميل بنود العقد أو الأعمال المتاحة.'); });
    return () => { active = false; };
  }, [activeContractIdForLoad, canReport]);

  // Contractor account summaries using canonical backend aggregates (never double-counting operational sources)
  const contractorAccounts = useMemo(() => {
    const q = search.trim().toLowerCase();
    const projectNameById = new Map(projects.map((p) => [p.id, p.name]));
    return contractors
      .map((contractor) => {
        const cContracts = allContracts.filter(
          (c) => c.contractorId === contractor.id && (!projectFilter || c.projectId === projectFilter)
        );
        const cStatements = statements.filter(
          (s) => s.contractorId === contractor.id && (!projectFilter || s.projectId === projectFilter)
        );
        const historical = (contractor.historicalBalances ?? []).filter(
          (b) => b.currency === 'EGP' && (!projectFilter || b.projectId === projectFilter)
        );
        const historicalWorks = historical.reduce((sum, b) => sum + b.works, 0);
        const historicalPaid = historical.reduce((sum, b) => sum + b.settlements, 0);

        const hasCanonicalOperational = Array.isArray(contractor.accountBalances) || Array.isArray(contractor.accountSources);
        const operationalBalances = (contractor.accountBalances ?? []).filter(
          (b) => !projectFilter || b.projectId === projectFilter
        );
        const operationalSources = (contractor.accountSources ?? []).filter(
          (s) => !projectFilter || s.projectId === projectFilter
        );

        const projectNames = Array.from(
          new Set(
            [
              ...historical.map((b) => b.projectName),
              ...cContracts.map((c) => c.projectName),
              ...cStatements.map((s) => s.projectName),
              ...operationalBalances.map((b) => projectNameById.get(b.projectId) || `مشروع #${b.projectId}`),
              ...operationalSources.map((s) => projectNameById.get(s.projectId) || `مشروع #${s.projectId}`)
            ].filter(Boolean)
          )
        );

        let operationalObligationEgp = 0;
        let operationalPaidEgp = 0;
        let operationalOutstandingEgp = 0;

        if (hasCanonicalOperational) {
          const egpBalances = operationalBalances.filter((b) => b.currency === 'EGP');
          operationalObligationEgp = egpBalances.reduce((sum, b) => sum + b.obligation, 0);
          operationalPaidEgp = egpBalances.reduce((sum, b) => sum + b.paid, 0);
          operationalOutstandingEgp = egpBalances.reduce((sum, b) => sum + b.outstanding, 0);
        } else {
          const effectiveStatements = cStatements.filter((s) => s.currency === 'EGP' && isFinanciallyEffectiveStatement(s.status));
          operationalObligationEgp = effectiveStatements.reduce((sum, s) => sum + (s.grossAmount || 0), 0);
          operationalPaidEgp = effectiveStatements.reduce((sum, s) => sum + (s.previousPaymentsAmount || 0), 0);
          operationalOutstandingEgp = effectiveStatements.reduce((sum, s) => sum + (s.netAmount || 0), 0);
        }

        const totalEntitlement = historicalWorks + operationalObligationEgp;
        const totalPaid = historicalPaid + operationalPaidEgp;
        const outstandingBalance = historicalWorks - historicalPaid + operationalOutstandingEgp;
        return {
          contractor,
          contracts: cContracts,
          statements: cStatements,
          accountBalances: operationalBalances,
          accountSources: operationalSources,
          projectNames,
          totalEntitlement,
          totalPaid,
          outstandingBalance
        };
      })
      .filter((row) => {
        if (projectFilter && row.projectNames.length === 0) return false;
        if (!q) return true;
        return `${row.contractor.name} ${row.projectNames.join(' ')} ${row.contractor.phone || ''}`.toLowerCase().includes(q);
      });
  }, [contractors, allContracts, statements, projects, search, projectFilter]);

  const selectedAccount = useMemo(
    () => contractorAccounts.find((a) => a.contractor.id === selectedContractorId) || null,
    [contractorAccounts, selectedContractorId]
  );

  // Auto-select first contract when opening a contractor
  useEffect(() => {
    if (selectedAccount && selectedAccount.contracts.length > 0) {
      if (!selectedAccount.contracts.some((c) => c.id === selectedContractId)) {
        setSelectedContractId(selectedAccount.contracts[0].id);
      }
    } else {
      setSelectedContractId(0);
    }
  }, [selectedAccount, selectedContractId]);

  const handleAddContractor = async () => {
    if (!newContractorName.trim()) return;
    setSaving(true);
    try {
      setError('');
      const created = await createEmgContractor({ name: newContractorName.trim(), phone: newContractorPhone.trim() || undefined });
      setNewContractorName('');
      setNewContractorPhone('');
      setAddContractorOpen(false);
      setMessage(`تمت إضافة المقاول "${created.name}" بنجاح.`);
      await load();
      setSelectedContractorId(created.id);
    } catch {
      setError('تعذر إضافة المقاول. تحقق من الصلاحيات.');
    } finally {
      setSaving(false);
    }
  };

  const canViewMovements = !!user?.permissions?.includes('site-movements.view');
  const projectNameById = useMemo(() => new Map(projects.map((p) => [p.id, p.name])), [projects]);

  // Fetch movement details (description, reference, date) for directly linked contractor site movements
  useEffect(() => {
    if (!selectedAccount || !canViewMovements) {
      setMovementDetailsMap({});
      return;
    }
    const movementProjectIds = Array.from(
      new Set(
        selectedAccount.accountSources
          .filter((s) => s.movementId != null)
          .map((s) => s.projectId)
      )
    );
    if (movementProjectIds.length === 0) {
      setMovementDetailsMap({});
      return;
    }
    let active = true;
    void Promise.all(
      movementProjectIds.map((pid) => getEmgSiteMovements(pid).catch(() => [] as EmgSiteMovement[]))
    ).then((lists) => {
      if (!active) return;
      const map: Record<number, EmgSiteMovement> = {};
      for (const list of lists) {
        for (const m of list) {
          map[m.id] = m;
        }
      }
      setMovementDetailsMap(map);
    });
    return () => {
      active = false;
    };
  }, [selectedAccount, canViewMovements]);

  const contractCurrency = selectedAccount?.contracts.find(c => c.id === selectedContractId)?.currency;

  type PayableSourceOption = {
    key: string;
    projectId: number;
    projectName: string;
    currency: string;
    label: string;
    obligation: number;
    paid: number;
    outstanding: number;
    contractorStatementId: number | null;
    siteMovementId: number | null;
    sourceEntityType: string | null;
    sourceEntityId: number | null;
  };

  const SPECIALIZED_SOURCE_LABELS: Record<string, string> = {
    excavation: 'الحفر',
    concrete: 'الخرسانة',
    steel: 'الحديد',
    finishing: 'التشطيبات'
  };

  const payableSources = useMemo<PayableSourceOption[]>(() => {
    if (!selectedAccount) return [];
    const options: PayableSourceOption[] = [];
    const seenStatementIds = new Set<number>();

    for (const src of selectedAccount.accountSources) {
      if (src.outstanding <= 0) continue;
      const projName = projectNameById.get(src.projectId) || `مشروع #${src.projectId}`;
      if (src.statementId != null) {
        seenStatementIds.add(src.statementId);
        options.push({
          key: `statement:${src.statementId}`,
          projectId: src.projectId,
          projectName: projName,
          currency: src.currency,
          label: `كشف #${src.statementId} — ${projName} (متبقي ${formatEmgMoney(src.outstanding, src.currency)})`,
          obligation: src.obligation,
          paid: src.paid,
          outstanding: src.outstanding,
          contractorStatementId: src.statementId,
          siteMovementId: null,
          sourceEntityType: null,
          sourceEntityId: null
        });
      } else if (src.movementId != null) {
        const mv = movementDetailsMap[src.movementId];
        const desc = mv?.description ? ` · ${mv.description}` : '';
        const ref = mv?.reference ? ` [${mv.reference}]` : '';
        options.push({
          key: `movement:${src.movementId}`,
          projectId: src.projectId,
          projectName: projName,
          currency: src.currency,
          label: `حركة موقع #${src.movementId}${ref}${desc} — ${projName} (متبقي ${formatEmgMoney(src.outstanding, src.currency)})`,
          obligation: src.obligation,
          paid: src.paid,
          outstanding: src.outstanding,
          contractorStatementId: null,
          siteMovementId: src.movementId,
          sourceEntityType: null,
          sourceEntityId: null
        });
      } else if (src.sourceType in SPECIALIZED_SOURCE_LABELS) {
        const secLabel = SPECIALIZED_SOURCE_LABELS[src.sourceType];
        options.push({
          key: `source:${src.sourceType}:${src.sourceId}`,
          projectId: src.projectId,
          projectName: projName,
          currency: src.currency,
          label: `${secLabel} #${src.sourceId} — ${projName} (متبقي ${formatEmgMoney(src.outstanding, src.currency)})`,
          obligation: src.obligation,
          paid: src.paid,
          outstanding: src.outstanding,
          contractorStatementId: null,
          siteMovementId: null,
          sourceEntityType: src.sourceType,
          sourceEntityId: src.sourceId
        });
      }
    }

    // Legacy fallback when accountSources is absent in older fixtures
    if (selectedAccount.accountSources.length === 0) {
      for (const stmt of selectedAccount.statements) {
        if (!isFinanciallyEffectiveStatement(stmt.status) || stmt.netAmount <= 0 || seenStatementIds.has(stmt.id)) continue;
        options.push({
          key: `statement:${stmt.id}`,
          projectId: stmt.projectId,
          projectName: stmt.projectName,
          currency: stmt.currency,
          label: `كشف #${stmt.id} — ${stmt.projectName} (متبقي ${formatEmgMoney(stmt.netAmount, stmt.currency)})`,
          obligation: stmt.grossAmount,
          paid: stmt.previousPaymentsAmount,
          outstanding: stmt.netAmount,
          contractorStatementId: stmt.id,
          siteMovementId: null,
          sourceEntityType: null,
          sourceEntityId: null
        });
      }
    }
    return options;
  }, [selectedAccount, projectNameById, movementDetailsMap]);

  const payableProjects = useMemo(() => {
    const map = new Map<number, string>();
    for (const src of payableSources) {
      map.set(src.projectId, src.projectName);
    }
    if (selectedAccount) {
      for (const c of selectedAccount.contracts) {
        if (!map.has(c.projectId)) map.set(c.projectId, c.projectName);
      }
    }
    return Array.from(map.entries()).map(([id, name]) => ({ id, name }));
  }, [payableSources, selectedAccount]);

  const selectedPayableSource = useMemo(
    () => payableSources.find((s) => s.key === paymentSourceKey && (!paymentProjectId || s.projectId === paymentProjectId)) || null,
    [payableSources, paymentSourceKey, paymentProjectId]
  );

  const openPayment = (presetSource?: EmgContractorAccountSource) => {
    const targetOption = presetSource
      ? payableSources.find(
          (s) =>
            (presetSource.statementId != null && s.contractorStatementId === presetSource.statementId) ||
            (presetSource.movementId != null && s.siteMovementId === presetSource.movementId) ||
            (s.sourceEntityType === presetSource.sourceType && s.sourceEntityId === presetSource.sourceId)
        )
      : payableSources[0];
    setPaymentProjectId(targetOption?.projectId ?? payableProjects[0]?.id ?? '');
    setPaymentSourceKey(targetOption?.key ?? '');
    setPaymentAmount('');
    setPaymentSource('مكتب');
    setPaymentDate(getLocalIsoDate());
    setPaymentReference('');
    setPaymentMethod('نقدي');
    setError('');
    setPaymentOpen(true);
  };

  const handlePayment = async () => {
    if (!canPay || paymentLock.current) return;
    const numericAmount = Number(paymentAmount);
    if (!selectedAccount || !selectedPayableSource || !paymentProjectId || !paymentAmount || !Number.isFinite(numericAmount) || numericAmount <= 0) {
      setError('اختر مصدرًا مستحقًا وأدخل مبلغًا موجبًا.');
      return;
    }
    if (numericAmount > selectedPayableSource.outstanding + 0.001) {
      setError(`المبلغ يتجاوز الرصيد المتبقي للمصدر المحدد (${formatEmgMoney(selectedPayableSource.outstanding, selectedPayableSource.currency)}).`);
      return;
    }
    paymentLock.current = true;
    setSaving(true);
    try {
      await createEmgContractorPayment(selectedAccount.contractor.id, {
        projectId: Number(paymentProjectId),
        contractorStatementId: selectedPayableSource.contractorStatementId,
        siteMovementId: selectedPayableSource.siteMovementId,
        ...(selectedPayableSource.sourceEntityType && selectedPayableSource.sourceEntityId
          ? { sourceEntityType: selectedPayableSource.sourceEntityType, sourceEntityId: selectedPayableSource.sourceEntityId }
          : {}),
        amount: numericAmount,
        currency: selectedPayableSource.currency,
        paymentDate,
        paymentMethod,
        reference: paymentReference.trim() || null,
        paymentSource,
        ...(paymentSource === 'مهندس' ? { custody: { payingCustodianId: payingId, financedAmount: 0 } } : {}),
        notes: paymentSource === 'مالك مباشر' ? 'تخليص حساب' : paymentSource === 'مهندس' ? 'دفعة عهدة مهندس للمقاول' : 'دفعة مكتب للمقاول'
      });
      setPaymentOpen(false);
      setMessage(
        paymentSource === 'مالك مباشر'
          ? 'تم تسجيل دفع مباشر من المالك وربطه بحساب المقاول وتحديث الأرصدة.'
          : paymentSource === 'مهندس'
            ? 'تم تسجيل دفعة المقاول من عهدة المهندس وتحديث الأرصدة.'
            : 'تم تسجيل دفعة المقاول من المكتب وتحديث الأرصدة.'
      );
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر تسجيل دفعة المقاول أو تجاوزت الرصيد المتبقي.');
    } finally {
      paymentLock.current = false;
      setSaving(false);
    }
  };

  const openAttachments = async (entityType: 'contractor-payment' | 'contractor-statement', entityId: number, title: string) => {
    setAttachmentsTarget({ entityType, entityId, title });
    setEntityAttachments([]);
    setAttachmentError('');
    setFailedAttachmentFile(null);
    setAttachmentsLoading(true);
    try {
      const list = await getEmgAttachments(entityType, entityId);
      setEntityAttachments(list);
    } catch (err: any) {
      setAttachmentError(err?.response?.data?.message || err?.message || 'تعذر تحميل المرفقات.');
    } finally {
      setAttachmentsLoading(false);
    }
  };

  const uploadEntityAttachment = async (file: File) => {
    if (!attachmentsTarget) return;
    setAttachmentUploading(true);
    setAttachmentError('');
    try {
      await uploadEmgAttachment(attachmentsTarget.entityType, attachmentsTarget.entityId, file);
      setFailedAttachmentFile(null);
      const list = await getEmgAttachments(attachmentsTarget.entityType, attachmentsTarget.entityId);
      setEntityAttachments(list);
      await invalidateEmgFinancialCaches().catch(() => undefined);
    } catch (err: any) {
      setFailedAttachmentFile(file);
      setAttachmentError(err?.response?.data?.message || err?.message || 'تعذر رفع المرفق.');
    } finally {
      setAttachmentUploading(false);
    }
  };

  const openAttachmentPreview = async (file: EmgAttachment) => {
    setAttachmentError('');
    try {
      const url = await getEmgAttachmentPreviewUrl(file.id);
      setPreviewAttachment({ file, url });
    } catch (err: any) {
      setAttachmentError(err?.response?.data?.message || err?.message || 'تعذر معاينة المرفق.');
    }
  };

  const closeAttachmentPreview = () => {
    if (previewAttachment?.url) URL.revokeObjectURL(previewAttachment.url);
    setPreviewAttachment(null);
  };

  const handleAttachmentDownload = async (file: EmgAttachment) => {
    try {
      await downloadEmgAttachment(file.id, file.originalFileName);
    } catch (err: any) {
      setAttachmentError(err?.response?.data?.message || err?.message || 'تعذر تحميل المرفق.');
    }
  };

  const openPaymentCorrection = (payment: EmgContractorPayment) => {
    setEditPayment(payment);
    setEditPaymentAmount(String(payment.amount));
    setEditPaymentDate(payment.paymentDate.slice(0, 10));
    setEditPaymentReference(payment.reference);
    setError('');
  };

  const savePaymentCorrection = async () => {
    if (!editPayment || !canCorrectPayment || !Number.isFinite(Number(editPaymentAmount)) || Number(editPaymentAmount) <= 0) return;
    setSaving(true);
    try {
      await correctEmgTransaction('contractor-payment', editPayment.id, {
        Amount: Number(editPaymentAmount), PaymentDate: editPaymentDate, Reference: editPaymentReference.trim() || null
      }, 'تصحيح دفعة المقاول من حساب المقاول');
      setEditPayment(null);
      setMessage('تم تصحيح دفعة المقاول وتحديث الأرصدة.');
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر تصحيح الدفعة؛ تحقق من الرصيد والمرجع والصلاحية.');
    } finally {
      setSaving(false);
    }
  };

  const cancelPayment = (payment: EmgContractorPayment) => {
    if (!canCancelPayment) return;
    if (payment.status === 'مرحّل' || payment.status === 'معتمد') {
      setResolutionPayment(payment);
      return;
    }
    setPendingCancelPayment(payment);
  };

  const handlePaymentResolutionSuccess = async (result: FinancialResolutionSuccess) => {
    const successText =
      result.resolutionType === 'refund'
        ? 'تم تسجيل استرداد المبلغ وتحديث حساب المقاول والعهدة.'
        : result.resolutionType === 'credit'
          ? 'تم تسجيل المبلغ كرصيد متاح لدى المقاول ويمكن تطبيقه على كشف آخر.'
          : result.resolutionType === 'reversal'
            ? 'تم إلغاء الدفعة المسجلة بالخطأ وإعادة احتساب الأرصدة.'
            : 'تم إعادة تخصيص المبلغ على كشف المقاول المستهدف دون إنشاء دفعة نقدية جديدة.';
    setMessage(successText);
    await invalidateEmgFinancialCaches().catch(() => undefined);
    await load();
  };

  const eligibleReallocationStatements = useMemo(() => {
    if (!resolutionPayment || !selectedAccount) return [];
    return selectedAccount.statements
      .filter((stmt) => {
        if (stmt.status === 'ملغى') return false;
        if (stmt.id === resolutionPayment.contractorStatementId) return false;
        if (stmt.projectId !== resolutionPayment.projectId) return false;
        if (stmt.currency !== resolutionPayment.currency) return false;
        const remaining = Math.max(0, Number(stmt.netAmount ?? 0));
        return remaining > 0;
      })
      .map((stmt) => ({
        id: stmt.id,
        label: `كشف #${stmt.id} — ${stmt.projectName || projectNameById.get(stmt.projectId) || `مشروع #${stmt.projectId}`}`,
        remainingAmount: Math.max(0, Number(stmt.netAmount ?? 0)),
        projectId: stmt.projectId,
        currency: stmt.currency
      }));
  }, [resolutionPayment, selectedAccount, projectNameById]);

  const confirmCancelPayment = async () => {
    const payment = pendingCancelPayment;
    setPendingCancelPayment(null);
    if (!canCancelPayment || !payment) return;
    setSaving(true);
    try {
      await deleteEmgTransaction('contractor-payment', payment.id);
      setMessage('تم تنفيذ الإلغاء المالي المدقق للدفعة وإعادة احتساب الرصيد.');
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر إلغاء الدفعة؛ قد تكون مرتبطة باعتماد أو صلاحية أخرى.');
    } finally {
      setSaving(false);
    }
  };

  const openStatementResolution = (statement: EmgContractorStatement, mode: 'deduction' | 'work' | 'cancel' = 'cancel') => {
    setResolutionStatement(statement); setResolutionMode(mode); setResolutionAmount(String(statement.grossAmount));
    setResolutionRefund('0'); setResolutionCredit(String(Math.max(0, statement.previousPaymentsAmount)));
    setResolutionReason(''); setResolutionUnderlying(mode === 'work'); setResolutionPreview(null); setResolutionTargetId('');
  };

  const loadResolutionPreview = async () => {
    if (!resolutionStatement || !resolutionReason.trim()) return;
    try {
      const values = resolutionMode === 'deduction' ? { DeductionsAmount: Number(resolutionAmount) } : {};
      if (resolutionMode === 'work') {
        const source = resolutionStatement.lines.find(line => line.sourceEntityType === 'site-movement');
        if (!source) throw new Error('لا توجد حركة مصدر قابلة للتصحيح.');
        const preview = await previewEmgTransaction('site-movement', source.sourceEntityId, { TotalAmount: Number(resolutionAmount) });
        setResolutionPreview({ ...preview, sourceEntityId: source.sourceEntityId });
      } else setResolutionPreview(await previewEmgTransaction('contractor-statement', resolutionStatement.id, values));
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر إنشاء المعاينة المالية.');
    }
  };

  const executeStatementResolution = async () => {
    if ((resolutionMode !== 'credit' && !resolutionStatement) || !resolutionPreview || !resolutionReason.trim() || saving) return;
    setSaving(true);
    try {
      if (resolutionMode === 'deduction' && resolutionStatement) {
        await correctEmgTransaction('contractor-statement', resolutionStatement.id, { DeductionsAmount: Number(resolutionAmount) }, resolutionReason.trim(), resolutionPreview.stateVersion);
        setMessage('تم تصحيح خصم الكشف دون تغيير الأعمال المعترف بها.');
      } else if (resolutionMode === 'work') {
        await correctEmgTransaction('site-movement', resolutionPreview.sourceEntityId, { TotalAmount: Number(resolutionAmount) }, resolutionReason.trim(), resolutionPreview.stateVersion);
        setMessage('تم تصحيح العمل المصدر ومزامنة كشف المقاول.');
      } else if (resolutionMode === 'credit') {
        if (!resolutionTargetId) throw new Error('اختر كشف المقاول المستهدف.');
        const source = selectedAccount?.accountSources.find(item => item.sourceType === 'contractor-credit' && item.paid > 0);
        if (!source) throw new Error('لا يوجد رصيد متاح لدى المقاول.');
        await consumeEmgCredit(source.sourceId, Number(resolutionAmount), resolutionReason.trim(), 'contractor-statement', Number(resolutionTargetId));
        setMessage('تم تطبيق الرصيد المتاح لدى المقاول على الكشف المحدد دون إنشاء دفعة نقدية جديدة.');
      } else if (resolutionStatement) {
        const paid = Math.max(0, Number(resolutionStatement.previousPaymentsAmount || 0));
        const refund = Number(resolutionRefund); const credit = Number(resolutionCredit);
        if (!Number.isFinite(refund) || !Number.isFinite(credit) || refund < 0 || credit < 0 || Math.round((refund + credit) * 100) / 100 !== Math.round(paid * 100) / 100) throw new Error('يجب أن يساوي مجموع المبلغ المسترد والرصيد المتبقي لدى المقاول إجمالي المدفوع.');
        const resolutions = [refund > 0 ? { resolutionType: 'refund', amount: refund, currency: resolutionStatement.currency, reason: resolutionReason.trim(), directOwnerRecipient: false } : null, credit > 0 ? { resolutionType: 'credit', amount: credit, currency: resolutionStatement.currency, reason: resolutionReason.trim(), directOwnerRecipient: false } : null].filter(Boolean);
        await cancelEmgContractorStatementWithResolution(resolutionStatement.id, { reason: resolutionReason.trim(), previewStateVersion: resolutionPreview.stateVersion, cancelUnderlyingWork: resolutionUnderlying, resolutions });
        setMessage('تم إلغاء كشف المقاول وتسجيل الحل المالي مع الاحتفاظ بسجل التدقيق.');
      }
      setResolutionStatement(null); setResolutionPreview(null);
      await invalidateEmgFinancialCaches().catch(() => undefined); await load();
    } catch (err: any) { setError(err?.response?.data?.message || err?.message || 'تعذر تنفيذ العملية المالية.'); }
    finally { setSaving(false); }
  };

  const handleAddContract = async () => {
    if (!selectedAccount || !newContractProjectId || !newContractNumber.trim()) return;
    setSaving(true);
    try {
      setError('');
      const created = await createEmgContract(selectedAccount.contractor.id, {
        projectId: Number(newContractProjectId),
        contractNumber: newContractNumber.trim(),
        currency: 'EGP'
      });
      setNewContractNumber('');
      setAddContractOpen(false);
      setMessage(`تم إنشاء العقد رقم ${created.contractNumber} بنجاح.`);
      await load();
      setSelectedContractId(created.id);
    } catch {
      setError('تعذر إنشاء العقد. تحقق من الصلاحيات.');
    } finally {
      setSaving(false);
    }
  };

  const handleAddContractItem = async () => {
    if (!selectedContractId || !newItemDesc.trim() || !newItemUnit.trim() || !newItemQty || !newItemRate) return;
    setSaving(true);
    try {
      setError('');
      await createEmgContractItem(selectedContractId, {
        description: newItemDesc.trim(),
        unit: newItemUnit.trim(),
        approvedQuantity: Number(newItemQty),
        unitRate: Number(newItemRate),
        sourceReference: 'تم إدخاله من شاشة كشوف المقاولين'
      });
      setNewItemDesc('');
      setNewItemUnit('');
      setNewItemQty('');
      setNewItemRate('');
      setContractItems(await getEmgContractItems(selectedContractId));
      setMessage('تمت إضافة بند العمل للعقد بنجاح.');
    } catch {
      setError('تعذر إضافة بند العقد.');
    } finally {
      setSaving(false);
    }
  };

  const openCreateStatement = () => {
    const firstContractId = selectedContractId || selectedAccount?.contracts[0]?.id || 0;
    setStmtContractId(firstContractId);
    setStmtLines([createEmptyDraftLine()]);
    setCreateStmtOpen(true);
  };

  const updateStmtLine = (lineId: string, patch: Partial<DraftLineInput>) => {
    setStmtLines((prev) => prev.map((line) => (line.id === lineId ? { ...line, ...patch } : line)));
  };

  const handleSelectWorkForLine = (lineId: string, key: string) => {
    const picked = eligibleWork.find((item) => `${item.sourceEntityType}:${item.sourceEntityId}` === key);
    if (!picked) {
      updateStmtLine(lineId, { workKey: '' });
      return;
    }
    updateStmtLine(lineId, {
      workKey: key,
      sourceEntityType: picked.sourceEntityType,
      sourceEntityId: picked.sourceEntityId,
      quantity: String(picked.quantity),
      sourceReference: picked.sourceReference || `${picked.sourceEntityType}:${picked.sourceEntityId}`
    });
  };

  const handleCreateStatement = async () => {
    if (!selectedAccount || !stmtContractId) return;
    const contract = selectedAccount.contracts.find((c) => c.id === stmtContractId);
    if (!contract) return;

    const preparedLines = stmtLines
      .filter((line) => line.contractItemId > 0 && line.sourceEntityId > 0 && Number(line.quantity) > 0)
      .map((line) => {
        const item = contractItems.find((ci) => ci.id === line.contractItemId);
        return {
          contractItemId: line.contractItemId,
          sourceEntityType: line.sourceEntityType,
          sourceEntityId: line.sourceEntityId,
          quantity: Number(line.quantity),
          unitRate: item?.unitRate ?? line.unitRate,
          sourceReference: line.sourceReference || `${line.sourceEntityType}:${line.sourceEntityId}`
        };
      });

    if (preparedLines.length === 0) {
      setError('يرجى اختيار بند عقد وسجل عمل وكمية صالحة لسطر واحد على الأقل.');
      return;
    }

    setSaving(true);
    try {
      setError('');
      await createEmgContractorStatement({
        projectId: contract.projectId,
        contractorId: selectedAccount.contractor.id,
        contractId: contract.id,
        periodFrom: new Date(stmtPeriodFrom).toISOString(),
        periodTo: new Date(stmtPeriodTo).toISOString(),
        currency: contract.currency,
        sourceReference: `كشف مقاول · ${preparedLines.length} بنود`,
        lines: preparedLines
      });
      setCreateStmtOpen(false);
      setMessage(`تم ترحيل كشف المقاول بعدد ${preparedLines.length} بند مباشرة بعد التحقق.`);
      await load();
    } catch {
      setError('تعذر إنشاء الكشف. تأكد من عدم تكرار سجل عمل مستخدم وعدم تجاوز الكمية المعتمدة.');
    } finally {
      setSaving(false);
    }
  };

  const downloadStatement = async (id: number) => {
    const blob = await downloadEmgContractorDraft(id);
    const url = URL.createObjectURL(blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = `contractor-statement-${id}.xlsx`;
    link.click();
    window.setTimeout(() => URL.revokeObjectURL(url), 1000);
  };

  const changeStatementStatus = async (statement: EmgContractorStatement, action: string) => {
    if (!canManage) return;
    try {
      await executeEmgWorkflow('contractor-statement', statement.id, action);
      setMessage(`تم تنفيذ «${action}» على كشف المقاول #${statement.id}.`);
      await load();
    } catch {
      setError('تعذر تحديث حالة كشف المقاول. تحقق من الصلاحية أو وجود دفعات تابعة.');
    }
  };

  // ======================== DETAIL VIEW ========================
  if (selectedAccount) {
    const { contractor, contracts: cContracts, statements: cStatements, totalEntitlement, totalPaid, outstandingBalance } = selectedAccount;
    const accountPayments = payments.filter((payment) => payment.contractorId === contractor.id && (!projectFilter || payment.projectId === projectFilter));

    return (
      <Box sx={{ pb: 4 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1.5} sx={{ mb: 2.5 }}>
          <Stack direction="row" spacing={1.5} alignItems="center">
            <Button
              variant="outlined"
              color="inherit"
              size="small"
              startIcon={<IconArrowRight size={17} />}
              onClick={() => {
                setSelectedContractorId(null);
                setDetailTab(0);
              }}
              sx={{ borderRadius: 2, fontWeight: 700 }}
            >
              قائمة المقاولين
            </Button>
            <Box>
              <Typography variant="h2" sx={{ fontWeight: 850 }}>
                {contractor.name}
              </Typography>
              <Typography variant="caption" color="text.secondary">
                {selectedAccount.projectNames.join(' · ') || 'لا توجد عقود مرتبطة بعد'}
                {contractor.phone ? ` · ${contractor.phone}` : ''}
              </Typography>
            </Box>
          </Stack>

          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
            <Button variant="outlined" startIcon={<IconPlus size={16} />} disabled={!canManage} onClick={() => setAddContractOpen(true)} sx={{ borderRadius: 2, fontWeight: 700 }}>
              عقد جديد
            </Button>
            <Button
              variant="contained"
              color="secondary"
              startIcon={<IconFileDescription size={17} />}
              onClick={openCreateStatement}
              disabled={!canPostStatement || cContracts.length === 0}
              sx={{ borderRadius: 2, fontWeight: 700 }}
            >
              إنشاء كشف جديد
            </Button>
           <Button variant="outlined" color="success" onClick={() => openPayment()} disabled={!canPay || payableSources.length === 0} sx={{ borderRadius: 2, fontWeight: 700 }}>
              تسجيل دفعة
            </Button>
          </Stack>
        </Stack>

        {error && (
          <Alert severity="error" onClose={() => setError('')} sx={{ mb: 2, borderRadius: 2 }}>
            {error}
          </Alert>
        )}
        {message && (
          <Alert severity="success" onClose={() => setMessage('')} sx={{ mb: 2, borderRadius: 2 }}>
            {message}
          </Alert>
        )}

        {/* Account Summary KPI Strip */}
        <Grid container spacing={2} sx={{ mb: 2.5 }}>
          <Grid size={{ xs: 12, sm: 4 }}>
            <MainCard sx={{ borderRadius: 3 }}>
              <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                إجمالي المستحق (الأعمال)
              </Typography>
              <Typography variant="h3" sx={{ fontWeight: 900, mt: 0.5, fontVariantNumeric: 'tabular-nums' }}>
                {formatEmgMoney(totalEntitlement)}
              </Typography>
            </MainCard>
          </Grid>
          <Grid size={{ xs: 12, sm: 4 }}>
            <MainCard sx={{ borderRadius: 3 }}>
              <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                إجمالي المدفوع
              </Typography>
              <Typography variant="h3" color="success.main" sx={{ fontWeight: 900, mt: 0.5, fontVariantNumeric: 'tabular-nums' }}>
                {formatEmgMoney(totalPaid)}
              </Typography>
            </MainCard>
          </Grid>
          <Grid size={{ xs: 12, sm: 4 }}>
            <MainCard sx={{ borderRadius: 3 }}>
              <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                الرصيد المتبقي
              </Typography>
              <Typography variant="h3" color={outstandingBalance > 0 ? 'error.main' : 'primary.main'} sx={{ fontWeight: 900, mt: 0.5, fontVariantNumeric: 'tabular-nums' }}>
                {formatEmgMoney(outstandingBalance)}
              </Typography>
            </MainCard>
          </Grid>
        </Grid>

        {/* 4 Clean Tabs */}
        <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden' }}>
          <Tabs
            value={detailTab}
            onChange={(_, v) => setDetailTab(v)}
            variant="scrollable"
            scrollButtons="auto"
            sx={{ borderBottom: 1, borderColor: 'divider', px: 1.5 }}
          >
            <Tab label="نظرة عامة على الحساب" sx={{ fontWeight: 700 }} />
            <Tab label={`الكشوف (${cStatements.length})`} sx={{ fontWeight: 700 }} />
            <Tab label={`العقود وبنود الأعمال (${cContracts.length})`} sx={{ fontWeight: 700 }} />
            <Tab label="المدفوعات" sx={{ fontWeight: 700 }} />
          </Tabs>

          <Box sx={{ p: { xs: 2, sm: 2.5 } }}>
            {/* TAB 0: Account Overview */}
            {detailTab === 0 && (
              <Stack spacing={2}>
                <Grid container spacing={2}>
                  <Grid size={{ xs: 12, md: 6 }}>
                    <Card variant="outlined" sx={{ borderRadius: 2.5 }}>
                      <CardContent>
                        <Typography variant="h4" sx={{ fontWeight: 800, mb: 1.5 }}>
                          بيانات الحساب
                        </Typography>
                        <Stack spacing={1}>
                          <Stack direction="row" justifyContent="space-between">
                            <Typography color="text.secondary">المقاول</Typography>
                            <Typography fontWeight={700}>{contractor.name}</Typography>
                          </Stack>
                          <Stack direction="row" justifyContent="space-between">
                            <Typography color="text.secondary">الهاتف</Typography>
                            <Typography fontWeight={600}>{contractor.phone || '—'}</Typography>
                          </Stack>
                          <Stack direction="row" justifyContent="space-between">
                            <Typography color="text.secondary">عدد العقود</Typography>
                            <Typography fontWeight={700}>{cContracts.length}</Typography>
                          </Stack>
                          <Stack direction="row" justifyContent="space-between">
                            <Typography color="text.secondary">عدد الكشوف المسجلة</Typography>
                            <Typography fontWeight={700}>{cStatements.length}</Typography>
                          </Stack>
                        </Stack>
                      </CardContent>
                    </Card>
                  </Grid>
                  <Grid size={{ xs: 12, md: 6 }}>
                    <Card variant="outlined" sx={{ borderRadius: 2.5 }}>
                      <CardContent>
                        <Typography variant="h4" sx={{ fontWeight: 800, mb: 1.5 }}>
                          المشروعات المرتبطة
                        </Typography>
                        {selectedAccount.projectNames.length === 0 ? (
                          <Typography color="text.secondary">لا توجد مشروعات مرتبطة بعد. ابدأ بإنشاء عقد أو تسجيل حركة للمقاول.</Typography>
                        ) : (
                          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                            {selectedAccount.projectNames.map((name) => (
                              <Chip key={name} icon={<IconBuilding size={15} />} label={name} variant="outlined" sx={{ fontWeight: 700 }} />
                            ))}
                          </Stack>
                        )}
                      </CardContent>
                    </Card>
                  </Grid>
                </Grid>

                {selectedAccount.accountSources.length > 0 && (
                  <Card variant="outlined" sx={{ borderRadius: 2.5 }}>
                    <CardContent>
                      <Typography variant="h4" sx={{ fontWeight: 800, mb: 1.5 }}>
                        المصادر التشغيلية المستحقة (حركات الموقع المباشرة والكشوف)
                      </Typography>
                      <TableContainer sx={{ overflowX: 'auto' }}>
                        <Table size="small">
                          <TableHead>
                            <TableRow>
                              <TableCell sx={{ fontWeight: 800 }}>المصدر والوصف</TableCell>
                              <TableCell sx={{ fontWeight: 800 }}>المشروع</TableCell>
                              <TableCell sx={{ fontWeight: 800 }}>العملة</TableCell>
                              <TableCell align="right" sx={{ fontWeight: 800 }}>المستحق</TableCell>
                              <TableCell align="right" sx={{ fontWeight: 800 }}>المدفوع</TableCell>
                              <TableCell align="right" sx={{ fontWeight: 800 }}>المتبقي</TableCell>
                              <TableCell align="center" sx={{ fontWeight: 800 }}>الإجراء</TableCell>
                            </TableRow>
                          </TableHead>
                          <TableBody>
                            {selectedAccount.accountSources.map((src) => {
                              const mv = src.movementId != null ? movementDetailsMap[src.movementId] : undefined;
                              const projName = projectNameById.get(src.projectId) || `مشروع #${src.projectId}`;
                              return (
                                <TableRow key={`${src.sourceType}-${src.sourceId}`} hover>
                                  <TableCell>
                                    <Typography variant="body2" sx={{ fontWeight: 700 }}>
                                      {src.statementId != null
                                        ? `كشف مقاول #${src.statementId}`
                                        : src.sourceType in SPECIALIZED_SOURCE_LABELS
                                          ? `${SPECIALIZED_SOURCE_LABELS[src.sourceType]} #${src.sourceId}`
                                          : mv?.description || `حركة موقع مباشرة #${src.movementId ?? src.sourceId}`}
                                    </Typography>
                                    <Typography variant="caption" color="text.secondary">
                                      {src.statementId != null
                                        ? 'كشف مستخلص'
                                        : src.sourceType in SPECIALIZED_SOURCE_LABELS
                                          ? `التزام تخصصي (${SPECIALIZED_SOURCE_LABELS[src.sourceType]})`
                                          : `حركة موقع #${src.movementId ?? src.sourceId}${mv?.reference ? ` · مرجع: ${mv.reference}` : ''}`}
                                    </Typography>
                                  </TableCell>
                                  <TableCell>{projName}</TableCell>
                                  <TableCell>{src.currency}</TableCell>
                                  <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 700 }}>
                                    {formatEmgMoney(src.obligation, src.currency)}
                                  </TableCell>
                                  <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', color: 'success.main', fontWeight: 700 }}>
                                    {formatEmgMoney(src.paid, src.currency)}
                                  </TableCell>
                                  <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', color: src.outstanding > 0 ? 'error.main' : 'text.secondary', fontWeight: 800 }}>
                                    {formatEmgMoney(src.outstanding, src.currency)}
                                  </TableCell>
                                  <TableCell align="center">
                                    {src.sourceType === 'contractor-credit' && src.paid > 0 && canCorrectPayment ? (
                                      <Button size="small" variant="outlined" color="warning" onClick={() => { setResolutionStatement(null); setResolutionMode('credit'); setResolutionAmount(String(src.paid)); setResolutionReason(''); setResolutionPreview({ stateVersion: 'credit' }); setResolutionTargetId(cStatements.find(stmt => stmt.status !== 'ملغى')?.id || ''); }} sx={{ borderRadius: 2, fontWeight: 700 }}>
                                        تطبيق الرصيد المتاح
                                      </Button>
                                    ) : src.outstanding > 0 && canPay ? (
                                      <Button size="small" variant="outlined" color="success" onClick={() => openPayment(src)} sx={{ borderRadius: 2, fontWeight: 700 }}>
                                        سداد
                                      </Button>
                                    ) : (
                                      <Chip size="small" label="مسدد" color="success" variant="outlined" />
                                    )}
                                  </TableCell>
                                </TableRow>
                              );
                            })}
                          </TableBody>
                        </Table>
                      </TableContainer>
                    </CardContent>
                  </Card>
                )}
              </Stack>
            )}

            {detailTab === 0 && <HistoricalAccountDetails type="contractors" id={contractor.id} projectId={projectFilter || undefined} kind="works" />}

            {/* TAB 1: Statements */}
            {detailTab === 1 && (
              <Stack spacing={1.5}>
                {cStatements.length === 0 ? (
                  <Typography color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
                    لا توجد كشوف مسجلة لهذا المقاول بعد.
                  </Typography>
                ) : (
                  cStatements.map((stmt) => (
                    <Card key={stmt.id} variant="outlined" sx={{ borderRadius: 2.5 }}>
                      <CardContent sx={{ p: 2, '&:last-child': { pb: 2 } }}>
                        <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1.5}>
                          <Box>
                            <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                              <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
                                كشف #{stmt.id} · {stmt.projectName}
                              </Typography>
                              <Chip size="small" label={`عقد ${stmt.contractNumber}`} variant="outlined" sx={{ fontWeight: 700 }} />
                              <Chip size="small" label={`${stmt.lines.length} بنود`} color="primary" variant="outlined" />
                              <Chip size="small" label={stmt.status} color={isFinanciallyEffectiveStatement(stmt.status) ? 'success' : stmt.status === 'مرفوض' || stmt.status === 'ملغى' ? 'default' : 'warning'} variant="outlined" />
                            </Stack>
                            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5 }}>
                              الإجمالي: <b>{formatEmgMoney(stmt.grossAmount, stmt.currency)}</b> · مدفوع سابق: <b>{formatEmgMoney(stmt.previousPaymentsAmount, stmt.currency)}</b> · صافي:{' '}
                              <b>{formatEmgMoney(stmt.netAmount, stmt.currency)}</b>
                            </Typography>
                          </Box>
                          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                            {stmt.status === 'مسودة' && <Button size="small" variant="outlined" disabled={!canManage || saving} onClick={() => void changeStatementStatus(stmt, 'إرسال')} sx={{ borderRadius: 2, fontWeight: 700 }}>إرسال للمراجعة</Button>}
                            {stmt.status === 'للمراجعة' && <Button size="small" variant="outlined" disabled={!canManage || saving} onClick={() => void changeStatementStatus(stmt, 'اعتماد')} sx={{ borderRadius: 2, fontWeight: 700 }}>اعتماد</Button>}
                            {stmt.status === 'معتمد' && <Button size="small" variant="outlined" color="success" disabled={!canManage || saving} onClick={() => void changeStatementStatus(stmt, 'ترحيل')} sx={{ borderRadius: 2, fontWeight: 700 }}>ترحيل</Button>}
                            {isFinanciallyEffectiveStatement(stmt.status) && canCorrectPayment && <Button size="small" variant="outlined" disabled={saving} onClick={() => openStatementResolution(stmt, 'deduction')} sx={{ borderRadius: 2, fontWeight: 700 }}>تصحيح الخصم</Button>}
                            {isFinanciallyEffectiveStatement(stmt.status) && canCorrectPayment && stmt.lines.some(line => line.sourceEntityType === 'site-movement') && <Button size="small" variant="outlined" disabled={saving} onClick={() => openStatementResolution(stmt, 'work')} sx={{ borderRadius: 2, fontWeight: 700 }}>تصحيح العمل المصدر</Button>}
                            {isFinanciallyEffectiveStatement(stmt.status) && stmt.previousPaymentsAmount > 0 && <Button size="small" variant="outlined" color="error" disabled={!canCancelPayment || saving} onClick={() => openStatementResolution(stmt, 'cancel')} sx={{ borderRadius: 2, fontWeight: 700 }}>إلغاء بحل مالي</Button>}
                            {['مسودة', 'للمراجعة', 'معتمد'].includes(stmt.status) && <Button size="small" variant="text" color="error" disabled={!canManage || saving} onClick={() => void changeStatementStatus(stmt, 'إلغاء')} sx={{ borderRadius: 2, fontWeight: 700 }}>إلغاء</Button>}
                            <Button size="small" variant="outlined" startIcon={<IconPaperclip size={16} />} onClick={() => void openAttachments('contractor-statement', stmt.id, `مرفقات كشف المقاول #${stmt.id}`)} sx={{ borderRadius: 2, fontWeight: 700 }}>
                              المرفقات
                            </Button>
                            <Button size="small" variant="outlined" startIcon={<IconDownload size={16} />} disabled={!canExport} onClick={() => void downloadStatement(stmt.id).catch(() => setError('تعذر تصدير الكشف.'))} sx={{ borderRadius: 2, fontWeight: 700 }}>
                              تصدير Excel
                            </Button>
                          </Stack>
                        </Stack>
                      </CardContent>
                    </Card>
                  ))
                )}
              </Stack>
            )}

            {/* TAB 2: Contracts & Work Items */}
            {detailTab === 2 && (
              <Stack spacing={2.25}>
                {cContracts.length === 0 ? (
                  <Alert severity="info">لا توجد عقود لهذا المقاول بعد. اضغط «عقد جديد» للبدء.</Alert>
                ) : (
                  <>
                    <FormControl size="small" sx={{ maxWidth: 360 }}>
                      <InputLabel>العقد المحدد</InputLabel>
                      <Select value={selectedContractId || ''} label="العقد المحدد" onChange={(e) => setSelectedContractId(Number(e.target.value))}>
                        {cContracts.map((c) => (
                          <MenuItem key={c.id} value={c.id}>
                            {c.contractNumber} · {c.projectName}
                          </MenuItem>
                        ))}
                      </Select>
                    </FormControl>

                    <Card variant="outlined" sx={{ borderRadius: 2.5 }}>
                      <CardContent>
                        <Typography variant="subtitle1" sx={{ fontWeight: 800, mb: 1.5 }}>
                          إضافة بند عمل جديد للعقد
                        </Typography>
                        <Grid container spacing={1.25} alignItems="center">
                          <Grid size={{ xs: 12, sm: 4 }}>
                            <TextField fullWidth size="small" label="وصف البند" value={newItemDesc} onChange={(e) => setNewItemDesc(e.target.value)} />
                          </Grid>
                          <Grid size={{ xs: 4, sm: 2 }}>
                            <TextField fullWidth size="small" label="الوحدة" value={newItemUnit} onChange={(e) => setNewItemUnit(e.target.value)} />
                          </Grid>
                          <Grid size={{ xs: 4, sm: 2 }}>
                            <TextField fullWidth size="small" type="number" inputProps={{ step: 'any' }} label="الكمية" value={newItemQty} onChange={(e) => setNewItemQty(e.target.value)} />
                          </Grid>
                          <Grid size={{ xs: 4, sm: 2 }}>
                            <TextField fullWidth size="small" type="number" inputProps={{ step: 'any' }} label={contractCurrency ? `السعر (${contractCurrency})` : 'السعر'} value={newItemRate} onChange={(e) => setNewItemRate(e.target.value)} />
                          </Grid>
                          <Grid size={{ xs: 12, sm: 2 }}>
                            <Button
                              fullWidth
                              variant="contained"
                              disabled={!canManage || saving || !newItemDesc || !newItemUnit || !newItemQty || !newItemRate}
                              onClick={() => void handleAddContractItem()}
                              sx={{ minHeight: 40, fontWeight: 700 }}
                            >
                              إضافة
                            </Button>
                          </Grid>
                        </Grid>
                      </CardContent>
                    </Card>

                    <TableContainer sx={{ overflowX: 'auto' }}>
                      <Table size="small">
                        <TableHead>
                          <TableRow>
                            <TableCell sx={{ fontWeight: 800 }}>البند</TableCell>
                            <TableCell sx={{ fontWeight: 800 }}>الكمية المعتمدة</TableCell>
                            <TableCell sx={{ fontWeight: 800 }}>المستخدم</TableCell>
                            <TableCell sx={{ fontWeight: 800 }}>المتبقي</TableCell>
                            <TableCell align="right" sx={{ fontWeight: 800 }}>
                              سعر الوحدة
                            </TableCell>
                          </TableRow>
                        </TableHead>
                        <TableBody>
                          {contractItems.length === 0 ? (
                            <TableRow>
                              <TableCell colSpan={5} align="center" sx={{ py: 3 }}>
                                لا توجد بنود مضافة لهذا العقد.
                              </TableCell>
                            </TableRow>
                          ) : (
                            contractItems.map((item) => (
                              <TableRow key={item.id} hover>
                                <TableCell sx={{ fontWeight: 700 }}>{item.description}</TableCell>
                                <TableCell>
                                  {item.approvedQuantity} {item.unit}
                                </TableCell>
                                <TableCell>{item.usedQuantity}</TableCell>
                                <TableCell sx={{ fontWeight: 700, color: item.remainingQuantity > 0 ? 'success.main' : 'text.secondary' }}>
                                  {item.remainingQuantity} {item.unit}
                                </TableCell>
                                <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                  {formatEmgMoney(item.unitRate, contractCurrency ?? '')}
                                </TableCell>
                              </TableRow>
                            ))
                          )}
                        </TableBody>
                      </Table>
                    </TableContainer>
                  </>
                )}
              </Stack>
            )}

            {/* TAB 3: Payments */}
            {detailTab === 3 && (
              <Stack spacing={1.5}>
                <HistoricalAccountDetails type="contractors" id={contractor.id} projectId={projectFilter || undefined} kind="settlements" />
                {accountPayments.length === 0 ? (
                  <Typography color="text.secondary" sx={{ py: 3, textAlign: 'center' }}>
                    لا توجد دفعات مسجلة لهذا المقاول حتى الآن.
                  </Typography>
                ) : (
                  <TableContainer sx={{ overflowX: 'auto' }}>
                    <Table size="small">
                      <TableHead>
                        <TableRow>
                          <TableCell sx={{ fontWeight: 800 }}>المشروع</TableCell>
                          <TableCell sx={{ fontWeight: 800 }}>المصدر المالي</TableCell>
                          <TableCell sx={{ fontWeight: 800 }}>التاريخ والمرجع</TableCell>
                          <TableCell sx={{ fontWeight: 800 }}>مصدر الدفع</TableCell>
                          <TableCell align="right" sx={{ fontWeight: 800 }}>
                            المبلغ
                          </TableCell>
                          <TableCell align="center" sx={{ fontWeight: 800 }}>الإجراء</TableCell>
                        </TableRow>
                      </TableHead>
                      <TableBody>
                        {accountPayments.map((payment) => (
                          <TableRow key={payment.id} hover>
                            <TableCell>{payment.projectName}</TableCell>
                            <TableCell>
                              <Typography variant="body2" fontWeight={700}>
                                {payment.contractorStatementId
                                  ? `كشف #${payment.contractorStatementId}`
                                  : payment.siteMovementId
                                    ? `حركة موقع #${payment.siteMovementId}`
                                    : payment.sourceEntityType && payment.sourceEntityId
                                      ? `${SPECIALIZED_SOURCE_LABELS[payment.sourceEntityType] || payment.sourceEntityType} #${payment.sourceEntityId}`
                                      : 'غير مرتبط'}
                              </Typography>
                            </TableCell>
                            <TableCell>
                              <Typography variant="body2">{payment.paymentDate.slice(0, 10)}</Typography>
                              <Typography variant="caption" color="text.secondary">{payment.reference || 'بدون مرجع'}</Typography>
                            </TableCell>
                            <TableCell>
                              <Chip size="small" label={payment.paymentSource} color={payment.paymentSource === 'مالك مباشر' ? 'secondary' : 'primary'} variant="outlined" />
                              {payment.status === 'ملغى' && <Chip size="small" label="ملغاة" color="error" variant="outlined" sx={{ ml: 0.5 }} />}
                            </TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 700 }}>
                              {formatEmgMoney(payment.amount, payment.currency)}
                            </TableCell>
                            <TableCell align="center">
                              <Stack direction="row" spacing={0.5} justifyContent="center" alignItems="center">
                                <IconButton size="small" aria-label="مرفقات الدفعة" onClick={() => void openAttachments('contractor-payment', payment.id, `مرفقات دفعة المقاول #${payment.id}`)}>
                                  <IconPaperclip size={16} />
                                </IconButton>
                                {payment.status !== 'ملغى' && canCorrectPayment && <IconButton size="small" aria-label="تصحيح الدفعة" onClick={() => openPaymentCorrection(payment)}><IconEdit size={16} /></IconButton>}
                                {payment.status !== 'ملغى' && canCancelPayment && (
                                  <Button
                                    size="small"
                                    color={payment.status === 'مرحّل' || payment.status === 'معتمد' ? 'warning' : 'error'}
                                    onClick={() => cancelPayment(payment)}
                                  >
                                    {payment.status === 'مرحّل' || payment.status === 'معتمد' ? 'معالجة الدفعة' : 'إلغاء'}
                                  </Button>
                                )}
                              </Stack>
                            </TableCell>
                          </TableRow>
                        ))}
                      </TableBody>
                    </Table>
                  </TableContainer>
                )}
              </Stack>
            )}
          </Box>
        </MainCard>

      <Dialog open={paymentOpen} onClose={() => !paymentLock.current && setPaymentOpen(false)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>تسجيل دفعة مقاول</DialogTitle>
        <DialogContent dividers>
          {error && <Alert severity="error" sx={{ mb: 1.5 }}>{error}</Alert>}
          <Stack spacing={2} sx={{ pt: 1 }}>
            <FormControl fullWidth size="small">
              <InputLabel>المشروع</InputLabel>
              <Select
                value={paymentProjectId}
                label="المشروع"
                onChange={(e) => {
                  const nextProj = Number(e.target.value);
                  setPaymentProjectId(nextProj);
                  const firstInProj = payableSources.find((s) => s.projectId === nextProj);
                  setPaymentSourceKey(firstInProj?.key ?? '');
                  setPaymentAmount('');
                }}
              >
                {payableProjects.map((proj) => (
                  <MenuItem key={proj.id} value={proj.id}>{proj.name}</MenuItem>
                ))}
              </Select>
            </FormControl>
            <FormControl fullWidth size="small">
              <InputLabel>المصدر المستحق (كشف أو حركة موقع)</InputLabel>
              <Select
                value={paymentSourceKey}
                label="المصدر المستحق (كشف أو حركة موقع)"
                onChange={(e) => {
                  setPaymentSourceKey(String(e.target.value));
                  setPaymentAmount('');
                }}
              >
                <MenuItem value="">اختر الكشف أو حركة الموقع</MenuItem>
                {payableSources
                  .filter((src) => !paymentProjectId || src.projectId === paymentProjectId)
                  .map((src) => (
                    <MenuItem key={src.key} value={src.key}>{src.label}</MenuItem>
                  ))}
              </Select>
            </FormControl>
            <FormControl fullWidth size="small">
              <InputLabel>مصدر الدفع</InputLabel>
              <Select value={paymentSource} label="مصدر الدفع" onChange={(e) => setPaymentSource(e.target.value as 'مكتب' | 'مالك مباشر' | 'مهندس')}>
                <MenuItem value="مكتب">المكتب</MenuItem>
                <MenuItem value="مالك مباشر">المالك مباشرة</MenuItem>
                <MenuItem value="مهندس">عهدة مهندس</MenuItem>
              </Select>
            </FormControl>
            {paymentSource === 'مهندس' && <PayingCustodian projectId={Number(paymentProjectId)} value={payingId} change={setPayingId} />}
            <TextField
              fullWidth
              required
              size="small"
              type="number"
              label={selectedPayableSource ? `المبلغ (${selectedPayableSource.currency})` : 'المبلغ'}
              helperText={selectedPayableSource ? `الحد الأقصى المتبقي: ${formatEmgMoney(selectedPayableSource.outstanding, selectedPayableSource.currency)}` : undefined}
              value={paymentAmount}
              onChange={(e) => setPaymentAmount(e.target.value)}
              inputProps={{ min: 0, step: 0.01 }}
            />
            <TextField fullWidth size="small" type="date" label="تاريخ الدفع" value={paymentDate} onChange={(e) => setPaymentDate(e.target.value)} InputLabelProps={{ shrink: true }} />
            <TextField fullWidth size="small" label="المرجع" value={paymentReference} onChange={(e) => setPaymentReference(e.target.value)} />
            <TextField fullWidth size="small" label="طريقة الدفع" value={paymentMethod} onChange={(e) => setPaymentMethod(e.target.value)} />
            <Alert severity="info">
              {paymentSource === 'مالك مباشر'
                ? 'الدفع المباشر من المالك يُحتسب كتمويل مالك ولا يخصم من النقدية المكتبية.'
                : paymentSource === 'مهندس'
                  ? 'الدفع من عهدة المهندس يخصم من رصيد عهدة المهندس ولا يزيد تمويل المالك.'
                  : 'الدفع من المكتب يخصم من النقدية المكتبية ولا يزيد تمويل المالك.'}
            </Alert>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button disabled={saving} onClick={() => setPaymentOpen(false)}>إلغاء</Button>
          <Button variant="contained" color="success" disabled={saving || !paymentProjectId || !selectedPayableSource || !paymentAmount} onClick={() => void handlePayment()}>حفظ الدفع</Button>
        </DialogActions>
      </Dialog>

      <Dialog open={Boolean(attachmentsTarget)} onClose={() => !attachmentUploading && setAttachmentsTarget(null)} fullWidth maxWidth="sm" fullScreen={downSM}>
        <DialogTitle>{attachmentsTarget?.title || 'المرفقات'}</DialogTitle>
        <DialogContent dividers>
          <Stack spacing={1.5}>
            {attachmentError && (
              <Alert
                severity="error"
                action={
                  failedAttachmentFile ? (
                    <Button color="inherit" size="small" disabled={attachmentUploading} onClick={() => void uploadEntityAttachment(failedAttachmentFile)}>
                      إعادة المحاولة
                    </Button>
                  ) : undefined
                }
              >
                {attachmentError}
              </Alert>
            )}
            <Box>
              <Button component="label" variant="contained" size="small" disabled={attachmentUploading}>
                {attachmentUploading ? 'جاري الرفع...' : 'إضافة مرفق'}
                <input
                  hidden
                  type="file"
                  accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx"
                  onChange={(e) => {
                    const file = e.target.files?.[0];
                    if (file) void uploadEntityAttachment(file);
                    e.target.value = '';
                  }}
                />
              </Button>
            </Box>
            {attachmentsLoading ? (
              <Skeleton variant="rounded" height={60} />
            ) : entityAttachments.length === 0 ? (
              <Typography color="text.secondary">لا توجد مرفقات مسجلة حتى الآن.</Typography>
            ) : (
              entityAttachments.map((file) => (
                <Card key={file.id} variant="outlined">
                  <CardContent sx={{ py: 1.25, '&:last-child': { pb: 1.25 } }}>
                    <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1}>
                      <Box minWidth={0}>
                        <Typography variant="body2" fontWeight={700} noWrap>{file.originalFileName}</Typography>
                        <Typography variant="caption" color="text.secondary">
                          {Math.ceil(file.sizeInBytes / 1024)} ك.ب · {new Date(file.uploadedAtUtc).toLocaleString('ar-EG-u-nu-latn')}
                        </Typography>
                      </Box>
                      <Stack direction="row" spacing={0.5}>
                        <Button size="small" variant="outlined" startIcon={<IconEye size={14} />} onClick={() => void openAttachmentPreview(file)}>عرض</Button>
                        <Button size="small" startIcon={<IconDownload size={14} />} onClick={() => void handleAttachmentDownload(file)}>تحميل</Button>
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              ))
            )}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAttachmentsTarget(null)}>إغلاق</Button>
        </DialogActions>
      </Dialog>

      <Dialog open={Boolean(previewAttachment)} onClose={closeAttachmentPreview} fullWidth maxWidth="md">
        <DialogTitle>{previewAttachment?.file.originalFileName}</DialogTitle>
        <DialogContent dividers sx={{ display: 'grid', placeItems: 'center', minHeight: 360 }}>
          {previewAttachment && (previewAttachment.file.contentType?.startsWith('image/') || /\.(png|jpe?g|webp)$/i.test(previewAttachment.file.originalFileName)) ? (
            <Box component="img" src={previewAttachment.url} alt={previewAttachment.file.originalFileName} sx={{ maxWidth: '100%', maxHeight: '70vh', objectFit: 'contain' }} />
          ) : previewAttachment && (previewAttachment.file.contentType === 'application/pdf' || previewAttachment.file.originalFileName.toLowerCase().endsWith('.pdf')) ? (
            <Box component="iframe" src={previewAttachment.url} title={previewAttachment.file.originalFileName} sx={{ width: '100%', height: '70vh', border: 0 }} />
          ) : (
            <Button variant="contained" startIcon={<IconDownload size={16} />} onClick={() => previewAttachment && void handleAttachmentDownload(previewAttachment.file)}>
              تحميل الملف
            </Button>
          )}
        </DialogContent>
        <DialogActions>
          <Button onClick={closeAttachmentPreview}>إغلاق</Button>
        </DialogActions>
      </Dialog>

      <Dialog open={Boolean(resolutionStatement) || (resolutionMode === 'credit' && Boolean(resolutionPreview))} onClose={() => !saving && (setResolutionStatement(null), setResolutionPreview(null))} fullWidth maxWidth="sm" fullScreen={downSM}>
        <DialogTitle>المعالجة المالية لكشف المقاول</DialogTitle>
        <DialogContent dividers>
          <Stack spacing={1.5} sx={{ pt: 1 }}>
            <Alert severity="info">
              {resolutionMode === 'deduction' ? 'خصم الكشف يغيّر صافي الالتزام فقط ولا يخفض قيمة الأعمال المعترف بها.' : resolutionMode === 'work' ? 'هذا التصحيح يغيّر العمل المصدر ويزامن سطور الكشف تلقائيًا.' : resolutionMode === 'credit' ? 'سيُخصم المبلغ من الرصيد المتاح لدى المقاول ويُطبّق على الكشف المحدد دون إنشاء دفعة نقدية جديدة.' : 'اختر هل الإلغاء إداري للكشف فقط أم يشمل الالتزام والعمل المصدر.'}
            </Alert>
            {resolutionMode === 'deduction' || resolutionMode === 'work' ? <TextField fullWidth required type="number" label={resolutionMode === 'deduction' ? 'قيمة الخصم' : 'قيمة العمل المصدر'} value={resolutionAmount} onChange={(e) => { setResolutionAmount(e.target.value); setResolutionPreview(null); }} inputProps={{ min: 0, step: 0.01 }} /> : null}
            {resolutionMode === 'cancel' ? <>
              <TextField fullWidth required type="number" label="المبلغ المعاد فعليًا إلى المكتب" value={resolutionRefund} onChange={(e) => { setResolutionRefund(e.target.value); setResolutionPreview(null); }} inputProps={{ min: 0, step: 0.01 }} />
              <TextField fullWidth required type="number" label="رصيد المقاول المحتفظ به" value={resolutionCredit} onChange={(e) => { setResolutionCredit(e.target.value); setResolutionPreview(null); }} inputProps={{ min: 0, step: 0.01 }} />
              <FormControl fullWidth size="small"><InputLabel>نطاق الإلغاء</InputLabel><Select value={resolutionUnderlying ? 'underlying' : 'statement'} label="نطاق الإلغاء" onChange={(e) => setResolutionUnderlying(e.target.value === 'underlying')}><MenuItem value="statement">إلغاء الكشف فقط</MenuItem><MenuItem value="underlying">إلغاء الكشف والعمل المصدر</MenuItem></Select></FormControl>
            </> : null}
            {resolutionMode === 'credit' ? <FormControl fullWidth size="small"><InputLabel>الكشف المستهدف</InputLabel><Select value={resolutionTargetId} label="الكشف المستهدف" onChange={(e) => setResolutionTargetId(Number(e.target.value))}>{(selectedAccount?.statements || []).filter(stmt => stmt.status !== 'ملغى').map(stmt => <MenuItem key={stmt.id} value={stmt.id}>كشف #{stmt.id} · {formatEmgMoney(stmt.netAmount, stmt.currency)}</MenuItem>)}</Select></FormControl> : null}
            {resolutionMode === 'credit' ? <TextField fullWidth required type="number" label="المبلغ المستخدم من الرصيد" value={resolutionAmount} onChange={(e) => setResolutionAmount(e.target.value)} inputProps={{ min: 0, step: 0.01 }} /> : null}
            <TextField fullWidth required multiline minRows={2} label="سبب العملية (إجباري)" value={resolutionReason} onChange={(e) => { setResolutionReason(e.target.value); if (resolutionMode !== 'credit') setResolutionPreview(null); }} />
            {resolutionPreview && resolutionMode !== 'credit' && <Alert severity={resolutionPreview.requiresResolution ? 'warning' : 'success'}>المعاينة: القيمة المقترحة {formatEmgMoney(resolutionPreview.proposedAmount, resolutionStatement?.currency || 'EGP')} · المدفوع {formatEmgMoney(resolutionPreview.existingPayments, resolutionStatement?.currency || 'EGP')} · المتبقي {formatEmgMoney(resolutionPreview.remainingLiability, resolutionStatement?.currency || 'EGP')}</Alert>}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => { setResolutionStatement(null); setResolutionPreview(null); }} disabled={saving}>إلغاء</Button>
          {resolutionMode !== 'credit' && <Button variant="outlined" onClick={() => void loadResolutionPreview()} disabled={saving || !resolutionReason.trim()}>معاينة مالية</Button>}
          <Button variant="contained" onClick={() => void executeStatementResolution()} disabled={saving || !resolutionReason.trim() || !resolutionPreview}>تنفيذ</Button>
        </DialogActions>
      </Dialog>

      {resolutionPayment && (
        <FinancialResolutionDialog
          open={Boolean(resolutionPayment)}
          onClose={() => setResolutionPayment(null)}
          entityType="contractor-payment"
          entityId={resolutionPayment.id}
          projectId={resolutionPayment.projectId}
          paymentAmount={resolutionPayment.amount}
          currency={resolutionPayment.currency || 'EGP'}
          partyLabel="المقاول"
          targetEntityType="contractor-statement"
          targetEntityLabel="كشف المقاول"
          eligibleTargets={eligibleReallocationStatements}
          onSuccess={handlePaymentResolutionSuccess}
        />
      )}

      <ConfirmDialog
        open={Boolean(pendingCancelPayment)}
        title="تأكيد إلغاء دفعة المقاول"
        message="سيتم تنفيذ إلغاء مالي مدقق لهذه الدفعة وإعادة احتساب رصيد المقاول والمشروع مع الاحتفاظ بالمرفقات وسجل التدقيق. هل تريد المتابعة؟"
        onCancel={() => setPendingCancelPayment(null)}
        onConfirm={() => void confirmCancelPayment()}
      />

      <Dialog open={!!editPayment} onClose={() => !saving && setEditPayment(null)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>تصحيح دفعة المقاول</DialogTitle>
        <DialogContent dividers>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField fullWidth required size="small" type="number" label="المبلغ" value={editPaymentAmount} onChange={(e) => setEditPaymentAmount(e.target.value)} inputProps={{ min: 0, step: 0.01 }} />
            <TextField fullWidth required size="small" type="date" label="تاريخ الدفع" value={editPaymentDate} onChange={(e) => setEditPaymentDate(e.target.value)} InputLabelProps={{ shrink: true }} />
            <TextField fullWidth size="small" label="المرجع" value={editPaymentReference} onChange={(e) => setEditPaymentReference(e.target.value)} />
            <Alert severity="info">مصدر الدفع والكشف المرتبط لا يمكن تغييرهما أثناء التصحيح؛ يبقى التصحيح داخل نفس المشروع والعملة.</Alert>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setEditPayment(null)} disabled={saving}>إلغاء</Button>
          <Button variant="contained" onClick={() => void savePaymentCorrection()} disabled={saving || !canCorrectPayment}>حفظ التصحيح</Button>
        </DialogActions>
      </Dialog>
        {/* Dialog: Create Contract */}
        <Dialog open={addContractOpen} onClose={() => !saving && setAddContractOpen(false)} fullWidth maxWidth="xs" fullScreen={downSM}>
          <DialogTitle>إنشاء عقد جديد للمقاول (EGP)</DialogTitle>
          <DialogContent dividers>
          {error && <Alert severity="error">{error}</Alert>}
            <Stack spacing={2} sx={{ pt: 1 }}>
              <FormControl fullWidth size="small">
                <InputLabel>المشروع</InputLabel>
                <Select value={newContractProjectId} label="المشروع" onChange={(e) => setNewContractProjectId(Number(e.target.value))}>
                  {projects.map((p) => (
                    <MenuItem key={p.id} value={p.id}>
                      {p.name} ({p.code})
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
              <TextField fullWidth size="small" label="رقم العقد" value={newContractNumber} onChange={(e) => setNewContractNumber(e.target.value)} />
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setAddContractOpen(false)}>إلغاء</Button>
            <Button variant="contained" disabled={saving || !newContractProjectId || !newContractNumber.trim()} onClick={() => void handleAddContract()}>
              حفظ العقد
            </Button>
          </DialogActions>
        </Dialog>

        {/* Dialog: Multi-Line Statement Creation */}
        <Dialog open={createStmtOpen} onClose={() => !saving && setCreateStmtOpen(false)} fullWidth maxWidth="md" fullScreen={downSM}>
          <DialogTitle sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
            <Typography variant="h3" sx={{ fontWeight: 800 }}>
              إنشاء كشف مقاول (متعدد البنود)
            </Typography>
            <IconButton aria-label="إغلاق" disabled={saving} onClick={() => setCreateStmtOpen(false)} size="small">
              <IconX size={20} />
            </IconButton>
          </DialogTitle>
          <DialogContent dividers>
          {error && <Alert severity="error">{error}</Alert>}
            <Stack spacing={2} sx={{ pt: 0.5 }}>
              <Grid container spacing={1.5}>
                <Grid size={{ xs: 12, sm: 6 }}>
                  <FormControl fullWidth size="small">
                    <InputLabel>العقد</InputLabel>
                    <Select value={stmtContractId || ''} label="العقد" onChange={(e) => setStmtContractId(Number(e.target.value))}>
                      {cContracts.map((c) => (
                        <MenuItem key={c.id} value={c.id}>
                          {c.contractNumber} · {c.projectName}
                        </MenuItem>
                      ))}
                    </Select>
                  </FormControl>
                </Grid>
                <Grid size={{ xs: 6, sm: 3 }}>
                  <TextField fullWidth size="small" type="date" label="من تاريخ" value={stmtPeriodFrom} onChange={(e) => setStmtPeriodFrom(e.target.value)} InputLabelProps={{ shrink: true }} />
                </Grid>
                <Grid size={{ xs: 6, sm: 3 }}>
                  <TextField fullWidth size="small" type="date" label="إلى تاريخ" value={stmtPeriodTo} onChange={(e) => setStmtPeriodTo(e.target.value)} InputLabelProps={{ shrink: true }} />
                </Grid>
              </Grid>

              <Divider />

              <Stack direction="row" justifyContent="space-between" alignItems="center">
                <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
                  بنود الأعمال بالكشف ({stmtLines.length})
                </Typography>
                <Button size="small" variant="outlined" startIcon={<IconPlus size={15} />} onClick={() => setStmtLines((prev) => [...prev, createEmptyDraftLine()])}>
                  إضافة سطر عمل
                </Button>
              </Stack>

              {stmtLines.map((line, idx) => (
                <Card key={line.id} variant="outlined" sx={{ borderRadius: 2 }}>
                  <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                    <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1 }}>
                      <Chip size="small" label={`سطر #${idx + 1}`} color="primary" variant="outlined" />
                      {stmtLines.length > 1 && (
                        <IconButton size="small" color="error" onClick={() => setStmtLines((prev) => prev.filter((l) => l.id !== line.id))}>
                          <IconTrash size={16} />
                        </IconButton>
                      )}
                    </Stack>
                    <Grid container spacing={1.25}>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <FormControl fullWidth size="small">
                          <InputLabel>بند العقد</InputLabel>
                          <Select
                            value={line.contractItemId || ''}
                            label="بند العقد"
                            onChange={(e) => {
                              const cid = Number(e.target.value);
                              const item = contractItems.find((ci) => ci.id === cid);
                              updateStmtLine(line.id, { contractItemId: cid, unitRate: item?.unitRate ?? 0 });
                            }}
                          >
                            {contractItems.map((ci) => (
                              <MenuItem key={ci.id} value={ci.id}>
                                {ci.description} (متبقي {ci.remainingQuantity} {ci.unit})
                              </MenuItem>
                            ))}
                          </Select>
                        </FormControl>
                      </Grid>
                      <Grid size={{ xs: 12, sm: 5 }}>
                        <FormControl fullWidth size="small">
                          <InputLabel>سجل العمل المنفّذ</InputLabel>
                          <Select value={line.workKey} label="سجل العمل المنفّذ" onChange={(e) => handleSelectWorkForLine(line.id, String(e.target.value))}>
                            {eligibleWork
                              .filter((w) => !w.alreadyUsed)
                              .map((w) => (
                                <MenuItem key={`${w.sourceEntityType}:${w.sourceEntityId}`} value={`${w.sourceEntityType}:${w.sourceEntityId}`}>
                                  {w.description} · {w.quantity} {w.unit}
                                </MenuItem>
                              ))}
                          </Select>
                        </FormControl>
                      </Grid>
                      <Grid size={{ xs: 12, sm: 3 }}>
                        <TextField
                          fullWidth
                          size="small"
                          type="number" inputProps={{ step: 'any' }}
                          label="الكمية المقاسة"
                          value={line.quantity}
                          onChange={(e) => updateStmtLine(line.id, { quantity: e.target.value })}
                        />
                      </Grid>
                    </Grid>
                  </CardContent>
                </Card>
              ))}
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setCreateStmtOpen(false)} disabled={saving}>
              إلغاء
            </Button>
            <Button variant="contained" color="secondary" disabled={saving || !stmtContractId} onClick={() => void handleCreateStatement()}>
              {saving ? 'جاري الإنشاء...' : 'حفظ وإنشاء الكشف'}
            </Button>
          </DialogActions>
        </Dialog>
      </Box>
    );
  }

  // ======================== CONTRACTOR ACCOUNT LIST ========================
  return (
    <Box sx={{ pb: 4 }}>
      <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={2} sx={{ mb: 2.5 }}>
        <Box>
          <Typography variant="h2" sx={{ fontWeight: 850 }}>
            كشوف وحسابات المقاولين
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.35 }}>
            استعراض حسابات المقاولين، المستحقات، المدفوعات، والأرصدة المتبقية وإنشاء الكشوف
          </Typography>
        </Box>
        <Stack direction="row" spacing={1}>
          <Button variant="outlined" startIcon={<IconRefresh size={16} />} onClick={() => void load()} sx={{ borderRadius: 2, fontWeight: 700 }}>
            تحديث
          </Button>
          <Button variant="contained" startIcon={<IconUserPlus size={17} />} disabled={!canCreate} onClick={() => setAddContractorOpen(true)} sx={{ borderRadius: 2, fontWeight: 700 }}>
            مقاول جديد
          </Button>
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" onClose={() => setError('')} sx={{ mb: 2, borderRadius: 2 }}>
          {error}
        </Alert>
      )}
      {message && (
        <Alert severity="success" onClose={() => setMessage('')} sx={{ mb: 2, borderRadius: 2 }}>
          {message}
        </Alert>
      )}

      <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden' }}>
        <Box sx={{ p: 2, borderBottom: 1, borderColor: 'divider', bgcolor: 'action.hover' }}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25}>
            <TextField
              size="small"
              placeholder="ابحث باسم المقاول أو المشروع..."
              value={search}
              onChange={(e) => setSearch(e.target.value)}
              sx={{ flex: 1, bgcolor: 'background.paper', borderRadius: 1 }}
              InputProps={{
                startAdornment: (
                  <InputAdornment position="start">
                    <IconSearch size={17} />
                  </InputAdornment>
                )
              }}
            />
            <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 220 }, bgcolor: 'background.paper', borderRadius: 1 }}>
              <InputLabel>تصفية حسب المشروع</InputLabel>
              <Select value={projectFilter} label="تصفية حسب المشروع" onChange={(e) => setProjectFilter(e.target.value ? Number(e.target.value) : '')}>
                <MenuItem value="">كل المشروعات</MenuItem>
                {projects.map((p) => (
                  <MenuItem key={p.id} value={p.id}>
                    {p.name}
                  </MenuItem>
                ))}
              </Select>
            </FormControl>
          </Stack>
        </Box>

        {loading ? (
          <Stack spacing={1.5} sx={{ p: 2 }}>
            {[0, 1, 2, 3].map((i) => (
              <Skeleton key={i} variant="rounded" height={60} />
            ))}
          </Stack>
        ) : contractorAccounts.length === 0 ? (
          <Typography color="text.secondary" sx={{ py: 5, textAlign: 'center' }}>
            لا توجد حسابات مقاولين مطابقة.
          </Typography>
        ) : downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {contractorAccounts.map((row) => (
              <Card key={row.contractor.id} variant="outlined" sx={{ borderRadius: 2.5 }}>
                <CardContent sx={{ p: 1.75, '&:last-child': { pb: 1.75 } }}>
                  <Stack spacing={1}>
                    <Stack direction="row" justifyContent="space-between" alignItems="center">
                      <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
                        {row.contractor.name}
                      </Typography>
                      <Chip size="small" label={`${row.statements.length} كشوف`} variant="outlined" />
                    </Stack>
                    <Typography variant="caption" color="text.secondary">
                      {row.projectNames.join(' · ') || 'بدون مشروع محدد'}
                    </Typography>
                    <Grid container spacing={1}>
                      <Grid size={4}>
                        <Typography variant="caption" color="text.secondary">
                          المستحق
                        </Typography>
                        <Typography variant="body2" fontWeight={800}>
                          {formatEmgMoney(row.totalEntitlement, '')}
                        </Typography>
                      </Grid>
                      <Grid size={4}>
                        <Typography variant="caption" color="text.secondary">
                          المدفوع
                        </Typography>
                        <Typography variant="body2" fontWeight={800} color="success.main">
                          {formatEmgMoney(row.totalPaid, '')}
                        </Typography>
                      </Grid>
                      <Grid size={4}>
                        <Typography variant="caption" color="text.secondary">
                          المتبقي
                        </Typography>
                        <Typography variant="body2" fontWeight={800} color={row.outstandingBalance > 0 ? 'error.main' : 'primary.main'}>
                          {formatEmgMoney(row.outstandingBalance, '')}
                        </Typography>
                      </Grid>
                    </Grid>
                    <Button fullWidth variant="outlined" size="small" onClick={() => setSelectedContractorId(row.contractor.id)} sx={{ borderRadius: 2, fontWeight: 700 }}>
                      فتح حساب المقاول
                    </Button>
                  </Stack>
                </CardContent>
              </Card>
            ))}
          </Stack>
        ) : (
          <TableContainer sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell sx={{ fontWeight: 800 }}>اسم المقاول</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>المشروع</TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    إجمالي المستحق
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    إجمالي المدفوع
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الرصيد المتبقي
                  </TableCell>
                  <TableCell align="center" sx={{ fontWeight: 800 }}>
                    الحساب
                  </TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {contractorAccounts.map((row) => (
                  <TableRow key={row.contractor.id} hover sx={{ cursor: 'pointer' }} onClick={() => setSelectedContractorId(row.contractor.id)}>
                    <TableCell>
                      <Stack direction="row" spacing={1.25} alignItems="center">
                        <Avatar sx={{ width: 32, height: 32, bgcolor: 'primary.light', color: 'primary.dark', fontSize: '0.85rem', fontWeight: 800 }}>
                          {row.contractor.name.slice(0, 1)}
                        </Avatar>
                        <Box>
                          <Typography variant="body2" sx={{ fontWeight: 800 }}>
                            {row.contractor.name}
                          </Typography>
                          <Typography variant="caption" color="text.secondary">
                            {row.contracts.length} عقود · {row.statements.length} كشوف
                          </Typography>
                        </Box>
                      </Stack>
                    </TableCell>
                    <TableCell>{row.projectNames.join('، ') || '—'}</TableCell>
                    <TableCell align="right" sx={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}>
                      {formatEmgMoney(row.totalEntitlement)}
                    </TableCell>
                    <TableCell align="right" sx={{ fontWeight: 700, color: 'success.main', fontVariantNumeric: 'tabular-nums' }}>
                      {formatEmgMoney(row.totalPaid)}
                    </TableCell>
                    <TableCell align="right" sx={{ fontWeight: 800, color: row.outstandingBalance > 0 ? 'error.main' : 'primary.main', fontVariantNumeric: 'tabular-nums' }}>
                      {formatEmgMoney(row.outstandingBalance)}
                    </TableCell>
                    <TableCell align="center">
                      <Button size="small" variant="outlined" sx={{ borderRadius: 2, fontWeight: 700 }}>
                        فتح الحساب
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        )}
      </MainCard>

      {/* Dialog: Add Contractor */}


      <Dialog open={addContractorOpen} onClose={() => !saving && setAddContractorOpen(false)} fullWidth maxWidth="xs" fullScreen={downSM}>
        <DialogTitle>إضافة مقاول جديد</DialogTitle>
        <DialogContent dividers>
          {error && <Alert severity="error">{error}</Alert>}
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField fullWidth required size="small" label="اسم المقاول" value={newContractorName} onChange={(e) => setNewContractorName(e.target.value)} />
            <TextField fullWidth size="small" label="رقم الهاتف (اختياري)" value={newContractorPhone} onChange={(e) => setNewContractorPhone(e.target.value)} />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setAddContractorOpen(false)}>إلغاء</Button>
          <Button variant="contained" disabled={saving || !newContractorName.trim()} onClick={() => void handleAddContractor()}>
            حفظ المقاول
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
import PayingCustodian from '../PayingCustodian';
