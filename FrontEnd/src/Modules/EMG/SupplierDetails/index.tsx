import { getLocalIsoDate } from 'utils/emgFormatting';
import { invalidateEmgFinancialCaches, useEmgProjectsCache } from 'hooks/useEmgData';
import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import { FormEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import HistoricalAccountDetails from '../HistoricalAccountDetails';
import { Link, useParams } from 'react-router-dom';
import {
  Alert,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  Grid,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  Tab,
  Tabs,
  TextField,
  Typography
} from '@mui/material';
import { IconArrowRight, IconCash, IconPlus, IconReceipt, IconTrash, IconTruckDelivery } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import AttachmentGallery from 'ui-component/emg/AttachmentGallery';
import ConfirmDialog from 'ui-component/emg/ConfirmDialog';
import FinancialResolutionDialog, { type FinancialResolutionSuccess } from 'ui-component/emg/FinancialResolutionDialog';
import OperationFinancialActions from 'ui-component/emg/OperationFinancialActions';
import {
  cancelEmgSupplierSupplyWithResolution,
  consumeEmgCredit,
  correctEmgTransaction,
  createEmgSupplierPayment,
  createEmgSupply,
  deleteEmgTransaction,
  EmgSupplier,
  EmgSupplierObligation,
  EmgSupplierPayment,
  EmgSupplierCredit,
  EmgSupply,
  EmgWorkflowAudit,
  getEmgSupplier,
  getEmgSupplierObligations,
  getEmgSupplierPayments,
  getEmgSupplierCredits,
  getEmgSupplierSupplies,
  getEmgWorkflowAudit,
  previewEmgTransaction,
  uploadEmgAttachment
} from 'api/emg';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';

const money = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });
const fmt = (v: number) => `${money.format(v || 0)} ج.م`;
const SOURCE_SECTION_LABELS: Record<string, string> = {
  excavation: 'الحفر',
  concrete: 'الخرسانة',
  steel: 'الحديد',
  finishing: 'التشطيبات'
};


type WorkflowTarget = { type: 'supplier-supply'; id: number; supply: EmgSupply } | { type: 'supplier-payment'; id: number };
type CorrectionFields = { supplyType: string; itemName: string; unit: string; quantity: string; unitPrice: string; invoiceNumber: string };
type PaymentCorrectionFields = { amount: string; paymentDate: string; paymentMethod: string; reference: string; notes: string };
type SupplierDetailsProps = {
  fixedSupplierId?: number;
  fixedProjectId?: number;
  controlledTab?: number;
  onTabChange?: (nextTab: number) => void;
  onFinancialMutation?: () => void;
};

