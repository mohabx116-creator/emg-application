import useAuth from 'hooks/useAuth';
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
  IconFileDescription,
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
  correctEmgTransaction,
  deleteEmgTransaction,
  downloadEmgContractorDraft,
  executeEmgWorkflow,
  getEmgContractItems,
  getEmgContractorContracts,
  getEmgContractorStatements,
  getEmgContractorPayments,
  getEmgContractors,
  getEmgEligibleContractorWork,
  type EmgContract,
  type EmgContractItem,
  type EmgContractor,
  type EmgContractorPayment,
  type EmgContractorStatement,
  type EmgEligibleContractorWork
} from 'api/emg';
import { useEmgProjectsCache } from 'hooks/useEmgData';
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
  const canCorrectPayment = !!user?.permissions?.includes('transactions.correct');
  const canCancelPayment = !!user?.permissions?.includes('transactions.cancel');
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
  const [paymentStatementId, setPaymentStatementId] = useState<number | ''>('');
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

  // Contractor account summaries (strictly aggregating real backend statement values)
  const contractorAccounts = useMemo(() => {
    const q = search.trim().toLowerCase();
    return contractors
      .map((contractor) => {
        const cContracts = allContracts.filter(
          (c) => c.contractorId === contractor.id && (!projectFilter || c.projectId === projectFilter)
        );
        const cStatements = statements.filter(
          (s) => s.contractorId === contractor.id && (!projectFilter || s.projectId === projectFilter)
        );
        const historical = (contractor.historicalBalances ?? []).filter(b => b.currency === 'EGP' && (!projectFilter || b.projectId === projectFilter));
        const historicalWorks = historical.reduce((sum, b) => sum + b.works, 0);
        const historicalPaid = historical.reduce((sum, b) => sum + b.settlements, 0);
        const projectNames = Array.from(
          new Set([...historical.map(b => b.projectName), ...cContracts.map((c) => c.projectName), ...cStatements.map((s) => s.projectName)].filter(Boolean))
        );
        const effectiveStatements = cStatements.filter(s => s.currency === 'EGP' && isFinanciallyEffectiveStatement(s.status));
        const totalEntitlement = historicalWorks + effectiveStatements.reduce((sum, s) => sum + (s.grossAmount || 0), 0);
        const totalPaid = historicalPaid + effectiveStatements.reduce((sum, s) => sum + (s.previousPaymentsAmount || 0), 0);
        const outstandingBalance = historicalWorks - historicalPaid + effectiveStatements.reduce((sum, s) => sum + (s.netAmount || 0), 0);
        return {
          contractor,
          contracts: cContracts,
          statements: cStatements,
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
  }, [contractors, allContracts, statements, search, projectFilter]);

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

  const contractCurrency = selectedAccount?.contracts.find(c => c.id === selectedContractId)?.currency;
  const paymentStatement = selectedAccount?.statements.find(s => s.id === paymentStatementId && s.projectId === paymentProjectId && isFinanciallyEffectiveStatement(s.status));

  const openPayment = () => {
    const firstStatement = selectedAccount?.statements.find(s => isFinanciallyEffectiveStatement(s.status) && s.netAmount > 0);
    const firstProject = firstStatement?.projectId ?? selectedAccount?.contracts[0]?.projectId ?? '';
    setPaymentProjectId(firstProject);
    setPaymentStatementId(firstStatement?.id ?? '');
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
    if (!selectedAccount || !paymentStatement || !paymentProjectId || !paymentAmount || !Number.isFinite(Number(paymentAmount)) || Number(paymentAmount) <= 0) {
      setError('اختر كشفًا وأدخل مبلغًا موجبًا.');
      return;
    }
    paymentLock.current = true;
    setSaving(true);
    try {
      await createEmgContractorPayment(selectedAccount.contractor.id, {
        projectId: paymentProjectId,
        contractorStatementId: paymentStatement.id,
        amount: Number(paymentAmount),
        currency: paymentStatement.currency,
        paymentDate,
        paymentMethod,
        reference: paymentReference.trim() || null,
         paymentSource,
        ...(paymentSource === 'مهندس' ? { custody: { payingCustodianId: payingId, financedAmount: 0 } } : {}),
        notes: paymentSource === 'مالك مباشر' ? 'تخليص حساب' : 'دفعة مكتب للمقاول'
      });
      setPaymentOpen(false);
      setMessage('تم تسجيل دفع فاتورة مباشرة من المالك وربطها بحساب المقاول.');
      await load();
    } catch {
      setError('تعذر تسجيل دفعة المقاول أو تجاوزت الرصيد المتبقي.');
    } finally {
      paymentLock.current = false;
      setSaving(false);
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
      setMessage('تم تصحيح دفعة المقاول وإعادة احتساب رصيد الكشف.');
      await load();
    } catch {
      setError('تعذر تصحيح الدفعة؛ تحقق من الرصيد والمرجع والصلاحية.');
    } finally {
      setSaving(false);
    }
  };

  const cancelPayment = async (payment: EmgContractorPayment) => {
    if (!canCancelPayment || !window.confirm('سيتم إلغاء الدفعة مع الاحتفاظ بسجل التدقيق. هل تريد المتابعة؟')) return;
    setSaving(true);
    try {
      await deleteEmgTransaction('contractor-payment', payment.id);
      setMessage('تم إلغاء الدفعة وإعادة احتساب الرصيد.');
      await load();
    } catch {
      setError('تعذر إلغاء الدفعة؛ قد تكون مرتبطة باعتماد أو صلاحية أخرى.');
    } finally {
      setSaving(false);
    }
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
           <Button variant="outlined" color="success" onClick={openPayment} disabled={!canPay || !cStatements.some(s => isFinanciallyEffectiveStatement(s.status) && s.netAmount > 0)} sx={{ borderRadius: 2, fontWeight: 700 }}>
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
                        <Typography color="text.secondary">لا توجد مشروعات مرتبطة بعد. ابدأ بإنشاء عقد للمقاول.</Typography>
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
                            {['مسودة', 'للمراجعة', 'معتمد'].includes(stmt.status) && <Button size="small" variant="text" color="error" disabled={!canManage || saving} onClick={() => void changeStatementStatus(stmt, 'إلغاء')} sx={{ borderRadius: 2, fontWeight: 700 }}>إلغاء</Button>}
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
                          <TableCell sx={{ fontWeight: 800 }}>الكشف</TableCell>
                          <TableCell sx={{ fontWeight: 800 }}>التاريخ والمرجع</TableCell>
                          <TableCell sx={{ fontWeight: 800 }}>المصدر</TableCell>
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
                              <Typography variant="body2">{payment.contractorStatementId ? `كشف #${payment.contractorStatementId}` : 'غير مرتبط'}</Typography>
                              <Typography variant="caption" color="text.secondary">{payment.paymentDate.slice(0, 10)} · {payment.reference || 'بدون مرجع'}</Typography>
                            </TableCell>
                            <TableCell>
                              <Chip size="small" label={payment.paymentSource} color={payment.paymentSource === 'مالك مباشر' ? 'secondary' : 'primary'} variant="outlined" />
                              {payment.status === 'ملغى' && <Chip size="small" label="ملغاة" color="error" variant="outlined" sx={{ ml: 0.5 }} />}
                            </TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                              {formatEmgMoney(payment.amount, payment.currency)}
                            </TableCell>
                            <TableCell align="center">
                              {payment.status !== 'ملغى' && canCorrectPayment && <IconButton size="small" aria-label="تصحيح الدفعة" onClick={() => openPaymentCorrection(payment)}><IconEdit size={16} /></IconButton>}
                              {payment.status !== 'ملغى' && canCancelPayment && <Button size="small" color="error" onClick={() => void cancelPayment(payment)}>إلغاء</Button>}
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
          {error && <Alert severity="error">{error}</Alert>}
          <Stack spacing={2} sx={{ pt: 1 }}>
            <FormControl fullWidth size="small">
              <InputLabel>المشروع</InputLabel>
              <Select value={paymentProjectId} label="المشروع" onChange={(e) => { setPaymentProjectId(Number(e.target.value)); setPaymentStatementId(''); setPaymentAmount(''); }}>
                {allContracts.filter((contract) => contract.contractorId === selectedContractorId).map((contract) => <MenuItem key={contract.projectId} value={contract.projectId}>{contract.projectName}</MenuItem>)}
              </Select>
            </FormControl>
            <FormControl fullWidth size="small">
              <InputLabel>كشف المقاول</InputLabel>
              <Select value={paymentStatementId} label="كشف المقاول" onChange={(e) => { setPaymentStatementId(e.target.value ? Number(e.target.value) : ''); setPaymentAmount(''); }}>
                <MenuItem value="">اختر كشف المقاول</MenuItem>
                {statements.filter((statement) => statement.contractorId === selectedContractorId && isFinanciallyEffectiveStatement(statement.status) && statement.netAmount > 0 && (!paymentProjectId || statement.projectId === paymentProjectId)).map((statement) => <MenuItem key={statement.id} value={statement.id}>كشف #{statement.id} — {statement.projectName}</MenuItem>)}
              </Select>
            </FormControl>
            <FormControl fullWidth size="small">
              <InputLabel>مصدر الدفع</InputLabel>
              <Select value={paymentSource} label="مصدر الدفع" onChange={(e) => setPaymentSource(e.target.value as 'مكتب' | 'مالك مباشر')}>
                <MenuItem value="مكتب">المكتب</MenuItem>
                <MenuItem value="مالك مباشر">المالك مباشرة</MenuItem>
                <MenuItem value="مهندس">عهدة مهندس</MenuItem>
              </Select>
            </FormControl>
            {paymentSource === 'مهندس' && <PayingCustodian projectId={Number(paymentProjectId)} value={payingId} change={setPayingId} />}
            <TextField fullWidth required size="small" type="number" label={paymentStatement ? `المبلغ (${paymentStatement.currency})` : 'المبلغ'} value={paymentAmount} onChange={(e) => setPaymentAmount(e.target.value)} inputProps={{ min: 0, step: 0.01 }} />
            <TextField fullWidth size="small" type="date" label="تاريخ الدفع" value={paymentDate} onChange={(e) => setPaymentDate(e.target.value)} InputLabelProps={{ shrink: true }} />
            <TextField fullWidth size="small" label="المرجع" value={paymentReference} onChange={(e) => setPaymentReference(e.target.value)} />
            <TextField fullWidth size="small" label="طريقة الدفع" value={paymentMethod} onChange={(e) => setPaymentMethod(e.target.value)} />
            <Alert severity="info">{paymentSource === 'مالك مباشر' ? 'الدفع المباشر يزيد تمويل المشروع ولا يخصم من النقدية المكتبية.' : 'الدفع من المكتب يخصم من النقدية المكتبية ولا يزيد تمويل المالك.'}</Alert>
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button disabled={saving} onClick={() => setPaymentOpen(false)}>إلغاء</Button>
          <Button variant="contained" color="success" disabled={saving || !paymentProjectId || !paymentStatement || !paymentAmount} onClick={() => void handlePayment()}>حفظ الدفع</Button>
        </DialogActions>
      </Dialog>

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
