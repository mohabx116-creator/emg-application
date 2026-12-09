import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { invalidateEmgFinancialCaches, useEmgProjectsCache } from 'hooks/useEmgData';
import { FormEvent, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { getAllocationTargets, type AllocationTarget } from 'api/allocationTargets';
import { Link, useNavigate, useParams } from 'react-router-dom';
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
  TextField,
  Typography
} from '@mui/material';
import { IconArrowRight, IconDownload, IconEdit, IconEye, IconFile, IconPlus, IconTrash } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  allocateEmgAdvance,
  cancelEmgAdvanceAllocation,
  correctEmgAdvanceAllocation,
  correctEmgTransaction,
  deleteEmgTransaction,
  downloadEmgAttachment,
  EmgAdvance,
  EmgAdvanceAllocation,
  EmgAttachment,
  getEmgAdvance,
  getEmgAdvanceAllocations,
  previewEmgTransaction,
  getEmgAttachmentPreviewUrl,
  getEmgAttachments,
  uploadEmgAttachment
} from 'api/emg';
import useAuth from 'hooks/useAuth';

const money = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });

const FINISHING_ALLOCATION_CATEGORIES = ['الموقع', 'الجبس', 'السباكة', 'الكهرباء', 'المحارة', 'الأرضيات', 'العزل', 'المقاول', 'المكتب'];
const STRUCTURAL_ALLOCATION_CATEGORIES = ['الموقع', 'العرب', 'المقاول', 'المحطة', 'الحديد', 'المباني', 'المحارة', 'العزل', 'الكهرباء', 'السباكة', 'المكتب'];
const ALL_ALLOCATION_CATEGORIES = ['الموقع', 'العرب', 'المقاول', 'المحطة', 'الحديد', 'المباني', 'المحارة', 'العزل', 'الكهرباء', 'السباكة', 'الجبس', 'الأرضيات', 'المكتب'];

function formatReceivingCustody(advance: EmgAdvance) {
  if (advance.receivingCustody === 'office') {
    return advance.receivingCustodyBasis === 'policy_default' ? 'عهدة المكتب (افتراضي)' : 'عهدة المكتب';
  }
  if (advance.receivingCustody === 'engineer') {
    return advance.receivingCustodianId ? `عهدة المهندس #${advance.receivingCustodianId}` : 'عهدة المهندس';
  }
  return 'غير محدد المستلم';
}

