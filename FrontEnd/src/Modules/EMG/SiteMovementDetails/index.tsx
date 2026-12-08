import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { useCallback, useEffect, useRef, useState } from 'react';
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
  Divider,
  Grid,
  FormControl,
  InputLabel,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography
} from '@mui/material';
import {
  IconArrowRight,
  IconDownload,
  IconEdit,
  IconEye,
  IconFile,
  IconTrash
} from '@tabler/icons-react';
import { Link, useNavigate, useParams, useSearchParams } from 'react-router-dom';
import MainCard from 'ui-component/cards/MainCard';
import ConfirmDialog from 'ui-component/emg/ConfirmDialog';
import {
  downloadEmgAttachment,
  EmgAttachment,
  EmgSiteMovement,
  EmgSiteMovementSettlement,
  EmgWorkflowAudit,
  EmgWorkflowResult,
  getEmgAttachmentPreviewUrl,
  getEmgAttachments,
  getEmgSiteMovement,
  getEmgSiteMovementSettlements,
  createEmgSiteMovementSettlement,
  correctEmgTransaction,
  getEmgWorkflowHistory,
  getEmgWorkflowAudit,
  deleteEmgTransaction,
  deleteEmgSupplierInvoice,
  updateEmgSiteMovement,
  uploadEmgAttachment
} from 'api/emg';
import useAuth from 'hooks/useAuth';
import { hasAnyPermission } from '../roleAccess';

const money = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });
const formatMoney = (value: number, currency: string) => `${money.format(value)} ${currency}`;