export default function SupplierDetails({
  fixedSupplierId,
  fixedProjectId,
  controlledTab,
  onTabChange,
  onFinancialMutation
}: SupplierDetailsProps = {}) {
  const { supplierId } = useParams();
  const id = fixedSupplierId ?? Number(supplierId);
  const isEmbedded = Number.isInteger(fixedProjectId) && Number(fixedProjectId) > 0;
  const { user } = useAuth();
  const canSupply = user?.permissions?.includes('suppliers.supplies-create');
  const canPay = user?.permissions?.includes('suppliers.payments-create');
  const canCorrect = hasPermission(user, 'transactions.correct');
  const canCancel = hasPermission(user, 'transactions.cancel');
  const [supplier, setSupplier] = useState<EmgSupplier | null>(null);
  const [supplies, setSupplies] = useState<EmgSupply[]>([]);
  const [payments, setPayments] = useState<EmgSupplierPayment[]>([]);
  const { data: projects = [] } = useEmgProjectsCache();
  const sequence = useRef(0);
  const [internalTab, setInternalTab] = useState(0);
  const tab = controlledTab ?? internalTab;
  const setTab = (next: number) => {
    setInternalTab(next);
    onTabChange?.(next);
  };
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [workflowTarget, setWorkflowTarget] = useState<WorkflowTarget | null>(null);
  const [workflowAudit, setWorkflowAudit] = useState<EmgWorkflowAudit | null>(null);
  const [workflowBusy, setWorkflowBusy] = useState(false);
  const [workflowError, setWorkflowError] = useState('');
  const [correction, setCorrection] = useState<CorrectionFields | null>(null);
  const [paymentCorrection, setPaymentCorrection] = useState<PaymentCorrectionFields | null>(null);
  const [resolutionTarget, setResolutionTarget] = useState<EmgSupplierPayment | null>(null);
  const [supplierCredits, setSupplierCredits] = useState<EmgSupplierCredit[]>([]);
  const [creditConsumeTarget, setCreditConsumeTarget] = useState<EmgSupplierCredit | null>(null);
  const [creditConsumeForm, setCreditConsumeForm] = useState({ supplyId: '', amount: '', reason: '' });
  const [supplyResolutionTarget, setSupplyResolutionTarget] = useState<EmgSupply | null>(null);
  const [supplyResolution, setSupplyResolution] = useState({ refund: '', credit: '', reason: '', previewStateVersion: '' });
  const [message, setMessage] = useState<{ severity: 'success' | 'warning' | 'error'; text: string } | null>(null);
  const [attachmentTarget, setAttachmentTarget] = useState<{ type: string; id: number; title: string } | null>(null);
  const [supply, setSupply] = useState({
    projectId: isEmbedded ? String(fixedProjectId) : '',
    supplyType: 'خامات',
    itemName: '',
    unit: 'قطعة',
    quantity: '',
    unitPrice: '',
    supplyDate: getLocalIsoDate(),
    invoiceNumber: '',
    notes: ''
  });
  const [payingId, setPayingId] = useState<number | null>(null);
  const [obligations, setObligations] = useState<EmgSupplierObligation[]>([]);
  const [payment, setPayment] = useState({
    projectId: isEmbedded ? String(fixedProjectId) : '',
    supplyId: '',
    sourceKey: '',
    paymentSource: 'مكتب',
    amount: '',
    paymentDate: getLocalIsoDate(),
    paymentMethod: 'نقدي',
    reference: '',
    notes: ''
  });

  useEffect(() => {
    if (!isEmbedded) return;
    const pid = String(fixedProjectId);
    setSupplies([]);
    setObligations([]);
    setPayments([]);
    setSupplierCredits([]);
    setWorkflowTarget(null);
    setResolutionTarget(null);
    setCreditConsumeTarget(null);
    setSupplyResolutionTarget(null);
    setSupply((prev) => ({ ...prev, projectId: pid }));
    setPayment((prev) => ({ ...prev, projectId: pid, supplyId: '', sourceKey: '' }));
  }, [isEmbedded, fixedProjectId, id]);

  const load = useCallback((notifyParent = false) => {
    const request = ++sequence.current;
    setLoading(true);
    Promise.all([
      getEmgSupplier(id),
      getEmgSupplierSupplies(id),
      getEmgSupplierObligations(id).catch(() => [] as EmgSupplierObligation[]),
      getEmgSupplierPayments(id),
      getEmgSupplierCredits(id).catch(() => [] as EmgSupplierCredit[])
    ])
      .then(([s, su, ob, pa, cr]) => {
        if (request !== sequence.current) return;
        setSupplier(s);
        setSupplies(isEmbedded ? su.filter((item) => item.projectId === fixedProjectId) : su);
        setObligations(isEmbedded ? ob.filter((item) => item.projectId === fixedProjectId) : ob);
        setPayments(isEmbedded ? pa.filter((item) => item.projectId === fixedProjectId) : pa);
        setSupplierCredits(isEmbedded ? cr.filter((item) => item.projectId === fixedProjectId) : cr);
        if (notifyParent) onFinancialMutation?.();
      })
      .catch(() => request === sequence.current && setMessage({ severity: 'error', text: 'تعذر تحميل حساب المورد.' }))
      .finally(() => { if (request === sequence.current) setLoading(false); });
  }, [id, isEmbedded, fixedProjectId, onFinancialMutation]);
  useEffect(() => {
    setSupplier(null);
    if (Number.isInteger(id)) {
      load();
    }
    return () => { sequence.current += 1; };
  }, [id, load]);
  useEffect(() => {
    if (!workflowTarget) return;
    let active = true;
    getEmgWorkflowAudit(workflowTarget.type, workflowTarget.id)
      .then(audit => { if (active) setWorkflowAudit(audit); })
      .catch(() => { if (active) setWorkflowError('تعذر تحميل الإجراءات المتاحة لهذه الحركة.'); });
    return () => { active = false; };
  }, [workflowTarget]);
  const supplyTotal = useMemo(() => {
    const quantity = Number(supply.quantity);
    const unitPrice = Number(supply.unitPrice);
    return Number.isFinite(quantity) && Number.isFinite(unitPrice) && quantity > 0 && unitPrice >= 0 ? quantity * unitPrice : 0;
  }, [supply.quantity, supply.unitPrice]);
  const selectedPaymentSupply = useMemo(
    () => supplies.find((item) => item.id === Number(payment.supplyId)),
    [supplies, payment.supplyId]
  );
  const paymentAmount = Number(payment.amount);
  const paymentWarning = selectedPaymentSupply && Number.isFinite(paymentAmount) && paymentAmount > selectedPaymentSupply.remainingAmount
    ? `الدفعة أكبر من المتبقي على التوريدة بمقدار ${fmt(paymentAmount - selectedPaymentSupply.remainingAmount)}. سيتم تسجيلها، وسيظهر الرصيد بالسالب كما هو مسموح.`
    : null;
  const duplicateInvoice = useMemo(() => {
    const invoice = supply.invoiceNumber.trim().toLowerCase();
    if (!invoice) return false;
    return supplies.some((item) => item.invoiceNumber.trim().toLowerCase() === invoice);
  }, [supplies, supply.invoiceNumber]);
  const duplicatePaymentReference = useMemo(() => {
    const reference = payment.reference.trim().toLowerCase();
    if (!reference) return false;
    return payments.some((item) => item.reference.trim().toLowerCase() === reference);
  }, [payments, payment.reference]);
  const supplyDraft = useAttachmentPreparation(`${id}:${supply.projectId}`);
  const supplyAttachment = supplyDraft.entries[0]?.result?.file;
  const submitSupply = async (event: FormEvent) => {
    event.preventDefault();
    if (!supplyDraft.beginSubmit()) return;
    setSaving(true);
    try {
      const created = await createEmgSupply(id, {
        ...supply,
        projectId: Number(supply.projectId),
        quantity: Number(supply.quantity),
        unitPrice: Number(supply.unitPrice)
      });
      let severity: 'success' | 'warning' = 'success';
      let text = 'تم تسجيل التوريدة.';
      if (supplyAttachment) {
        try {
          await uploadEmgAttachment('supplier-supply', created.id, supplyAttachment, { prepared: true });
          text = 'تم تسجيل التوريدة ورفع المرفق.';
        } catch {
          severity = 'warning';
          text = 'تم تسجيل التوريدة، لكن تعذر رفع المرفق.';
        }
      }
      setMessage({ severity, text });
      setSupply({ ...supply, itemName: '', quantity: '', unitPrice: '', invoiceNumber: '', notes: '' });
      supplyDraft.reset();
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    } catch (e: any) {
      setMessage({ severity: 'error', text: e?.message || 'تعذر تسجيل التوريدة.' });
    } finally {
      supplyDraft.endSubmit();
      setSaving(false);
    }
  };
  const paymentDraft = useAttachmentPreparation(`${id}:${payment.projectId}`);
  const paymentAttachment = paymentDraft.entries[0]?.result?.file;
  const submitPayment = async (event: FormEvent) => {
    event.preventDefault();
    if (!paymentDraft.beginSubmit()) return;
    setSaving(true);
    try {
      const sourceMatch = payment.sourceKey.match(/^source:(excavation|concrete|steel|finishing):(\d+)$/);
      const created = await createEmgSupplierPayment(id, {
        projectId: payment.projectId ? Number(payment.projectId) : null,
        supplyId: !sourceMatch && payment.supplyId ? Number(payment.supplyId) : null,
        ...(sourceMatch ? { sourceEntityType: sourceMatch[1], sourceEntityId: Number(sourceMatch[2]) } : {}),
        amount: Number(payment.amount),
        currency: 'EGP',
        paymentSource: payment.paymentSource,
        ...(payment.paymentSource === 'مهندس' ? { custody: { payingCustodianId: payingId, financedAmount: 0 } } : {}),
        paymentDate: payment.paymentDate,
        paymentMethod: payment.paymentMethod,
        reference: payment.reference,
        notes: payment.notes
      });
      let severity: 'success' | 'warning' = 'success';
      let text = 'تم تسجيل الدفعة وتحديث حساب المورد.';
      if (paymentAttachment) {
        try {
          await uploadEmgAttachment('supplier-payment', created.id, paymentAttachment, { prepared: true });
          text = 'تم تسجيل الدفعة ورفع المرفق.';
        } catch {
          severity = 'warning';
          text = 'تم تسجيل الدفعة، لكن تعذر رفع المرفق.';
        }
      }
      setMessage({ severity, text });
      setPayment({ ...payment, amount: '', reference: '', notes: '', sourceKey: '', supplyId: '' });
      paymentDraft.reset();
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    } catch (e: any) {
      setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر تسجيل الدفعة.' });
    } finally {
      paymentDraft.endSubmit();
      setSaving(false);
    }
  };
  const openWorkflow = (target: WorkflowTarget) => {
    setWorkflowAudit(null);
    setWorkflowError('');
    setCorrection(null);
    setPaymentCorrection(null);
    setWorkflowTarget(target);
  };
  const saveCorrection = async (event: FormEvent) => {
    event.preventDefault();
    if (!correction || workflowTarget?.type !== 'supplier-supply' || workflowBusy) return;
    setWorkflowError('');
    setWorkflowBusy(true);
    try {
      const values = { ...correction, quantity: Number(correction.quantity), unitPrice: Number(correction.unitPrice) };
      const preview = await previewEmgTransaction('supplier-supply', workflowTarget.id, values);
      if (preview.requiresResolution) throw new Error(preview.blockingDependencies.join(' '));
      await correctEmgTransaction('supplier-supply', workflowTarget.id, values, 'تصحيح بعد معاينة مالية', preview.stateVersion);
      setWorkflowTarget(null);
      setMessage({ severity: 'success', text: 'تم حفظ التصحيح وتحديث الحسابات.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    } catch (e: any) {
      setWorkflowError(e?.response?.data?.message || e?.message || 'تعذر حفظ التصحيح.');
    } finally {
      setWorkflowBusy(false);
    }
  };
  const openSupplyResolution = async (item: EmgSupply) => {
    try {
      const preview = await previewEmgTransaction('supplier-supply', item.id, {});
      setSupplyResolutionTarget(item);
      setSupplyResolution({ refund: '', credit: '', reason: '', previewStateVersion: preview.stateVersion });
    } catch (e: any) { setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر إنشاء المعاينة المالية.' }); }
  };
  const saveSupplyResolution = async (event: FormEvent) => {
    event.preventDefault();
    if (!supplyResolutionTarget || !supplyResolution.reason.trim()) return;
    const refund = Number(supplyResolution.refund || 0);
    const credit = Number(supplyResolution.credit || 0);
    if (refund <= 0 && credit <= 0) return;
    setSaving(true);
    try {
      const res = await cancelEmgSupplierSupplyWithResolution(supplyResolutionTarget.id, {
        reason: supplyResolution.reason,
        previewStateVersion: supplyResolution.previewStateVersion,
        resolutions: [
          ...(refund > 0 ? [{ resolutionType: 'refund', amount: refund, currency: 'EGP', reason: supplyResolution.reason }] : []),
          ...(credit > 0 ? [{ resolutionType: 'credit', amount: credit, currency: 'EGP', reason: supplyResolution.reason }] : [])
        ]
      });
      setSupplyResolutionTarget(null);
      setMessage({ severity: 'success', text: 'تم إلغاء التوريدة وتسجيل الحل المالي وتحديث الحسابات.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    } catch (e: any) { setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر تنفيذ الحل المالي.' }); }
    finally { setSaving(false); }
  };
  const savePaymentCorrection = async (event: FormEvent) => {
    event.preventDefault();
    if (!paymentCorrection || workflowTarget?.type !== 'supplier-payment' || workflowBusy) return;
    setWorkflowBusy(true); setWorkflowError('');
    try {
      await correctEmgTransaction('supplier-payment', workflowTarget.id, { ...paymentCorrection, amount: Number(paymentCorrection.amount) }, 'تصحيح مباشر');
      setWorkflowTarget(null);
      setMessage({ severity: 'success', text: 'تم حفظ تصحيح الدفعة وتحديث الحسابات.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    }
    catch (e: any) { setWorkflowError(e?.response?.data?.message || e?.message || 'تعذر حفظ تصحيح الدفعة.'); }
    finally { setWorkflowBusy(false); }
  };
  const [pendingDelete, setPendingDelete] = useState<{ type: 'supplier-supply' | 'supplier-payment'; entityId: number; status?: string } | null>(null);
  const [deleteReason, setDeleteReason] = useState('');
  const remove = (type: 'supplier-supply' | 'supplier-payment', entityId: number, status?: string) => {
    setDeleteReason('');
    setPendingDelete({ type, entityId, status });
  };
  const confirmRemove = async () => {
    const target = pendingDelete;
    const reason = deleteReason.trim();
    if (!target || !reason) return;
    setSaving(true);
    try {
      await deleteEmgTransaction(target.type, target.entityId, reason);
      setPendingDelete(null);
      setDeleteReason('');
      setMessage({ severity: 'success', text: 'تم إلغاء السجل ماليًا مع الاحتفاظ بسجل التدقيق وتحديث الأرصدة.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    }
    catch (e: any) { setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر إلغاء السجل لوجود اعتماديات مرتبطة.' }); }
    finally { setSaving(false); }
  };
  const handleResolutionSuccess = async (result: FinancialResolutionSuccess) => {
    const successText =
      result.resolutionType === 'refund'
        ? 'تم تسجيل استرداد المبلغ وتحديث حساب المورد والعهدة.'
        : result.resolutionType === 'credit'
          ? 'تم تسجيل المبلغ كرصيد متاح لدى المورد ويمكن تطبيقه على توريدة أخرى.'
          : result.resolutionType === 'reversal'
            ? 'تم إلغاء الدفعة المسجلة بالخطأ وإعادة احتساب الأرصدة.'
            : 'تم إعادة تخصيص المبلغ على التوريدة المستهدفة دون إنشاء دفعة نقدية جديدة.';
    setMessage({ severity: 'success', text: successText });
    await invalidateEmgFinancialCaches().catch(() => undefined);
    load();
  };
  const eligibleCreditSupplies = useMemo(() => {
    if (!creditConsumeTarget) return [];
    return supplies.filter(
      (s) =>
        s.status !== 'ملغى' &&
        s.projectId === creditConsumeTarget.projectId &&
        s.remainingAmount > 0
    );
  }, [creditConsumeTarget, supplies]);
  const selectedCreditSupply = useMemo(
    () => eligibleCreditSupplies.find((s) => String(s.id) === creditConsumeForm.supplyId) || null,
    [eligibleCreditSupplies, creditConsumeForm.supplyId]
  );
  const saveCreditConsumption = async (event: FormEvent) => {
    event.preventDefault();
    if (!creditConsumeTarget || !selectedCreditSupply || !creditConsumeForm.reason.trim() || saving) return;
    const usedAmount = Math.round(Number(creditConsumeForm.amount) * 100) / 100;
    if (!Number.isFinite(usedAmount) || usedAmount <= 0) return;
    setSaving(true);
    try {
      await consumeEmgCredit(
        creditConsumeTarget.resolutionId,
        usedAmount,
        creditConsumeForm.reason.trim(),
        'supplier-supply',
        selectedCreditSupply.id
      );
      setCreditConsumeTarget(null);
      setCreditConsumeForm({ supplyId: '', amount: '', reason: '' });
      setMessage({ severity: 'success', text: 'تم تطبيق الرصيد المتاح لدى المورد على التوريدة المستهدفة دون إنشاء دفعة نقدية جديدة.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      load(true);
    } catch (e: any) {
      setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر تطبيق رصيد المورد.' });
    } finally {
      setSaving(false);
    }
  };
  const eligibleReallocationSupplies = useMemo(() => {
    if (!resolutionTarget || !resolutionTarget.projectId) return [];
    return supplies
      .filter(
        (s) =>
          s.status !== 'ملغى' &&
          s.projectId === resolutionTarget.projectId &&
          s.remainingAmount > 0 &&
          s.id !== resolutionTarget.supplyId
      )
      .map((s) => ({
        id: s.id,
        label: `${s.itemName} (${s.projectName})`,
        remainingAmount: s.remainingAmount,
        projectId: s.projectId,
        currency: 'EGP'
      }));
  }, [resolutionTarget, supplies]);

  if (loading && !supplier)
    return (
      <Box sx={{ minHeight: 400, display: 'grid', placeItems: 'center' }}>
        <CircularProgress />
      </Box>
    );
  if (!supplier) return <Alert severity="error">المورد غير موجود.</Alert>;
  return (
    <Box sx={{ pb: isEmbedded ? 0 : 4 }}>
      {!isEmbedded && (
        <Stack
          direction={{ xs: 'column', sm: 'row' }}
          justifyContent="space-between"
          alignItems={{ xs: 'flex-start', sm: 'center' }}
          spacing={2}
          sx={{ mb: 2 }}
        >
          <Stack direction="row" spacing={1.5} alignItems="center">
            <Box sx={{ p: 1.5, bgcolor: 'primary.lighter', color: 'primary.main', borderRadius: 2, display: 'flex' }}>
              <IconTruckDelivery />
            </Box>
            <Box>
              <Typography variant="h2">{supplier.name}</Typography>
              <Typography color="text.secondary">
                {supplier.supplierType} · {supplier.phone || 'بدون هاتف'}
              </Typography>
            </Box>
          </Stack>
          <Button component={Link} to="/emg/suppliers" endIcon={<IconArrowRight size={18} />} variant="outlined" sx={{ gap: 0.75 }}>
            كل الموردين
          </Button>
        </Stack>
      )}
      {message && (
        <Alert severity={message.severity} sx={{ mb: 2 }}>
          {message.text}
        </Alert>
      )}
      {!isEmbedded && (
        <Grid container spacing={2} sx={{ mb: 2 }}>
          <Grid size={{ xs: 12, md: 4 }}>
            <MainCard title="إجمالي التوريدات">
              <Typography variant="h3">{fmt(supplier.totalSupplies)}</Typography>
            </MainCard>
          </Grid>
          <Grid size={{ xs: 12, md: 4 }}>
            <MainCard title="إجمالي المدفوع">
              <Typography variant="h3" color="success.main">
                {fmt(supplier.totalPaid)}
              </Typography>
            </MainCard>
          </Grid>
          <Grid size={{ xs: 12, md: 4 }}>
            <MainCard title="المتبقي">
              <Typography variant="h3" color="warning.main">
                {fmt(supplier.remaining)}
              </Typography>
            </MainCard>
          </Grid>
        </Grid>
      )}
      {supplierCredits.length > 0 && (
        <MainCard sx={{ mb: 2 }} title="الرصيد المتاح لدى المورد">
          <Stack spacing={1.25}>
            <Alert severity="info">
              تطبيق الرصيد المتاح يخصمه من رصيد المورد على توريدة مؤهلة في نفس المشروع ولا يُسجل كدفعة نقدية جديدة.
            </Alert>
            {supplierCredits.map((credit) => {
              const projName = projects.find((p) => p.id === credit.projectId)?.name || `مشروع #${credit.projectId}`;
              return (
                <Card key={credit.resolutionId} variant="outlined">
                  <CardContent sx={{ py: 1.5, '&:last-child': { pb: 1.5 } }}>
                    <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1.5}>
                      <Box>
                        <Typography fontWeight={700}>الرصيد المتاح لدى المورد: {fmt(credit.remainingAmount)}</Typography>
                        <Typography variant="caption" color="text.secondary">
                          {projName} · العملة: {credit.currency}
                        </Typography>
                      </Box>
                      {canCorrect && (
                        <Button
                          size="small"
                          variant="contained"
                          onClick={() => {
                            setCreditConsumeTarget(credit);
                            setCreditConsumeForm({ supplyId: '', amount: String(credit.remainingAmount), reason: '' });
                          }}
                        >
                          تطبيق الرصيد على توريدة
                        </Button>
                      )}
                    </Stack>
                  </CardContent>
                </Card>
              );
            })}
          </Stack>
        </MainCard>
      )}
      {!isEmbedded && (
        <MainCard>
          <Tabs value={tab} onChange={(_, value) => setTab(value)} variant="scrollable" allowScrollButtonsMobile>
            <Tab label="التوريدات" />
            <Tab label="المدفوعات" />
            {(canSupply || canPay) && <Tab label="إضافة حركة" />}
          </Tabs>
        </MainCard>
      )}
      {tab < 2 && (
        <Box sx={{ mt: isEmbedded ? 0 : 2 }}>
        <MainCard title={tab === 0 ? 'تفاصيل التوريدات والالتزامات التخصصية' : 'تفاصيل المدفوعات'}>
          {tab === 0 ? (
            <>
              {obligations.length > 0 && (
                <Box sx={{ mb: 2 }}>
                  <Typography variant="subtitle2" sx={{ fontWeight: 800, mb: 1, color: 'primary.main' }}>
                    التزامات أقسام التنفيذ (حفر / خرسانة / حديد / تشطيبات)
                  </Typography>
                  {obligations.map((ob) => (
                    <Card key={`${ob.sourceEntityType}-${ob.sourceEntityId}`} variant="outlined" sx={{ mb: 1 }}>
                      <CardContent>
                        <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" spacing={2}>
                          <Box>
                            <Typography fontWeight={700}>{ob.description}</Typography>
                            <Typography variant="body2" color="text.secondary">
                              {ob.projectName} · {ob.sectionName} ·{' '}
                              {ob.valuationBasis === 'direct_amount' || ob.quantity == null
                                ? 'مقطوعية'
                                : `${ob.quantity} ${ob.unit}`}
                            </Typography>
                            <Typography variant="caption" color="text.secondary">
                              {new Date(ob.obligationDate).toLocaleDateString('ar-EG-u-nu-latn')} · #{ob.sourceEntityId}
                            </Typography>
                          </Box>
                          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ xs: 'flex-start', sm: 'center' }}>
                            <Box>
                              <Typography variant="caption" color="text.secondary">الإجمالي</Typography>
                              <Typography fontWeight={700}>{fmt(ob.totalAmount)}</Typography>
                            </Box>
                            <Box>
                              <Typography variant="caption" color="text.secondary">المدفوع</Typography>
                              <Typography color="success.main">{fmt(ob.paidAmount)}</Typography>
                            </Box>
                            <Box>
                              <Typography variant="caption" color="text.secondary">المتبقي</Typography>
                              <Typography fontWeight={700} color={ob.remainingAmount > 0 ? 'warning.main' : 'success.main'}>
                                {fmt(ob.remainingAmount)}
                              </Typography>
                            </Box>
                            <Button
                              size="small"
                              variant="outlined"
                              onClick={() =>
                                setAttachmentTarget({
                                  type: ob.sourceEntityType,
                                  id: ob.sourceEntityId,
                                  title: `مرفقات ${ob.sectionName} · ${ob.description}`
                                })
                              }
                            >
                              المرفقات
                            </Button>
                            {ob.remainingAmount > 0 && (
                              <Button
                                size="small"
                                variant="contained"
                                color="success"
                                onClick={() => {
                                  setPayment((prev) => ({
                                    ...prev,
                                    projectId: String(ob.projectId),
                                    supplyId: '',
                                    sourceKey: `source:${ob.sourceEntityType}:${ob.sourceEntityId}`,
                                    amount: String(ob.remainingAmount)
                                  }));
                                  setTab(2);
                                }}
                              >
                                سداد
                              </Button>
                            )}
                          </Stack>
                        </Stack>
                      </CardContent>
                    </Card>
                  ))}
                </Box>
              )}
              {supplies.map((item) => (
                <Card key={item.id} variant="outlined" sx={{ mb: 1 }}>
                  <CardContent>
                    <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" spacing={2}>
                      <Box>
                        <Typography fontWeight={700}>{item.itemName}</Typography>
                        <Typography variant="body2" color="text.secondary">
                          {item.projectName} · {item.quantity} {item.unit} · {item.supplyType}
                        </Typography>
                        <Typography variant="caption" color="text.secondary">
                          {new Date(item.supplyDate).toLocaleDateString('ar-EG-u-nu-latn')}
                          {item.invoiceNumber ? ` · فاتورة ${item.invoiceNumber}` : ''}
                        </Typography>
                      </Box>
                      <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ xs: 'flex-start', sm: 'center' }}>
                        <Box>
                          <Typography variant="caption" color="text.secondary">
                            الإجمالي
                          </Typography>
                          <Typography fontWeight={700}>{fmt(item.totalAmount)}</Typography>
                        </Box>
                        <Box>
                          <Typography variant="caption" color="text.secondary">
                            المدفوع
                          </Typography>
                          <Typography color="success.main">{fmt(item.paidAmount)}</Typography>
                        </Box>
                        <Box>
                          <Typography variant="caption" color="text.secondary">المتبقي المعتمد</Typography>
                          <Typography fontWeight={700} color={item.remainingAmount < 0 ? 'error.main' : 'warning.main'}>
                            {item.status === 'معتمد' || item.status === 'مرحّل' ? fmt(item.remainingAmount) : '—'}
                          </Typography>
                        </Box>
                        <OperationFinancialActions
                          projectId={item.projectId}
                          entityType="supplier-supply"
                          entityId={item.id}
                          description={item.itemName}
                          totalAmount={item.totalAmount}
                          outstandingAmount={item.remainingAmount}
                          status={item.status}
                          supplierId={item.supplierId}
                          partyName={supplier?.name}
                          onMutated={() => load(true)}
                        />
                        <Button
                          size="small"
                          variant="outlined"
                          onClick={() =>
                            setAttachmentTarget({ type: 'supplier-supply', id: item.id, title: `مرفقات التوريدة · ${item.itemName}` })
                          }
                        >
                          المرفقات
                        </Button>
                        <Button size="small" onClick={() => openWorkflow({ type: 'supplier-supply', id: item.id, supply: item })}>تصحيح</Button>
                        {canCancel && item.status !== 'ملغى' && (
                          <Button
                            size="small"
                            color="error"
                            variant="outlined"
                            onClick={() =>
                              setPendingDelete({
                                type: 'supplier-supply',
                                entityId: item.id
                              })
                            }
                            startIcon={<IconTrash size={15} />}
                          >
                            إلغاء الحركة بالكامل
                          </Button>
                        )}
                        <Button size="small" color="error" onClick={() => void openSupplyResolution(item)} startIcon={<IconTrash size={15} />}>إلغاء مع حل مالي</Button>
                        <Typography variant="caption" color={item.status === 'معتمد' || item.status === 'مرحّل' ? 'success.main' : 'warning.main'}>
                          {item.status}
                        </Typography>
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              ))}
            </>
          ) : (
            payments.map((item) => (
                <Card key={item.id} variant="outlined" sx={{ mb: 1 }}>
                  <CardContent>
                    <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" spacing={2}>
                      <Box>
                        <Typography fontWeight={700}>
                          {item.projectName || 'دفعة عامة'}
                          {item.sourceEntityType && item.sourceEntityId
                            ? ` · ${SOURCE_SECTION_LABELS[item.sourceEntityType] || item.sourceEntityType} #${item.sourceEntityId}`
                            : ''}
                        </Typography>
                        <Typography variant="body2" color="text.secondary">
                          {item.paymentSource || 'مكتب'} · {item.paymentMethod} · {new Date(item.paymentDate).toLocaleDateString('ar-EG-u-nu-latn')} · {item.reference || 'بدون مرجع'}
                        </Typography>
                      </Box>
                      <Stack direction="row" spacing={1} alignItems="center">
                        <Typography fontWeight={700} color="success.main">
                          {fmt(item.amount)}
                        </Typography>
                        <Button
                          size="small"
                          variant="outlined"
                          onClick={() =>
                            setAttachmentTarget({
                              type: 'supplier-payment',
                              id: item.id,
                              title: `مرفقات دفعة المورد · ${item.projectName || 'دفعة عامة'}`
                            })
                          }
                        >
                          المرفقات
                        </Button>
                        {canCorrect && item.status !== 'ملغى' && (
                          <Button size="small" onClick={() => { openWorkflow({ type: 'supplier-payment', id: item.id }); setPaymentCorrection({ amount: String(item.amount), paymentDate: item.paymentDate.slice(0, 10), paymentMethod: item.paymentMethod, reference: item.reference, notes: item.notes }); }}>تصحيح</Button>
                        )}
                        {canCancel && (item.status === 'مرحّل' || item.status === 'معتمد') && (
                          <Button size="small" color="warning" onClick={() => setResolutionTarget(item)}>معالجة الدفعة</Button>
                        )}
                        {canCancel && item.status !== 'ملغى' && item.status !== 'مرحّل' && item.status !== 'معتمد' && (
                          <Button size="small" color="error" onClick={() => void remove('supplier-payment', item.id, item.status)} startIcon={<IconTrash size={15} />}>إلغاء</Button>
                        )}
                        <Chip size="small" label={item.status} color={item.status === 'معتمد' || item.status === 'مرحّل' ? 'success' : item.status === 'ملغى' ? 'default' : 'warning'} variant="outlined" />
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              ))
          )}
          <HistoricalAccountDetails type="suppliers" id={id} projectId={isEmbedded ? fixedProjectId : undefined} kind={tab === 0 ? 'works' : 'settlements'}
            emptyText={tab === 0 && !supplies.length ? 'لا توجد توريدات.' : tab === 1 && !payments.length ? 'لا توجد مدفوعات.' : undefined} />
        </MainCard>
        </Box>
      )}
      {tab === 2 && (
        <Grid container spacing={2} sx={{ mt: 0.5 }}>
          <Grid size={{ xs: 12, md: 6 }}>
            <MainCard title="تسجيل توريدة">
              <Box component="form" onSubmit={submitSupply}>
                <Stack spacing={2}>
                  <FormControl fullWidth required disabled={isEmbedded}>
                    <InputLabel>المشروع</InputLabel>
                    <Select value={supply.projectId} label="المشروع" onChange={(e) => setSupply({ ...supply, projectId: e.target.value })}>
                      {projects.map((p) => (
                        <MenuItem key={p.id} value={p.id}>
                          {p.name}
                        </MenuItem>
                      ))}
                    </Select>
                  </FormControl>
                  <TextField
                    label="نوع التوريد"
                    value={supply.supplyType}
                    onChange={(e) => setSupply({ ...supply, supplyType: e.target.value })}
                  />
                  <TextField
                    required
                    label="اسم البند"
                    value={supply.itemName}
                    onChange={(e) => setSupply({ ...supply, itemName: e.target.value })}
                  />
                  <Grid container spacing={1}>
                    <Grid size={{ xs: 4 }}>
                      <TextField label="الوحدة" value={supply.unit} onChange={(e) => setSupply({ ...supply, unit: e.target.value })} />
                    </Grid>
                    <Grid size={{ xs: 4 }}>
                      <TextField
                        required
                        type="number" inputProps={{ step: 'any' }}
                        label="الكمية"
                        value={supply.quantity}
                        onChange={(e) => setSupply({ ...supply, quantity: e.target.value })}
                      />
                    </Grid>
                    <Grid size={{ xs: 4 }}>
                      <TextField
                        required
                        type="number" inputProps={{ step: 'any' }}
                        label="سعر الوحدة"
                        value={supply.unitPrice}
                        onChange={(e) => setSupply({ ...supply, unitPrice: e.target.value })}
                      />
                    </Grid>
                  </Grid>
                  <TextField
                    type="date"
                    label="تاريخ التوريد"
                    value={supply.supplyDate}
                    onChange={(e) => setSupply({ ...supply, supplyDate: e.target.value })}
                    InputLabelProps={{ shrink: true }}
                  />
                  <TextField
                    label="رقم الفاتورة"
                    value={supply.invoiceNumber}
                    onChange={(e) => setSupply({ ...supply, invoiceNumber: e.target.value })}
                  />
                  {duplicateInvoice && <Alert severity="error">رقم الفاتورة مستخدم بالفعل في توريدة سابقة لهذا المورد. راجع الرقم قبل الحفظ.</Alert>}
                  <Alert severity="info">إجمالي التوريدة المحسوب: <strong>{fmt(supplyTotal)}</strong></Alert>
                  <TextField label="ملاحظات" value={supply.notes} onChange={(e) => setSupply({ ...supply, notes: e.target.value })} />
                  <Button component="label" variant="outlined" startIcon={<IconReceipt size={17} />}>
                    {supplyAttachment ? `المرفق: ${supplyAttachment.name}` : 'إرفاق فاتورة التوريدة'}
                    <input
                      hidden
                      type="file"
                      accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx"
                      onChange={(e) => { if (e.target.files?.length) void supplyDraft.select(Array.from(e.target.files)); e.currentTarget.value = ''; }}
                    />
                  </Button>
                  <EmgAttachmentQualityControl
                    preserveOriginal={supplyDraft.originalQuality}
                    onChange={supplyDraft.changeQuality}
                    attachment={supplyDraft.entries[0]?.result}
                    preparing={supplyDraft.preparing}
                    onClear={supplyAttachment ? () => supplyDraft.reset() : undefined}
                    disabled={saving}
                  />
                  <Button type="submit" disabled={saving || supplyDraft.preparing || duplicateInvoice || supplyTotal <= 0} variant="contained" startIcon={<IconPlus size={18} />}>
                    حفظ التوريدة
                  </Button>
                </Stack>
              </Box>
            </MainCard>
          </Grid>
          <Grid size={{ xs: 12, md: 6 }}>
            <MainCard title="تسجيل دفعة">
              <Box component="form" onSubmit={submitPayment}>
                <Stack spacing={2}>
                  <FormControl fullWidth disabled={isEmbedded}>
                    <InputLabel>المشروع</InputLabel>
                    <Select
                      value={payment.projectId}
                      label="المشروع"
                      onChange={(e) => setPayment({ ...payment, projectId: e.target.value, supplyId: '', sourceKey: '' })}
                    >
                      {!isEmbedded && <MenuItem value="">كل المشاريع</MenuItem>}
                      {projects.map((p) => (
                        <MenuItem key={p.id} value={p.id}>
                          {p.name}
                        </MenuItem>
                      ))}
                    </Select>
                  </FormControl>
                  <FormControl fullWidth>
                    <InputLabel>التوريدة أو الالتزام التخصصي</InputLabel>
                    <Select
                      value={payment.sourceKey || (payment.supplyId ? `supply:${payment.supplyId}` : '')}
                      label="التوريدة أو الالتزام التخصصي"
                      onChange={(e) => {
                        const val = String(e.target.value);
                        if (val.startsWith('source:')) {
                          const [, sType, sId] = val.split(':');
                          const ob = obligations.find((o) => o.sourceEntityType === sType && o.sourceEntityId === Number(sId));
                          setPayment({
                            ...payment,
                            supplyId: '',
                            sourceKey: val,
                            projectId: ob ? String(ob.projectId) : payment.projectId
                          });
                        } else if (val.startsWith('supply:')) {
                          const supId = val.slice(7);
                          const selected = supplies.find((item) => item.id === Number(supId));
                          setPayment({
                            ...payment,
                            supplyId: supId,
                            sourceKey: '',
                            projectId: selected ? String(selected.projectId) : payment.projectId
                          });
                        } else {
                          setPayment({ ...payment, supplyId: '', sourceKey: '' });
                        }
                      }}
                    >
                      <MenuItem value="">بدون تحديد</MenuItem>
                      {obligations
                        .filter((o) => o.remainingAmount > 0 && (!payment.projectId || o.projectId === Number(payment.projectId)))
                        .map((o) => (
                          <MenuItem key={`source:${o.sourceEntityType}:${o.sourceEntityId}`} value={`source:${o.sourceEntityType}:${o.sourceEntityId}`}>
                            {o.sectionName} #{o.sourceEntityId} · {o.description} (متبقي {fmt(o.remainingAmount)})
                          </MenuItem>
                        ))}
                      {supplies
                        .filter((s) => !payment.projectId || s.projectId === Number(payment.projectId))
                        .map((s) => (
                          <MenuItem key={`supply:${s.id}`} value={`supply:${s.id}`}>
                            توريدة: {s.itemName} · {fmt(s.totalAmount)}
                          </MenuItem>
                        ))}
                    </Select>
                  </FormControl>
                  <TextField
                    required
                    type="number" inputProps={{ step: 'any' }}
                    label="قيمة الدفعة"
                    value={payment.amount}
                    onChange={(e) => setPayment({ ...payment, amount: e.target.value })}
                  />
                  {paymentWarning && <Alert severity="warning">{paymentWarning}</Alert>}
                  <FormControl fullWidth required>
                    <InputLabel>مصدر الدفع</InputLabel>
                    <Select
                      value={payment.paymentSource}
                      label="مصدر الدفع"
                      onChange={(e) => setPayment({ ...payment, paymentSource: e.target.value })}
                    >
                      <MenuItem value="مكتب">دفع من المكتب</MenuItem>
                      <MenuItem value="مالك مباشر">دفع مباشر من المالك</MenuItem>
                      <MenuItem value="مهندس">عهدة مهندس</MenuItem>
                    </Select>
                  </FormControl>
                  {payment.paymentSource === 'مهندس' && <PayingCustodian projectId={Number(payment.projectId)} value={payingId} change={setPayingId} />}
                  <TextField
                    label="طريقة الدفع"
                    value={payment.paymentMethod}
                    onChange={(e) => setPayment({ ...payment, paymentMethod: e.target.value })}
                  />
                  <TextField
                    type="date"
                    label="تاريخ الدفع"
                    value={payment.paymentDate}
                    onChange={(e) => setPayment({ ...payment, paymentDate: e.target.value })}
                    InputLabelProps={{ shrink: true }}
                  />
                  <TextField
                    label="المرجع"
                    value={payment.reference}
                    onChange={(e) => setPayment({ ...payment, reference: e.target.value })}
                  />
                  {duplicatePaymentReference && <Alert severity="warning">مرجع التحويل أو الإيصال مستخدم بالفعل في دفعة سابقة لهذا المورد. راجع العملية قبل الحفظ.</Alert>}
                  <TextField label="ملاحظات" value={payment.notes} onChange={(e) => setPayment({ ...payment, notes: e.target.value })} />
                  <Button component="label" variant="outlined" startIcon={<IconReceipt size={17} />}>
                    {paymentAttachment ? `المرفق: ${paymentAttachment.name}` : 'إرفاق إيصال الدفع'}
                    <input
                      hidden
                      type="file"
                      accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx"
                      onChange={(e) => { if (e.target.files?.length) void paymentDraft.select(Array.from(e.target.files)); e.currentTarget.value = ''; }}
                    />
                  </Button>
                  <EmgAttachmentQualityControl
                    preserveOriginal={paymentDraft.originalQuality}
                    onChange={paymentDraft.changeQuality}
                    attachment={paymentDraft.entries[0]?.result}
                    preparing={paymentDraft.preparing}
                    onClear={paymentAttachment ? () => paymentDraft.reset() : undefined}
                    disabled={saving}
                  />
                  <Button type="submit" disabled={saving || paymentDraft.preparing} variant="contained" color="success" startIcon={<IconCash size={18} />}>
                    حفظ الدفعة
                  </Button>
                </Stack>
              </Box>
            </MainCard>
          </Grid>
        </Grid>
      )}
      <Dialog open={Boolean(workflowTarget)} onClose={() => !workflowBusy && setWorkflowTarget(null)} fullWidth maxWidth="sm" aria-labelledby="supplier-workflow-title">
        <DialogTitle id="supplier-workflow-title">{workflowTarget?.type === 'supplier-payment' ? 'تعديل دفعة المورد' : 'تصحيح التوريدة'}</DialogTitle>
        <DialogContent dividers>
          <Stack spacing={2}>
            {workflowError && <Alert severity="error">{workflowError}</Alert>}
            {!workflowAudit && !workflowError && workflowTarget?.type === 'supplier-supply' && <CircularProgress size={24} aria-label="تحميل بيانات التصحيح" />}
            {workflowError && <Alert severity="warning">تعذر تحميل سجل الإجراءات. يمكنك متابعة التصحيح.</Alert>}
            {workflowTarget && (
              <>
                {workflowAudit && <Typography fontWeight={700}>الحالة الحالية: {workflowAudit.status}</Typography>}
                {workflowAudit?.rejectionReason && <Alert severity="warning">سبب الرفض: {workflowAudit.rejectionReason}</Alert>}
                {workflowAudit && workflowAudit.blockingChecks.length > 0 && <Alert severity="warning">{workflowAudit.blockingChecks.join('، ')}</Alert>}
                {workflowAudit?.warnings.map(warning => <Typography key={warning} variant="body2" color="text.secondary">{warning}</Typography>)}
                {paymentCorrection && workflowTarget?.type === 'supplier-payment' && (
                  <Stack component="form" id="supplier-payment-correction" spacing={1.5} onSubmit={savePaymentCorrection}>
                    <TextField required type="number" inputProps={{ step: 'any' }} label="قيمة الدفع" value={paymentCorrection.amount} onChange={event => setPaymentCorrection({ ...paymentCorrection, amount: event.target.value })} />
                    <TextField required type="date" label="تاريخ الدفع" value={paymentCorrection.paymentDate} onChange={event => setPaymentCorrection({ ...paymentCorrection, paymentDate: event.target.value })} InputLabelProps={{ shrink: true }} />
                    <TextField label="طريقة الدفع" value={paymentCorrection.paymentMethod} onChange={event => setPaymentCorrection({ ...paymentCorrection, paymentMethod: event.target.value })} />
                    <TextField label="المرجع" value={paymentCorrection.reference} onChange={event => setPaymentCorrection({ ...paymentCorrection, reference: event.target.value })} />
                    <TextField label="ملاحظات" value={paymentCorrection.notes} onChange={event => setPaymentCorrection({ ...paymentCorrection, notes: event.target.value })} />
                  </Stack>
                )}
                {correction && workflowTarget?.type === 'supplier-supply' && (
                  <Stack component="form" id="supplier-supply-correction" spacing={1.5} onSubmit={saveCorrection}>
                    {([
                      ['itemName', 'بيان التوريدة'], ['supplyType', 'نوع التوريد'], ['unit', 'الوحدة'],
                      ['quantity', 'الكمية'], ['unitPrice', 'سعر الوحدة'], ['invoiceNumber', 'رقم الفاتورة']
                    ] as const).map(([field, label]) => (
                      <TextField key={field} label={label} value={correction[field]} required={field === 'itemName' || field === 'unit'}
                        onChange={event => setCorrection({ ...correction, [field]: event.target.value })} />
                    ))}
                  </Stack>
                )}
                {!correction && !paymentCorrection && <Typography color="text.secondary">لا توجد بيانات تصحيح متاحة.</Typography>}
              </>
            )}
          </Stack>
        </DialogContent>
        <DialogActions sx={{ flexWrap: 'wrap', gap: 1 }}>
          <Button onClick={() => setWorkflowTarget(null)} disabled={workflowBusy}>إغلاق</Button>
          {correction &&
            <Button type="submit" form="supplier-supply-correction" variant="contained" disabled={workflowBusy}>حفظ التصحيح</Button>}
          {paymentCorrection && <Button type="submit" form="supplier-payment-correction" variant="contained" disabled={workflowBusy}>حفظ التعديل</Button>}
          {workflowTarget?.type === 'supplier-supply' && !correction && <Button disabled={workflowBusy} onClick={() => { const { itemName, supplyType, unit, quantity, unitPrice, invoiceNumber } = workflowTarget.supply; setCorrection({ itemName, supplyType, unit, quantity: String(quantity), unitPrice: String(unitPrice), invoiceNumber }); }}>فتح نموذج التصحيح</Button>}
        </DialogActions>
      </Dialog>
      <Dialog open={Boolean(attachmentTarget)} onClose={() => setAttachmentTarget(null)} fullWidth maxWidth="md">
        <DialogTitle>{attachmentTarget?.title}</DialogTitle>
        <DialogContent dividers>
          {attachmentTarget && (
            <AttachmentGallery
              entityType={attachmentTarget.type}
              entityId={attachmentTarget.id}
              title="مستندات العملية"
              onMessage={setMessage}
            />
          )}
        </DialogContent>
      </Dialog>
      {resolutionTarget && (
        <FinancialResolutionDialog
          open={Boolean(resolutionTarget)}
          onClose={() => setResolutionTarget(null)}
          entityType="supplier-payment"
          entityId={resolutionTarget.id}
          projectId={resolutionTarget.projectId}
          paymentAmount={resolutionTarget.amount}
          currency="EGP"
          partyLabel="المورد"
          targetEntityType="supplier-supply"
          targetEntityLabel="التوريدة"
          eligibleTargets={eligibleReallocationSupplies}
          onSuccess={handleResolutionSuccess}
        />
      )}
      <Dialog open={Boolean(creditConsumeTarget)} onClose={() => !saving && setCreditConsumeTarget(null)} fullWidth maxWidth="sm">
        <Box component="form" onSubmit={saveCreditConsumption}>
          <DialogTitle>تطبيق رصيد متاح لدى المورد على توريدة</DialogTitle>
          <DialogContent dividers>
            <Stack spacing={2}>
              <Alert severity="info">
                الرصيد المتاح لدى المورد: <strong>{fmt(creditConsumeTarget?.remainingAmount ?? 0)}</strong>. تطبيق الرصيد لا يُسجل كدفعة
                نقدية جديدة.
              </Alert>
              {eligibleCreditSupplies.length === 0 ? (
                <Alert severity="warning">لا توجد توريدة مؤهلة في نفس المشروع برصيد متبقٍ لتطبيق هذا الرصيد عليها.</Alert>
              ) : (
                <FormControl fullWidth required>
                  <InputLabel>التوريدة المستهدفة</InputLabel>
                  <Select
                    label="التوريدة المستهدفة"
                    value={creditConsumeForm.supplyId}
                    onChange={(e) => {
                      const nextId = String(e.target.value);
                      const chosen = eligibleCreditSupplies.find((s) => String(s.id) === nextId);
                      const suggested = chosen && creditConsumeTarget ? Math.min(creditConsumeTarget.remainingAmount, chosen.remainingAmount) : creditConsumeTarget?.remainingAmount ?? 0;
                      setCreditConsumeForm((prev) => ({ ...prev, supplyId: nextId, amount: String(Math.round(suggested * 100) / 100) }));
                    }}
                  >
                    {eligibleCreditSupplies.map((s) => (
                      <MenuItem key={s.id} value={String(s.id)}>
                        {s.itemName} — المتبقي: {fmt(s.remainingAmount)}
                      </MenuItem>
                    ))}
                  </Select>
                </FormControl>
              )}
              <TextField
                required
                fullWidth
                type="number"
                label="المبلغ المستخدم"
                value={creditConsumeForm.amount}
                onChange={(e) => setCreditConsumeForm((prev) => ({ ...prev, amount: e.target.value }))}
                inputProps={{
                  min: 0.01,
                  max: Math.min(creditConsumeTarget?.remainingAmount ?? 0, selectedCreditSupply?.remainingAmount ?? (creditConsumeTarget?.remainingAmount ?? 0)),
                  step: '0.01'
                }}
              />
              {creditConsumeTarget && Number(creditConsumeForm.amount) > 0 && (
                <Alert severity="success">
                  الرصيد المتبقي بعد التطبيق:{' '}
                  <strong>{fmt(Math.max(0, creditConsumeTarget.remainingAmount - Number(creditConsumeForm.amount)))}</strong>
                  {selectedCreditSupply
                    ? ` · المتبقي على التوريدة: ${fmt(Math.max(0, selectedCreditSupply.remainingAmount - Number(creditConsumeForm.amount)))}`
                    : ''}
                </Alert>
              )}
              <TextField
                required
                fullWidth
                multiline
                minRows={2}
                label="السبب"
                value={creditConsumeForm.reason}
                onChange={(e) => setCreditConsumeForm((prev) => ({ ...prev, reason: e.target.value }))}
              />
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setCreditConsumeTarget(null)} disabled={saving}>تراجع</Button>
            <Button
              type="submit"
              variant="contained"
              disabled={
                saving ||
                !selectedCreditSupply ||
                !creditConsumeForm.reason.trim() ||
                Number(creditConsumeForm.amount) <= 0 ||
                Number(creditConsumeForm.amount) > Math.min(creditConsumeTarget?.remainingAmount ?? 0, selectedCreditSupply.remainingAmount)
              }
            >
              تأكيد تطبيق الرصيد
            </Button>
          </DialogActions>
        </Box>
      </Dialog>
      <Dialog open={Boolean(supplyResolutionTarget)} onClose={() => !saving && setSupplyResolutionTarget(null)} fullWidth maxWidth="sm">
        <Box component="form" onSubmit={saveSupplyResolution}>
          <DialogTitle>إلغاء التوريدة وحل الالتزام المالي</DialogTitle>
          <DialogContent dividers><Stack spacing={2}>
            <Alert severity="info">أدخل ما حدث فعليًا للمبالغ المدفوعة على هذه التوريدة؛ لن يُنشئ هذا الإجراء تمويلًا جديدًا.</Alert>
            <TextField label="مبلغ استردّه المكتب فعليًا" type="number" inputProps={{ min: 0, step: '0.01' }} value={supplyResolution.refund} onChange={event => setSupplyResolution({ ...supplyResolution, refund: event.target.value })} />
            <TextField label="رصيد متبقٍ لدى المورد" type="number" inputProps={{ min: 0, step: '0.01' }} value={supplyResolution.credit} onChange={event => setSupplyResolution({ ...supplyResolution, credit: event.target.value })} />
            <TextField required multiline minRows={2} label="سبب الإلغاء والحل المالي" value={supplyResolution.reason} onChange={event => setSupplyResolution({ ...supplyResolution, reason: event.target.value })} />
          </Stack></DialogContent>
          <DialogActions><Button onClick={() => setSupplyResolutionTarget(null)} disabled={saving}>تراجع</Button><Button type="submit" variant="contained" disabled={saving || !supplyResolution.reason.trim()}>تأكيد الحل المالي</Button></DialogActions>
        </Box>
      </Dialog>
      <ConfirmDialog
        open={Boolean(pendingDelete)}
        title="إلغاء الحركة بالكامل"
        message="سيتم إلغاء الحركة وعكس جميع آثارها المحاسبية والارتباطات الخاصة بها تلقائياً."
        confirmLabel="إلغاء الحركة بالكامل"
        requireReason
        loading={saving}
        impactTarget={pendingDelete ? { entityType: pendingDelete.type, entityId: pendingDelete.entityId } : null}
        onCancel={() => !saving && setPendingDelete(null)}
        onConfirm={async (reason, stateVersion) => {
          const target = pendingDelete;
          if (!target || !reason?.trim()) return;
          setSaving(true);
          try {
            await deleteEmgTransaction(target.type, target.entityId, reason.trim(), stateVersion);
            setPendingDelete(null);
            setDeleteReason('');
            setMessage({ severity: 'success', text: 'تم إلغاء الحركة وعكس جميع آثارها المحاسبية والارتباطات الخاصة بها تلقائياً.' });
            await invalidateEmgFinancialCaches().catch(() => undefined);
            load(true);
          } catch (e: any) {
            setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر إلغاء الحركة.' });
          } finally {
            setSaving(false);
          }
        }}
      />
    </Box>
  );
}
import PayingCustodian from '../PayingCustodian';