export default function AdvanceDetails() {
  const navigate = useNavigate();
  const { advanceId } = useParams();
  const id = Number(advanceId);
  const { user } = useAuth();
  const { data: projects = [] } = useEmgProjectsCache(true);
  const canEdit = !!user?.permissions?.includes('transactions.correct');
  const canDelete = !!user?.permissions?.includes('transactions.cancel');
  const editLock = useRef(false);
  const canAllocate = user?.permissions?.includes('advances.allocate');
  const [advance, setAdvance] = useState<EmgAdvance | null>(null);
  const project = useMemo(() => (advance ? projects.find((p) => p.id === advance.projectId) ?? null : null), [projects, advance]);
  const eligibleCategories = useMemo(() => {
    if (project?.projectType === 'Finishing') return FINISHING_ALLOCATION_CATEGORIES;
    if (project?.projectType === 'Structural') return STRUCTURAL_ALLOCATION_CATEGORIES;
    return ALL_ALLOCATION_CATEGORIES;
  }, [project?.projectType]);
  const fmt = (value: number) => `${money.format(value)} ${advance?.currency ?? 'EGP'}`;
  const sequence = useRef(0);
  const [loadError, setLoadError] = useState(false);
  const [targets, setTargets] = useState<AllocationTarget[]>([]);
  const [allocations, setAllocations] = useState<EmgAdvanceAllocation[]>([]);
  const [attachments, setAttachments] = useState<EmgAttachment[]>([]);
  const [targetType, setTargetType] = useState('movement');
  const [targetId, setTargetId] = useState('');
  const [accountCategory, setAccountCategory] = useState('الموقع');
  const [amount, setAmount] = useState('');
  const [notes, setNotes] = useState('');
  const [message, setMessage] = useState<{ severity: 'success' | 'error'; text: string } | null>(null);
  const [saving, setSaving] = useState(false);
  const [previewFile, setPreviewFile] = useState<EmgAttachment | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const draft = useAttachmentPreparation(String(id));
  const [uploading, setUploading] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [allocationEdit, setAllocationEdit] = useState<{ id: number; amount: string; accountCategory: string; notes: string } | null>(null);
  const [allocationCancel, setAllocationCancel] = useState<EmgAdvanceAllocation | null>(null);
  const [allocationCancelReason, setAllocationCancelReason] = useState('');
  const [editForm, setEditForm] = useState({ clientName: '', payerName: '', amount: '', paymentDate: '', paymentMethod: '', reference: '', notes: '' });
  const load = useCallback(async () => {
    const current = ++sequence.current;
    setLoadError(false);
    try {
      const [receipt, rows, files, available] = await Promise.all([
        getEmgAdvance(id), getEmgAdvanceAllocations(id), getEmgAttachments('advance-payment', id).catch(() => []),
        canAllocate ? getAllocationTargets(id).catch(() => null) : Promise.resolve([])
      ]);
      if (sequence.current !== current) return;
      setAdvance(receipt);
      setAllocations(rows);
      setAttachments(files);
      setTargets(available ?? []);
      if (!receipt) setLoadError(true);
      if (!available) setMessage({ severity: 'error', text: 'تعذر تحميل الحركات والمدفوعات المتاحة للتخصيص.' });
    } catch {
      if (sequence.current === current) { setLoadError(true); setAdvance(null); }
    }
  }, [id, canAllocate]);
  useEffect(() => {
    setAdvance(null);
    setTargetId('');
    setTargets([]);
    setMessage(null);
    if (Number.isInteger(id)) void load();
    return () => { sequence.current += 1; };
  }, [id, load]);
  const selectedTarget = targets.find(item => item.kind === targetType && item.id === Number(targetId));
  const targetRemaining = selectedTarget?.remaining ?? null;
  const allocationAmount = Number(amount);
  const targetWarning = targetRemaining !== null && Number.isFinite(allocationAmount) && allocationAmount > targetRemaining
    ? `قيمة التخصيص أكبر من المتبقي على المستهدف بمقدار ${fmt(allocationAmount - targetRemaining)}.`
    : null;
  const availableAdvance = advance?.unallocatedAmount ?? 0;
  const advanceWarning = Number.isFinite(allocationAmount) && allocationAmount > availableAdvance
    ? `هذا التخصيص سيتجاوز المتاح في الدفعة بمقدار ${fmt(allocationAmount - availableAdvance)}. اختر مبلغًا ضمن المتبقي على الإيصال.`
    : null;
  const canSubmitAllocation = Number.isFinite(allocationAmount) && allocationAmount > 0 && !targetWarning && !advanceWarning &&
    (targetType === 'category' || !!selectedTarget);
  useEffect(() => () => { if (previewUrl) URL.revokeObjectURL(previewUrl); }, [previewUrl]);
  const previewSequence = useRef(0);
  useEffect(() => () => { previewSequence.current += 1; }, [id]);
  const closePreview = () => {
    previewSequence.current += 1;
    if (previewUrl) URL.revokeObjectURL(previewUrl);
    setPreviewUrl(null);
    setPreviewFile(null);
  };
  const openPreview = async (file: EmgAttachment) => {
    closePreview();
    const request = previewSequence.current;
    setPreviewFile(file);
    setPreviewLoading(true);
    try {
      const url = await getEmgAttachmentPreviewUrl(file.id);
      if (request === previewSequence.current) setPreviewUrl(url);
      else URL.revokeObjectURL(url);
    } catch {
      if (request !== previewSequence.current) return;
      setMessage({ severity: 'error', text: 'تعذر عرض المرفق.' });
      setPreviewFile(null);
    } finally {
      if (request === previewSequence.current) setPreviewLoading(false);
    }
  };
  const isImage = previewFile?.contentType.startsWith('image/') ?? false;
  const isPdf = previewFile?.contentType === 'application/pdf' || previewFile?.originalFileName.toLowerCase().endsWith('.pdf');

  const uploadAttachment = async (file: File) => {
    setUploading(true);
    setMessage(null);
    try {
      const [prepared] = await draft.select([file]);
      if (!prepared) return;
      await uploadEmgAttachment('advance-payment', id, prepared.file, { prepared: true });
      setMessage({ severity: 'success', text: 'تم رفع مرفق الدفعة بنجاح.' });
      await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.message || 'تعذر رفع مرفق الدفعة.' });
    } finally {
      setUploading(false);
    }
  };
  const openEdit = () => { if (!advance) return; setMessage(null); setEditForm({ clientName: advance.clientName, payerName: advance.payerName, amount: String(advance.amount), paymentDate: advance.paymentDate?.slice(0, 10) ?? '', paymentMethod: advance.paymentMethod, reference: advance.reference || '', notes: advance.notes || '' }); setEditOpen(true); };
  const saveEdit = async (event: FormEvent) => { event.preventDefault(); if (!canEdit || editLock.current) return; editLock.current = true; setSaving(true); try {
    const values = { ClientName: editForm.clientName, PayerName: editForm.payerName, Amount: Number(editForm.amount), PaymentDate: editForm.paymentDate, PaymentMethod: editForm.paymentMethod, Reference: editForm.reference, Notes: editForm.notes };
    const preview = await previewEmgTransaction('advance-payment', id, values);
    if (preview.requiresResolution && preview.blockingDependencies.length > 0) {
      throw new Error(preview.blockingDependencies.join(' — '));
    }
    await correctEmgTransaction('advance-payment', id, values, 'تصحيح مباشر لإيصال الدفعة', preview.stateVersion);
    setEditOpen(false); setMessage({ severity: 'success', text: 'تم حفظ تصحيح الدفعة وتحديث المبلغ المتاح للتخصيص.' }); await invalidateEmgFinancialCaches().catch(() => undefined); await load();
  } catch (error: any) { setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر تصحيح الدفعة.' }); } finally { editLock.current = false; setSaving(false); } };
  const [confirmRemoveOpen, setConfirmRemoveOpen] = useState(false);
  const [removeReason, setRemoveReason] = useState('');
  const remove = () => { if (!canDelete) return; setRemoveReason(''); setConfirmRemoveOpen(true); };
  const confirmRemove = async () => { if (!canDelete || !removeReason.trim()) return; setSaving(true); try { await deleteEmgTransaction('advance-payment', id, removeReason.trim()); setConfirmRemoveOpen(false); await invalidateEmgFinancialCaches().catch(() => undefined); navigate(advance ? `/emg/projects/${advance.projectId}/advances` : '/emg/advances'); } catch (error: any) { setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء الدفعة. قد توجد تخصيصات مرتبطة بها.' }); } finally { setSaving(false); } };
  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (!canSubmitAllocation) {
      setMessage({ severity: 'error', text: targetWarning || advanceWarning || 'اختر هدفًا متاحًا وأدخل مبلغًا موجبًا.' });
      return;
    }
    setSaving(true);
    try {
      await allocateEmgAdvance(id, {
        siteMovementId: targetType === 'movement' ? Number(targetId) : null,
        supplierPaymentId: targetType === 'supplier' ? Number(targetId) : null,
        accountCategory,
        amount: Number(amount),
        notes
      });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      setMessage({ severity: 'success', text: 'تم حفظ التخصيص التمويلي وتحديث السعة المتاحة.' });
      setTargetId('');
      setAmount('');
      setNotes('');
      await load();
    } catch (e: any) {
      setMessage({ severity: 'error', text: e?.response?.data?.message || e?.message || 'تعذر حفظ التخصيص التمويلي؛ تم تحديث الأرصدة المتاحة.' });
      await load();
    } finally {
      setSaving(false);
    }
  };
  const saveAllocationEdit = async (event: FormEvent) => {
    event.preventDefault();
    if (!allocationEdit || !allocationEdit.notes.trim()) {
      setMessage({ severity: 'error', text: 'سبب تصحيح التخصيص التمويلي مطلوب.' });
      return;
    }
    setSaving(true);
    try {
      await correctEmgAdvanceAllocation(id, allocationEdit.id, { amount: Number(allocationEdit.amount), accountCategory: allocationEdit.accountCategory, notes: allocationEdit.notes.trim() });
      setAllocationEdit(null); setMessage({ severity: 'success', text: 'تم تصحيح التخصيص التمويلي وتحديث السعة المتاحة.' }); await invalidateEmgFinancialCaches().catch(() => undefined); await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر تصحيح التخصيص التمويلي؛ تم تحديث السعة المتاحة.' });
      await load();
    }
    finally { setSaving(false); }
  };
  const confirmAllocationCancel = async () => {
    if (!allocationCancel || !allocationCancelReason.trim()) return;
    setSaving(true);
    try {
      await cancelEmgAdvanceAllocation(id, allocationCancel.id, allocationCancelReason.trim());
      setAllocationCancel(null); setAllocationCancelReason(''); setMessage({ severity: 'success', text: 'تم إلغاء التخصيص التمويلي وتحرير السعة المتاحة دون أي حركة نقدية.' }); await invalidateEmgFinancialCaches().catch(() => undefined); await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء التخصيص التمويلي.' });
      await load();
    }
    finally { setSaving(false); }
  };
  if (loadError) return <Alert severity="error">تعذر تحميل تفاصيل الدفعة أو لا تملك صلاحية الوصول إليها.</Alert>;
  if (!advance)
    return (
      <Box sx={{ p: 4 }}>
        <Typography>جاري تحميل تفاصيل الدفعة...</Typography>
      </Box>
    );
  return (
    <Box sx={{ pb: 4 }}>
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        justifyContent="space-between"
        alignItems={{ xs: 'flex-start', sm: 'center' }}
        spacing={2}
        sx={{ mb: 2 }}
      >
        <Box>
          <Typography variant="h2">تفاصيل الدفعة تحت الحساب</Typography>
          <Typography color="text.secondary">
            {advance.projectName} · الدافع: {advance.payerName || 'غير محدد'}
          </Typography>
        </Box>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {canEdit && <Button onClick={openEdit} variant="outlined" startIcon={<IconEdit size={17} />}>تعديل</Button>}
          {canDelete && <Button onClick={() => void remove()} color="error" variant="outlined" startIcon={<IconTrash size={17} />}>إلغاء الدفعة</Button>}
          <Button component={Link} to={`/emg/projects/${advance.projectId}`} variant="outlined" color="secondary">تفاصيل المشروع</Button>
          <Button component={Link} to={`/emg/projects/${advance.projectId}/advances`} endIcon={<IconArrowRight size={18} />} variant="outlined" sx={{ gap: 0.75 }}>كل الدفعات</Button>
        </Stack>
      </Stack>
      <Card sx={{ mb: 2 }}>
        <CardContent>
          <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1.5}>
            <Box>
              <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 0.5 }}>
                <Typography fontWeight={700}>حالة الدفعة: {advance.status}</Typography>
                <Chip size="small" label={formatReceivingCustody(advance)} color={advance.receivingCustody === 'office' ? 'primary' : advance.receivingCustody === 'engineer' ? 'secondary' : 'warning'} variant="outlined" sx={{ fontWeight: 700 }} />
                {advance.reference && <Chip size="small" label={`المرجع: ${advance.reference}`} variant="outlined" />}
                {advance.paymentDate && <Chip size="small" label={new Date(advance.paymentDate).toLocaleDateString('ar-EG-u-nu-latn')} variant="outlined" />}
              </Stack>
              <Typography variant="body2" color="text.secondary">تُسجّل الدفعة مباشرة، والتخصيص التمويلي ينسب سعتها لبنود أو مستهدفات المشروع دون إنشاء دفعة جديدة أو حركة نقدية إضافية.</Typography>
            </Box>
          </Stack>
        </CardContent>
      </Card>
      {message && (
        <Alert severity={message.severity} sx={{ mb: 2 }}>
          {message.text}
        </Alert>
      )}
      <MainCard>
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={3}>
          <Box>
            <Typography color="text.secondary">قيمة الدفعة</Typography>
            <Typography variant="h3">{fmt(advance.amount)}</Typography>
          </Box>
          <Box>
            <Typography color="text.secondary">المبلغ المخصص</Typography>
            <Typography variant="h3" color="primary">
              {fmt(advance.allocatedAmount)}
            </Typography>
          </Box>
          <Box>
            <Typography color="text.secondary">المتاح للتخصيص</Typography>
            <Typography variant="h3" color="success.main">
              {fmt(advance.unallocatedAmount)}
            </Typography>
          </Box>
          <Box>
            <Typography color="text.secondary">زيادة التخصيص</Typography>
            <Typography variant="h3" color="error.main">
              {fmt(advance.dueFromPayer)}
            </Typography>
          </Box>
        </Stack>
      </MainCard>
      {canAllocate && (
        <Card component="form" onSubmit={submit} sx={{ mt: 2 }}>
          <CardContent>
            <Typography variant="h3" sx={{ mb: 0.5 }}>
              إضافة تخصيص تمويلي
            </Typography>
            <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 2 }}>
              التخصيص التمويلي لا يُنشئ دفعة جديدة ولا حركة نقدية، ويُخصم فقط من سعة الإيصال المتاحة للتخصيص.
            </Typography>
            <Stack spacing={2}>
              <FormControl fullWidth>
                <InputLabel>نوع التخصيص التمويلي</InputLabel>
                <Select
                  value={targetType}
                  label="نوع التخصيص التمويلي"
                  onChange={(e) => {
                    setTargetType(e.target.value);
                    setTargetId('');
                  }}
                >
                  <MenuItem value="movement">حركة موقع</MenuItem>
                  <MenuItem value="supplier">دفعة مورد</MenuItem>
                  <MenuItem value="category">بند حساب فقط</MenuItem>
                </Select>
              </FormControl>
              <FormControl fullWidth required>
                <InputLabel>بند الحساب</InputLabel>
                <Select value={accountCategory} label="بند الحساب" onChange={(e) => setAccountCategory(e.target.value)}>
                  {eligibleCategories.map(
                    (category) => (
                      <MenuItem key={category} value={category}>
                        {category}
                      </MenuItem>
                    )
                  )}
                </Select>
              </FormControl>
              {targetType !== 'category' && (
                <FormControl fullWidth required>
                  <InputLabel>{targetType === 'movement' ? 'حركة الموقع' : 'دفعة المورد'}</InputLabel>
                  <Select
                    value={targetId}
                    label={targetType === 'movement' ? 'حركة الموقع' : 'دفعة المورد'}
                    onChange={(e) => setTargetId(e.target.value)}
                  >
                    {targets.filter(item => item.kind === targetType).map(item => (
                      <MenuItem key={item.id} value={String(item.id)}>{item.description} · المتبقي {fmt(item.remaining)}</MenuItem>
                    ))}
                  </Select>
                </FormControl>
              )}
              <TextField required type="number" inputProps={{ step: '0.01', min: '0.01' }} label="قيمة التخصيص التمويلي" value={amount} onChange={(e) => setAmount(e.target.value)} />
              {targetRemaining !== null && <Alert severity="info">المتبقي على المستهدف: <strong>{fmt(targetRemaining)}</strong></Alert>}
              {targetWarning && <Alert severity="error">{targetWarning}</Alert>}
              {advanceWarning && <Alert severity="warning">{advanceWarning}</Alert>}
              <TextField label="ملاحظات" value={notes} onChange={(e) => setNotes(e.target.value)} />
              <Button type="submit" disabled={saving || !canSubmitAllocation} variant="contained" startIcon={<IconPlus size={18} />}>
                {saving ? 'جاري الحفظ...' : 'حفظ التخصيص التمويلي'}
              </Button>
            </Stack>
          </CardContent>
        </Card>
      )}
      <Grid container spacing={2} sx={{ mt: 0.5 }}>
        <Grid size={{ xs: 12, md: 7 }}>
          <MainCard title={`سجل التخصيصات التمويلية الفعالة (${allocations.length})`}>
            {allocations.map((item) => {
              const movement = targets.find(entry => entry.kind === 'movement' && entry.id === item.siteMovementId);
              const payment = targets.find(entry => entry.kind === 'supplier' && entry.id === item.supplierPaymentId);
              const label = movement
                ? `حركة موقع: ${movement.description}`
                : payment
                  ? `دفعة مورد: ${payment.description}`
                  : item.siteMovementId
                    ? `حركة موقع #${item.siteMovementId}`
                    : item.supplierPaymentId
                      ? `دفعة مورد #${item.supplierPaymentId}`
                      : `بند الحساب: ${item.accountCategory}`;
              return (
                <Card key={item.id} variant="outlined" sx={{ mb: 1 }}>
                  <CardContent>
                    <Stack direction="row" justifyContent="space-between" spacing={1}>
                      <Box sx={{ minWidth: 0 }}>
                        {item.siteMovementId ? (
                          <Typography component={Link} to={`/emg/site-movements/${item.siteMovementId}`} fontWeight={700} color="primary.main" sx={{ textDecoration: 'none', '&:hover': { textDecoration: 'underline' } }}>
                            {label}
                          </Typography>
                        ) : (
                          <Typography fontWeight={700}>{label}</Typography>
                        )}
                        <Typography variant="body2" color="text.secondary">
                          تخصيص تمويلي · {item.accountCategory} · {new Date(item.allocationDate).toLocaleDateString('ar-EG-u-nu-latn')} ·{' '}
                          {item.notes || 'بدون ملاحظات'}
                        </Typography>
                      </Box>
                      <Stack alignItems="flex-end" spacing={0.5} sx={{ flexShrink: 0 }}>
                        <Typography fontWeight={700} color="primary" sx={{ fontVariantNumeric: 'tabular-nums' }}>{fmt(item.amount)}</Typography>
                        {canAllocate && <Stack direction="row" spacing={0.5}>
                          <Button size="small" onClick={() => setAllocationEdit({ id: item.id, amount: String(item.amount), accountCategory: item.accountCategory, notes: '' })}>تصحيح</Button>
                          <Button size="small" color="error" onClick={() => { setAllocationCancel(item); setAllocationCancelReason(''); }}>إلغاء</Button>
                        </Stack>}
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              );
            })}
            {!allocations.length && <Typography color="text.secondary">لا توجد تخصيصات تمويلية فعالة حتى الآن.</Typography>}
          </MainCard>
        </Grid>
        <Grid size={{ xs: 12, md: 5 }}>
          <MainCard
            title="مرفقات الدفعة"
            secondary={
              <Stack direction="row" spacing={1} alignItems="center">
                <Typography variant="caption" color="text.secondary">
                  {attachments.length} ملف
                </Typography>
                <Button component="label" size="small" variant="contained" disabled={uploading}>
                  {uploading ? 'جاري الرفع...' : 'إضافة مرفق'}
                  <input
                    hidden
                    type="file"
                    accept=".pdf,.jpg,.jpeg,.png,.webp,.xlsx,.xls,.doc,.docx"
                    onChange={(event) => {
                      const file = event.target.files?.[0];
                      if (file) uploadAttachment(file);
                      event.target.value = '';
                    }}
                  />
                </Button>
              </Stack>
            }
          >
            <EmgAttachmentQualityControl preserveOriginal={draft.originalQuality} onChange={draft.changeQuality} attachment={draft.entries[0]?.result} disabled={uploading} />
            <Stack spacing={1.25}>
              {attachments.map((file) => (
                <Card key={file.id} sx={{ border: '1px solid', borderColor: 'divider', boxShadow: 1 }}>
                  <CardContent sx={{ '&:last-child': { pb: 1.5 } }}>
                    <Stack
                      direction={{ xs: 'column', sm: 'row' }}
                      justifyContent="space-between"
                      alignItems={{ xs: 'stretch', sm: 'center' }}
                      spacing={1.5}
                    >
                      <Stack direction="row" spacing={1} alignItems="center">
                        <IconFile size={19} />
                        <Box minWidth={0}>
                          <Typography variant="body2" fontWeight={700} noWrap>
                            {file.originalFileName}
                          </Typography>
                          <Typography variant="caption" color="text.secondary">
                            {Math.ceil(file.sizeInBytes / 1024)} ك.ب · {new Date(file.uploadedAtUtc).toLocaleDateString('ar-EG-u-nu-latn')}
                          </Typography>
                        </Box>
                      </Stack>
                      <Stack direction="row" spacing={1} justifyContent="flex-end">
                        <Button size="small" variant="outlined" onClick={() => openPreview(file)} startIcon={<IconEye size={14} />}>
                          عرض
                        </Button>
                        <Button
                          size="small"
                          onClick={() => downloadEmgAttachment(file.id, file.originalFileName)}
                          startIcon={<IconDownload size={14} />}
                        >
                          تحميل
                        </Button>
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              ))}
              {!attachments.length && <Typography color="text.secondary">لا توجد مرفقات.</Typography>}
            </Stack>
          </MainCard>
        </Grid>
      </Grid>
      <Dialog open={editOpen} onClose={() => !saving && setEditOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>تعديل الدفعة</DialogTitle>
        <DialogContent dividers>{message?.severity === 'error' && <Alert severity="error">{message.text}</Alert>}<Stack component="form" id="advance-edit-form" spacing={2} sx={{ pt: 1 }} onSubmit={saveEdit}>
          <TextField label="اسم العميل" value={editForm.clientName} onChange={(e) => setEditForm({ ...editForm, clientName: e.target.value })} />
          <TextField label="اسم الدافع" value={editForm.payerName} onChange={(e) => setEditForm({ ...editForm, payerName: e.target.value })} />
          <TextField required type="number" inputProps={{ step: 'any' }} label="قيمة الدفعة" value={editForm.amount} onChange={(e) => setEditForm({ ...editForm, amount: e.target.value })} />
          <TextField required type="date" label="تاريخ الدفع" value={editForm.paymentDate} onChange={(e) => setEditForm({ ...editForm, paymentDate: e.target.value })} InputLabelProps={{ shrink: true }} />
          <TextField label="طريقة الدفع" value={editForm.paymentMethod} onChange={(e) => setEditForm({ ...editForm, paymentMethod: e.target.value })} />
          <TextField label="المرجع" value={editForm.reference} onChange={(e) => setEditForm({ ...editForm, reference: e.target.value })} />
          <TextField label="ملاحظات" multiline minRows={2} value={editForm.notes} onChange={(e) => setEditForm({ ...editForm, notes: e.target.value })} />
        </Stack></DialogContent>
        <DialogActions><Button onClick={() => !saving && setEditOpen(false)}>إلغاء</Button><Button type="submit" form="advance-edit-form" disabled={saving} variant="contained">حفظ</Button></DialogActions>
      </Dialog>
      <Dialog open={allocationEdit !== null} onClose={() => !saving && setAllocationEdit(null)} fullWidth maxWidth="sm">
        <DialogTitle>تصحيح التخصيص التمويلي</DialogTitle>
        <DialogContent dividers>
          <Stack component="form" id="allocation-edit-form" spacing={2} sx={{ pt: 1 }} onSubmit={saveAllocationEdit}>
            <TextField required type="number" inputProps={{ step: '0.01', min: '0.01' }} label="قيمة التخصيص التمويلي" value={allocationEdit?.amount ?? ''} onChange={(e) => allocationEdit && setAllocationEdit({ ...allocationEdit, amount: e.target.value })} />
            <FormControl fullWidth required>
              <InputLabel>بند الحساب</InputLabel>
              <Select
                value={allocationEdit?.accountCategory ?? ''}
                label="بند الحساب"
                onChange={(e) => allocationEdit && setAllocationEdit({ ...allocationEdit, accountCategory: e.target.value })}
              >
                {Array.from(new Set([...eligibleCategories, ...(allocationEdit?.accountCategory ? [allocationEdit.accountCategory] : [])])).map((cat) => (
                  <MenuItem key={cat} value={cat}>{cat}</MenuItem>
                ))}
              </Select>
            </FormControl>
            <TextField required label="سبب التصحيح (مطلوب)" multiline minRows={2} value={allocationEdit?.notes ?? ''} onChange={(e) => allocationEdit && setAllocationEdit({ ...allocationEdit, notes: e.target.value })} />
          </Stack>
        </DialogContent>
        <DialogActions><Button onClick={() => setAllocationEdit(null)}>إلغاء</Button><Button type="submit" form="allocation-edit-form" disabled={saving || !allocationEdit?.notes.trim()} variant="contained">حفظ التصحيح</Button></DialogActions>
      </Dialog>
      <Dialog open={allocationCancel !== null} onClose={() => !saving && setAllocationCancel(null)} fullWidth maxWidth="sm">
        <DialogTitle>إلغاء التخصيص التمويلي</DialogTitle>
        <DialogContent dividers><Typography sx={{ mb: 2 }}>سيتم إلغاء هذا التخصيص التمويلي وتحرير السعة المتاحة للتخصيص دون إنشاء دفعة جديدة أو حركة نقدية. سبب الإلغاء مطلوب للتدقيق.</Typography><TextField required fullWidth multiline minRows={2} label="سبب الإلغاء (مطلوب)" value={allocationCancelReason} onChange={(e) => setAllocationCancelReason(e.target.value)} /></DialogContent>
        <DialogActions><Button onClick={() => setAllocationCancel(null)}>تراجع</Button><Button color="error" variant="contained" disabled={saving || !allocationCancelReason.trim()} onClick={() => void confirmAllocationCancel()}>تأكيد الإلغاء</Button></DialogActions>
      </Dialog>
      <Dialog open={Boolean(previewFile)} onClose={closePreview} fullWidth maxWidth="lg">
        <DialogTitle sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 2 }}>
          {previewFile?.originalFileName}
          <Button onClick={closePreview}>إغلاق</Button>
        </DialogTitle>
        <DialogContent dividers sx={{ minHeight: { xs: 320, md: 560 }, display: 'grid', placeItems: 'center', bgcolor: (t) => (t.palette.mode === 'dark' ? 'background.default' : 'grey.100') }}>
          {previewLoading && <CircularProgress />}
          {!previewLoading && previewUrl && isImage && (
            <Box
              component="img"
              src={previewUrl}
              alt={previewFile?.originalFileName}
              sx={{ maxWidth: '100%', maxHeight: '70vh', objectFit: 'contain', borderRadius: 1, boxShadow: 3 }}
            />
          )}
          {!previewLoading && previewUrl && isPdf && (
            <Box
              component="iframe"
              src={previewUrl}
              title={previewFile?.originalFileName}
              sx={{ width: '100%', height: '70vh', border: 0, bgcolor: 'background.paper' }}
            />
          )}
          {!previewLoading && previewUrl && !isImage && !isPdf && (
            <Stack alignItems="center" spacing={2}>
              <IconFile size={52} />
              <Typography>هذا النوع من الملفات لا يدعم المعاينة المباشرة.</Typography>
              <Button
                variant="contained"
                onClick={() => previewFile && downloadEmgAttachment(previewFile.id, previewFile.originalFileName)}
                startIcon={<IconDownload size={17} />}
              >
                تحميل الملف
              </Button>
            </Stack>
          )}
        </DialogContent>
      </Dialog>
      <Dialog open={confirmRemoveOpen} onClose={() => !saving && setConfirmRemoveOpen(false)} fullWidth maxWidth="xs">
        <DialogTitle>تأكيد إلغاء الدفعة</DialogTitle>
        <DialogContent dividers>
          <Stack spacing={2}>
            <Alert severity="warning">
              سيتم إلغاء الأثر المالي لهذه الدفعة مع الاحتفاظ بسجل التدقيق. إذا كانت هناك تخصيصات نشطة مرتبطة بها فيلزم إلغاؤها أولًا.
            </Alert>
            <TextField
              autoFocus
              required
              fullWidth
              multiline
              minRows={2}
              label="سبب الإلغاء"
              value={removeReason}
              onChange={(e) => setRemoveReason(e.target.value)}
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setConfirmRemoveOpen(false)} disabled={saving}>تراجع</Button>
          <Button color="error" variant="contained" disabled={saving || !removeReason.trim()} onClick={() => void confirmRemove()}>
            تأكيد الإلغاء
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