export default function EmgSiteMovementDetails() {
  const { movementId } = useParams();
  const id = Number(movementId);
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const { user } = useAuth();
  const canUpdate = hasAnyPermission(user, ['site-movements.update', 'site-movements.manage', 'transactions.correct']);
  const canCreateSettlement = hasAnyPermission(user, ['site-movements.create', 'site-movements.manage']);
  const canDelete = hasAnyPermission(user, ['site-movements.delete', 'site-movements.manage', 'transactions.cancel']);
  const [movement, setMovement] = useState<EmgSiteMovement | null>(null);
  const [attachments, setAttachments] = useState<EmgAttachment[]>([]);
  const [history, setHistory] = useState<EmgWorkflowResult[]>([]);
  const [audit, setAudit] = useState<EmgWorkflowAudit | null>(null);
  const [settlements, setSettlements] = useState<EmgSiteMovementSettlement[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<{ severity: 'success' | 'error'; text: string } | null>(null);
  const [previewFile, setPreviewFile] = useState<EmgAttachment | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const draft = useAttachmentPreparation(String(id));
  const [uploading, setUploading] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [settlementOpen, setSettlementOpen] = useState(false);
  const [settlementEditId, setSettlementEditId] = useState<number | null>(null);
  const [payingId, setPayingId] = useState<number | null>(null);
  const [settlementForm, setSettlementForm] = useState({ amount: '', paymentDate: '', paymentMethod: 'نقدي', paymentSource: 'مكتب', reference: '', notes: '' });
  const loadSequence = useRef(0);
  const [editForm, setEditForm] = useState({
    description: '',
    expenseCategory: '',
    amount: '',
    movementDate: '',
    paidTo: '',
    paymentMethod: '',
    reference: '',
    details: ''
  });

  const load = useCallback(async () => {
    const sequence = ++loadSequence.current;
    setLoading(true);
    try {
      const data = await getEmgSiteMovement(id);
      if (sequence !== loadSequence.current) return;
      setMovement(data);
      setEditForm({
        description: data.description,
        expenseCategory: data.expenseCategory,
        amount: String(data.totalAmount),
        movementDate: data.movementDate.slice(0, 10),
        paidTo: data.paidTo,
        paymentMethod: data.paymentMethod,
        reference: data.reference,
        details: data.details
      });
      const [files, actions, auditResult, movementSettlements] = await Promise.all([
        getEmgAttachments(data.invoiceId ? 'supplier-invoice' : 'site-movement', data.invoiceId ?? id).catch(() => []),
        getEmgWorkflowHistory('site-movement', id).catch(() => []),
        getEmgWorkflowAudit('site-movement', id).catch(() => null),
        getEmgSiteMovementSettlements(id).catch(() => [])
      ]);
      if (sequence !== loadSequence.current) return;
      setAttachments(files);
      setHistory(actions);
      setAudit(auditResult);
      setSettlements(movementSettlements);
    } catch {
      if (sequence !== loadSequence.current) return;
      setMessage({ severity: 'error', text: 'تعذر تحميل تفاصيل الحركة.' });
    } finally {
      if (sequence !== loadSequence.current) return;
      setLoading(false);
    }
  }, [id]);

  useEffect(() => {
    if (!movement || searchParams.get('action') !== 'settle' || settlementOpen) return;
    if (!movement.invoiceId && !movement.contractorId && canCreateSettlement && (movement.outstandingAmount ?? movement.totalAmount) > 0) {
      openSettlement();
    }
    const next = new URLSearchParams(searchParams);
    next.delete('action');
    setSearchParams(next, { replace: true });
  }, [movement, searchParams, settlementOpen, canCreateSettlement, setSearchParams]);

  useEffect(() => {
    if (Number.isInteger(id)) load();
    return () => { loadSequence.current += 1; };
  }, [load, id]);

  const previewSequence = useRef(0);
  useEffect(() => () => { previewSequence.current += 1; }, [id]);
  const closePreview = () => {
    previewSequence.current += 1;
    if (previewUrl) URL.revokeObjectURL(previewUrl);
    setPreviewUrl(null);
    setPreviewFile(null);
  };

  useEffect(() => () => {
    if (previewUrl) URL.revokeObjectURL(previewUrl);
  }, [previewUrl]);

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

  const [failedAttachment, setFailedAttachment] = useState<{ file: File; error: string } | null>(null);
  const [pendingSettlementCancel, setPendingSettlementCancel] = useState<EmgSiteMovementSettlement | null>(null);

  const uploadAttachment = async (file: File, alreadyPrepared = false) => {
    const currentMovement = movement;
    if (!currentMovement) return;
    setUploading(true);
    setMessage(null);
    try {
      let uploadFile = file;
      if (!alreadyPrepared) {
        const [prepared] = await draft.select([file]);
        if (!prepared) return;
        uploadFile = prepared.file;
      }
      await uploadEmgAttachment(
        currentMovement.invoiceId ? 'supplier-invoice' : 'site-movement',
        currentMovement.invoiceId ?? id,
        uploadFile,
        { prepared: true }
      );
      setFailedAttachment(null);
      setMessage({ severity: 'success', text: 'تم رفع المرفق بنجاح.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (error: any) {
      const errText = error?.response?.data?.message || error?.message || 'تعذر رفع المرفق.';
      setFailedAttachment({ file, error: errText });
      setMessage({ severity: 'error', text: errText });
    } finally {
      setUploading(false);
    }
  };

  const handleDownload = async (file: EmgAttachment) => {
    try {
      await downloadEmgAttachment(file.id, file.originalFileName);
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر تحميل المرفق.' });
    }
  };

  const saveEdit = async () => {
    if (!movement) return;
    if (movement.invoiceId) {
      setMessage({ severity: 'error', text: 'هذه الحركة جزء من فاتورة مورد؛ عدّل بنود الفاتورة من المسار الموحّد حتى لا تتكرر التكلفة.' });
      setEditOpen(false);
      return;
    }
    setBusy(true);
    setMessage(null);
    try {
      await updateEmgSiteMovement(movement.id, {
        projectId: movement.projectId,
        supplierId: movement.supplierId,
        contractorId: movement.contractorId,
        counterpartyType: movement.counterpartyType,
        currency: movement.currency,
        fundingSource: movement.fundingSource || null,
        recipient: movement.recipient || null,
        workCategory: movement.workCategory || null,
        movementType: movement.movementType,
        description: editForm.description,
        unit: movement.unit || null,
        quantity: movement.quantity,
        unitPrice: movement.unitPrice,
        amount: Number(editForm.amount),
        movementDate: editForm.movementDate,
        reference: editForm.reference || null,
        details: editForm.details || null,
        expenseCategory: editForm.expenseCategory || null,
        paidTo: editForm.paidTo || null,
        paymentMethod: editForm.paymentMethod || null,
        isPaid: movement.isPaid
      });
      setEditOpen(false);
      setMessage({ severity: 'success', text: 'تم تعديل الحركة وتحديث الأرصدة بنجاح.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر تعديل الحركة.' });
    } finally {
      setBusy(false);
    }
  };

  /*
  const remove = async () => {
    if (!movement || !window.confirm('هل أنت متأكد من حذف هذه الحركة؟ لا يمكن التراجع عن الحذف.')) return;
    setBusy(true);
    setMessage(null);
    try {
      await deleteEmgSiteMovement(movement.id);
      navigate(`/emg/projects/${movement.projectId}/movements`);
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.message || 'تعذر حذف الحركة.' });
      setBusy(false);
    }
  };

  */
  const [confirmRemoveOpen, setConfirmRemoveOpen] = useState(false);
  const removePermanently = () => {
    if (!canDelete || !movement) return;
    setConfirmRemoveOpen(true);
  };
  const confirmRemovePermanently = async (reason?: string) => {
    if (!canDelete || !movement) return;
    if (!movement.invoiceId && !reason?.trim()) return;
    setConfirmRemoveOpen(false);
    setBusy(true);
    setMessage(null);
    try {
      if (movement.invoiceId) await deleteEmgSupplierInvoice(movement.invoiceId);
      else await deleteEmgTransaction('site-movement', movement.id, reason!.trim());
      await invalidateEmgFinancialCaches().catch(() => undefined);
      navigate(`/emg/projects/${movement.projectId}/movements`);
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء الحركة.' });
    } finally {
      setBusy(false);
    }
  };

  const openSettlement = (settlement?: EmgSiteMovementSettlement) => {
    setSettlementEditId(settlement?.id ?? null);
    setSettlementForm({
      amount: String(settlement?.amount ?? movement?.outstandingAmount ?? movement?.totalAmount ?? ''),
      paymentDate: (settlement?.paymentDate ?? movement?.movementDate ?? new Date().toISOString()).slice(0, 10),
      paymentMethod: settlement?.paymentMethod ?? movement?.paymentMethod ?? 'نقدي',
      paymentSource: settlement?.paymentSource ?? 'مكتب',
      reference: settlement?.reference ?? '',
      notes: settlement?.notes ?? ''
    });
    setSettlementOpen(true);
  };

  const saveSettlement = async () => {
    const settlementAllowed = Boolean(movement && !movement.invoiceId && !movement.contractorId);
    if (!movement || (settlementEditId ? !canUpdate : !canCreateSettlement || !settlementAllowed)) return;
    const amount = Number(settlementForm.amount);
    if (!Number.isFinite(amount) || amount <= 0) {
      setMessage({ severity: 'error', text: 'يجب إدخال مبلغ تسوية موجب.' });
      return;
    }
    setBusy(true);
    setMessage(null);
    try {
      const values = {
        amount,
        paymentDate: settlementForm.paymentDate,
        paymentMethod: settlementForm.paymentMethod || 'نقدي',
        paymentSource: settlementForm.paymentSource,
        ...(settlementForm.paymentSource === 'مهندس' ? { custody: { payingCustodianId: payingId, financedAmount: 0 } } : {}),
        reference: settlementForm.reference || null,
        notes: settlementForm.notes || null
      };
      if (settlementEditId) await correctEmgTransaction('site-settlement', settlementEditId, values, 'تصحيح تسوية حركة الموقع');
      else await createEmgSiteMovementSettlement(movement.id, values);
      setSettlementOpen(false);
      setMessage({ severity: 'success', text: settlementEditId ? 'تم تصحيح التسوية وتحديث الأرصدة بنجاح.' : 'تم تسجيل التسوية وتحديث الأرصدة بنجاح.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر حفظ التسوية.' });
    } finally {
      setBusy(false);
    }
  };

  const cancelSettlement = (settlement: EmgSiteMovementSettlement) => {
    if (!canDelete) return;
    setPendingSettlementCancel(settlement);
  };

  const confirmCancelSettlement = async (reason?: string) => {
    const settlement = pendingSettlementCancel;
    if (!canDelete || !settlement || !reason?.trim()) return;
    setPendingSettlementCancel(null);
    setBusy(true);
    setMessage(null);
    try {
      await deleteEmgTransaction('site-settlement', settlement.id, reason.trim());
      setMessage({ severity: 'success', text: 'تم إلغاء التسوية وإعادة احتساب الرصيد مع الاحتفاظ بسجل التدقيق.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء التسوية.' });
    } finally {
      setBusy(false);
    }
  };

  if (loading)
    return (
      <Box sx={{ p: 4, display: 'grid', placeItems: 'center' }}>
        <CircularProgress />
      </Box>
    );
  if (!movement) return <Alert severity="error">الحركة غير موجودة أو لا تملك صلاحية الوصول إليها.</Alert>;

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
          <Typography variant="h2">تفاصيل حركة الموقع</Typography>
          <Typography color="text.secondary">
            {movement.description} · {movement.projectName}
          </Typography>
        </Box>
        <Button
          component={Link}
          to={`/emg/projects/${movement.projectId}/movements`}
          variant="outlined"
          startIcon={<IconArrowRight size={18} />}
        >
          العودة للحركات
        </Button>
      </Stack>
      {message && (
        <Alert severity={message.severity} sx={{ mb: 2 }}>
          {message.text}
        </Alert>
      )}
      {audit && ((audit.blockingChecks?.length ?? 0) > 0 || (audit.warnings?.length ?? 0) > 0) && (
        <Alert severity={(audit.blockingChecks?.length ?? 0) > 0 ? 'error' : 'warning'} sx={{ mb: 2 }}>
          <Typography fontWeight={700} sx={{ mb: 0.5 }}>فحوص بيانات الحركة</Typography>
          {(audit.blockingChecks ?? []).map((check) => <Typography key={`block-${check}`} variant="body2">• {check}</Typography>)}
          {(audit.warnings ?? []).map((warning) => <Typography key={`warn-${warning}`} variant="body2">• تنبيه: {warning}</Typography>)}
        </Alert>
      )}

      <MainCard
        title="بيانات الحركة"
        secondary={
          <Chip
            label={movement.status}
            color={
              movement.status === 'مرفوض' ? 'error' : movement.status === 'معتمد' || movement.status === 'مرحّل' ? 'success' : 'warning'
            }
          />
        }
      >
        <Grid container spacing={2}>
          {[
            ['نوع الحركة', movement.movementType],
            ['البند', movement.expenseCategory || '—'],
            ['المورد أو المقاول', movement.contractorName ? `مقاول: ${movement.contractorName}` : movement.supplierName || 'بدون طرف'],
            ['تاريخ الحركة', new Date(movement.movementDate).toLocaleDateString('ar-EG-u-nu-latn')],
            ['الكمية', movement.quantity == null ? '—' : `${movement.quantity} ${movement.unit || ''}`],
            ['سعر الوحدة', movement.unitPrice == null ? '—' : formatMoney(movement.unitPrice, movement.currency)],
            ['الإجمالي', formatMoney(movement.totalAmount, movement.currency)],
            ['المدفوع', formatMoney(movement.paidAmount ?? settlements.reduce((sum, item) => sum + item.allocatedAmount, 0), movement.currency)],
            ['المتبقي', formatMoney(movement.outstandingAmount ?? Math.max(0, movement.totalAmount - (movement.paidAmount ?? settlements.reduce((sum, item) => sum + item.allocatedAmount, 0))), movement.currency)],
             ['حالة الدفع', movement.paymentState || ((movement.outstandingAmount ?? 0) <= 0 ? 'مسدد بالكامل' : (movement.paidAmount ?? 0) > 0 ? 'مسدد جزئيًا' : 'غير مسدد')],
            ['دُفع إلى', movement.paidTo || '—'],
            ['المرجع', movement.reference || '—']
          ].map(([label, value]) => (
            <Grid key={label} size={{ xs: 12, sm: 6, md: 4 }}>
              <Typography variant="caption" color="text.secondary">
                {label}
              </Typography>
              <Typography fontWeight={600}>{value}</Typography>
            </Grid>
          ))}
          <Grid size={{ xs: 12 }}>
            <Typography variant="caption" color="text.secondary">
              التفاصيل
            </Typography>
            <Typography sx={{ whiteSpace: 'pre-wrap' }}>{movement.details || 'لا توجد تفاصيل إضافية.'}</Typography>
          </Grid>
        </Grid>
        <Divider sx={{ my: 2 }} />
        <Stack spacing={1.25}>
          <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1}>
            <Typography variant="subtitle1" fontWeight={800}>تسويات حركة الموقع</Typography>
            {canCreateSettlement && !movement.invoiceId && !movement.contractorId && (movement.outstandingAmount ?? 0) > 0 && movement.status !== 'محذوف' && (
              <Button size="small" variant="contained" onClick={() => openSettlement()} disabled={busy}>تسجيل تسوية</Button>
            )}
          </Stack>
          {movement.invoiceId && <Alert severity="info">هذه الحركة مرتبطة بفاتورة مورد؛ استخدم دفعات المورد لتسوية الالتزام دون إنشاء تسوية عامة مكررة.</Alert>}
          {movement.contractorId && <Alert severity="info">هذه الحركة مرتبطة بمسار المقاول؛ استخدم كشف المقاول ودفعاته. لا تُسجل تسوية عامة لهذه الحركة.</Alert>}
          {settlements.map((settlement) => (
            <Card key={settlement.id} variant="outlined">
              <CardContent sx={{ '&:last-child': { pb: 1.5 } }}>
                <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" spacing={1}>
                  <Box>
                    <Typography fontWeight={700}>{formatMoney(settlement.allocatedAmount, settlement.currency)} · {settlement.paymentSource}</Typography>
                    <Typography variant="caption" color="text.secondary">
                      {new Date(settlement.paymentDate).toLocaleDateString('ar-EG-u-nu-latn')} · {settlement.paymentMethod || '—'} · {settlement.reference || 'بدون مرجع'}
                    </Typography>
                    {settlement.notes && <Typography variant="body2" sx={{ mt: 0.5 }}>{settlement.notes}</Typography>}
                    {settlement.allocatedAmount !== settlement.amount && <Typography variant="caption" color="warning.main">تسوية موزعة على أكثر من حركة؛ غيّر التوزيع صراحة أو ألغِها وأنشئ بديلًا.</Typography>}
                  </Box>
                  <Stack direction="row" spacing={1} alignSelf={{ xs: 'stretch', sm: 'center' }}>
                    {canUpdate && <Button size="small" onClick={() => openSettlement(settlement)} disabled={busy}>تصحيح</Button>}
                    {canDelete && <Button size="small" color="error" onClick={() => void cancelSettlement(settlement)} disabled={busy}>إلغاء</Button>}
                  </Stack>
                </Stack>
              </CardContent>
            </Card>
          ))}
          {settlements.length === 0 && <Typography color="text.secondary">لا توجد تسويات مسجلة حتى الآن.</Typography>}
        </Stack>
        <Divider sx={{ my: 2 }} />
        {(canUpdate || canDelete) && movement.status !== 'محذوف' && movement.status !== 'ملغى' && (
          <>
            <Divider sx={{ my: 2 }} />
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
              {canUpdate && (
                <Button
                  disabled={busy}
                  onClick={() => {
                    setMessage(null);
                    setEditOpen(true);
                  }}
                  startIcon={<IconEdit size={16} />}
                >
                  تصحيح
                </Button>
              )}
              {canDelete && (
                <Button color="error" disabled={busy} onClick={removePermanently} startIcon={<IconTrash size={16} />}>
                  {movement.invoiceId ? 'إلغاء فاتورة المورد المرتبطة' : 'إلغاء الحركة'}
                </Button>
              )}
            </Stack>
          </>
        )}
      </MainCard>

      <Grid container spacing={2} sx={{ mt: 0.5 }}>
        <Grid size={{ xs: 12, md: 6 }}>
          <MainCard
            title="المرفقات"
            secondary={
              <Stack direction="row" spacing={1} alignItems="center">
                <Chip size="small" label={`${attachments.length} ملف`} variant="outlined" />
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
            {failedAttachment && (
              <Alert
                severity="error"
                sx={{ mb: 1.5 }}
                action={
                  <Button color="inherit" size="small" disabled={uploading} onClick={() => void uploadAttachment(failedAttachment.file, true)}>
                    إعادة المحاولة
                  </Button>
                }
              >
                فشل رفع «{failedAttachment.file.name}»: {failedAttachment.error}
              </Alert>
            )}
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
                      <Stack direction="row" spacing={1} alignItems="center" minWidth={0}>
                        <IconFile size={22} />
                        <Box minWidth={0}>
                          <Typography fontWeight={700} noWrap>
                            {file.originalFileName}
                          </Typography>
                          <Typography variant="caption" color="text.secondary">
                            {Math.ceil(file.sizeInBytes / 1024)} ك.ب · {new Date(file.uploadedAtUtc).toLocaleString('ar-EG-u-nu-latn')}
                          </Typography>
                        </Box>
                      </Stack>
                      <Stack direction="row" spacing={1} justifyContent="flex-end">
                        <Button size="small" variant="outlined" onClick={() => openPreview(file)} startIcon={<IconEye size={15} />}>
                          عرض
                        </Button>
                        <Button
                          size="small"
                          onClick={() => void handleDownload(file)}
                          startIcon={<IconDownload size={15} />}
                        >
                          تحميل
                        </Button>
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              ))}
              {attachments.length === 0 && <Typography color="text.secondary">لا توجد مرفقات لهذه الحركة.</Typography>}
            </Stack>
          </MainCard>
        </Grid>
        <Grid size={{ xs: 12, md: 6 }}>
          <MainCard title="سجل الحركة">
            <Stack spacing={1.5}>
              {history.map((item) => (
                <Box key={`${item.actionDateUtc}-${item.action}`}>
                  <Typography fontWeight={600}>
                    {item.action} · {item.currentStatus}
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    من {item.previousStatus} · {new Date(item.actionDateUtc).toLocaleString('ar-EG-u-nu-latn')}
                  </Typography>
                </Box>
              ))}
              {history.length === 0 && <Typography color="text.secondary">لا توجد إجراءات مسجلة لهذه الحركة.</Typography>}
            </Stack>
          </MainCard>
        </Grid>
      </Grid>
      <Dialog open={editOpen} onClose={() => !busy && setEditOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>تعديل حركة الموقع</DialogTitle>
        <DialogContent>{message?.severity === 'error' && <Alert severity="error">{message.text}</Alert>}
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField
              required
              label="الوصف"
              value={editForm.description}
              onChange={(event) => setEditForm({ ...editForm, description: event.target.value })}
            />
            <TextField
              label="بند المصروف"
              value={editForm.expenseCategory}
              onChange={(event) => setEditForm({ ...editForm, expenseCategory: event.target.value })}
            />
            <TextField
              required
              type="number" inputProps={{ step: 'any' }}
              label="المبلغ"
              value={editForm.amount}
              onChange={(event) => setEditForm({ ...editForm, amount: event.target.value })}
            />
            <TextField
              required
              type="date"
              label="تاريخ الحركة"
              value={editForm.movementDate}
              onChange={(event) => setEditForm({ ...editForm, movementDate: event.target.value })}
              InputLabelProps={{ shrink: true }}
            />
            <TextField
              label="دُفع إلى"
              value={editForm.paidTo}
              onChange={(event) => setEditForm({ ...editForm, paidTo: event.target.value })}
            />
            <TextField
              label="طريقة الدفع"
              value={editForm.paymentMethod}
              onChange={(event) => setEditForm({ ...editForm, paymentMethod: event.target.value })}
            />
            <TextField
              label="المرجع"
              value={editForm.reference}
              onChange={(event) => setEditForm({ ...editForm, reference: event.target.value })}
            />
            <TextField
              label="تفاصيل إضافية"
              multiline
              minRows={2}
              value={editForm.details}
              onChange={(event) => setEditForm({ ...editForm, details: event.target.value })}
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setEditOpen(false)}>إلغاء</Button>
          <Button variant="contained" disabled={busy} onClick={saveEdit}>
            حفظ التعديل
          </Button>
        </DialogActions>
      </Dialog>
      <Dialog open={settlementOpen} onClose={() => !busy && setSettlementOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>{settlementEditId ? 'تصحيح تسوية حركة الموقع' : 'تسجيل تسوية حركة الموقع'}</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ pt: 1 }}>
            <TextField required type="number" inputProps={{ step: 'any', min: 0 }} label="المبلغ" value={settlementForm.amount} onChange={(event) => setSettlementForm({ ...settlementForm, amount: event.target.value })} />
            <TextField required type="date" label="تاريخ الدفع" value={settlementForm.paymentDate} onChange={(event) => setSettlementForm({ ...settlementForm, paymentDate: event.target.value })} InputLabelProps={{ shrink: true }} />
            <FormControl fullWidth required>
              <InputLabel id="site-settlement-source-label">مصدر الدفع</InputLabel>
              <Select labelId="site-settlement-source-label" label="مصدر الدفع" value={settlementForm.paymentSource} onChange={(event) => setSettlementForm({ ...settlementForm, paymentSource: event.target.value })}>
                <MenuItem value="مكتب">مكتب</MenuItem>
                <MenuItem value="مالك مباشر">مالك مباشر</MenuItem>
                <MenuItem value="مهندس">عهدة مهندس</MenuItem>
              </Select>
            </FormControl>
            {settlementForm.paymentSource === 'مهندس' && <PayingCustodian projectId={movement.projectId} value={payingId} change={setPayingId} />}
            <TextField label="طريقة الدفع" value={settlementForm.paymentMethod} onChange={(event) => setSettlementForm({ ...settlementForm, paymentMethod: event.target.value })} />
            <TextField label="المرجع" value={settlementForm.reference} onChange={(event) => setSettlementForm({ ...settlementForm, reference: event.target.value })} />
            <TextField label="ملاحظات" multiline minRows={2} value={settlementForm.notes} onChange={(event) => setSettlementForm({ ...settlementForm, notes: event.target.value })} />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setSettlementOpen(false)}>إلغاء</Button>
          <Button variant="contained" disabled={busy} onClick={() => void saveSettlement()}>حفظ التسوية</Button>
        </DialogActions>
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
      <ConfirmDialog
        open={confirmRemoveOpen}
        title={movement.invoiceId ? 'تأكيد إلغاء فاتورة المورد المرتبطة' : 'تأكيد إلغاء الحركة المالية'}
        message={
          movement.invoiceId
            ? `هذه الحركة مرتبطة بفاتورة مورد رقم #${movement.invoiceId}. سيؤدي هذا الإجراء إلى إلغاء الفاتورة بالكامل بكل بنودها (إن لم توجد دفعات تمنع ذلك).`
            : 'سيتم تنفيذ إلغاء/عكس مالي مدقق لهذه الحركة وإخراجها من الأرصدة المرحّلة مع الاحتفاظ بالمرفقات وسجل التدقيق. هل تريد المتابعة؟'
        }
        confirmLabel="تأكيد الإلغاء"
        requireReason={!movement.invoiceId}
        onCancel={() => setConfirmRemoveOpen(false)}
        onConfirm={(reason) => void confirmRemovePermanently(reason)}
      />
      <ConfirmDialog
        open={Boolean(pendingSettlementCancel)}
        title="تأكيد إلغاء التسوية"
        message="سيؤدي إلغاء هذه التسوية إلى إعادة احتساب الرصيد المستحق للحركة وتحديث الأرصدة. هل تريد المتابعة؟"
        confirmLabel="تأكيد الإلغاء"
        requireReason
        onCancel={() => setPendingSettlementCancel(null)}
        onConfirm={(reason) => void confirmCancelSettlement(reason)}
      />
    </Box>
  );
}
import PayingCustodian from '../PayingCustodian';
