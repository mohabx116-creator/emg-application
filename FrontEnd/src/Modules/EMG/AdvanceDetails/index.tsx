import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import { FormEvent, useCallback, useEffect, useRef, useState } from 'react';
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
  Grid,
  Stack,
  TextField,
  Typography
} from '@mui/material';
import { IconArrowRight, IconDownload, IconEdit, IconEye, IconFile, IconTrash } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  correctEmgTransaction,
  deleteEmgTransaction,
  downloadEmgAttachment,
  EmgAdvance,
  EmgAttachment,
  EmgProjectLiquiditySnapshot,
  getEmgAdvance,
  getEmgAttachmentPreviewUrl,
  getEmgAttachments,
  getEmgProjectLiquidity,
  previewEmgTransaction,
  uploadEmgAttachment
} from 'api/emg';
import useAuth from 'hooks/useAuth';

const money = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });

export default function AdvanceDetails() {
  const navigate = useNavigate();
  const { advanceId } = useParams();
  const id = Number(advanceId);
  const { user } = useAuth();
  const canEdit = !!user?.permissions?.includes('transactions.correct');
  const canDelete = !!user?.permissions?.includes('transactions.cancel');
  const editLock = useRef(false);
  const [advance, setAdvance] = useState<EmgAdvance | null>(null);
  const [liquidity, setLiquidity] = useState<EmgProjectLiquiditySnapshot | null>(null);
  const fmt = (value: number) => `${money.format(value)} ${advance?.currency === 'EGP' ? 'ج.م' : advance?.currency ?? 'EGP'}`;
  const sequence = useRef(0);
  const [loadError, setLoadError] = useState(false);
  const [attachments, setAttachments] = useState<EmgAttachment[]>([]);
  const [message, setMessage] = useState<{ severity: 'success' | 'error'; text: string } | null>(null);
  const [saving, setSaving] = useState(false);
  const [previewFile, setPreviewFile] = useState<EmgAttachment | null>(null);
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [previewLoading, setPreviewLoading] = useState(false);
  const draft = useAttachmentPreparation(String(id));
  const [uploading, setUploading] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [editForm, setEditForm] = useState({ clientName: '', payerName: '', amount: '', paymentDate: '', reference: '', notes: '' });
  const [confirmRemoveOpen, setConfirmRemoveOpen] = useState(false);
  const [removeReason, setRemoveReason] = useState('');

  const load = useCallback(async () => {
    const current = ++sequence.current;
    setLoadError(false);
    try {
      const [receipt, files] = await Promise.all([
        getEmgAdvance(id),
        getEmgAttachments('advance-payment', id).catch(() => [])
      ]);
      if (sequence.current !== current) return;
      setAdvance(receipt);
      setAttachments(files);
      if (!receipt) {
        setLoadError(true);
        return;
      }
      const liq = await getEmgProjectLiquidity(receipt.projectId, receipt.currency).catch(() => null);
      if (sequence.current === current) setLiquidity(liq);
    } catch {
      if (sequence.current === current) {
        setLoadError(true);
        setAdvance(null);
      }
    }
  }, [id]);

  useEffect(() => {
    setAdvance(null);
    setLiquidity(null);
    setMessage(null);
    if (Number.isInteger(id)) void load();
    return () => {
      sequence.current += 1;
    };
  }, [id, load]);

  useEffect(
    () => () => {
      if (previewUrl) URL.revokeObjectURL(previewUrl);
    },
    [previewUrl]
  );

  const previewSequence = useRef(0);
  useEffect(
    () => () => {
      previewSequence.current += 1;
    },
    [id]
  );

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

  const openEdit = () => {
    if (!advance) return;
    setMessage(null);
    setEditForm({
      clientName: advance.clientName,
      payerName: advance.payerName,
      amount: String(advance.amount),
      paymentDate: advance.paymentDate?.slice(0, 10) ?? '',
      reference: advance.reference || '',
      notes: advance.notes || ''
    });
    setEditOpen(true);
  };

  const saveEdit = async (event: FormEvent) => {
    event.preventDefault();
    if (!canEdit || !advance || editLock.current) return;
    editLock.current = true;
    setSaving(true);
    try {
      const values = {
        ClientName: editForm.clientName,
        PayerName: editForm.payerName,
        Amount: Number(editForm.amount),
        PaymentDate: editForm.paymentDate,
        PaymentMethod: advance.paymentMethod || 'تحويل',
        Reference: editForm.reference,
        Notes: editForm.notes
      };
      const preview = await previewEmgTransaction('advance-payment', id, values);
      if (preview.requiresResolution && preview.blockingDependencies.length > 0) {
        throw new Error(preview.blockingDependencies.join(' — '));
      }
      await correctEmgTransaction('advance-payment', id, values, 'تصحيح مباشر لإيصال الدفعة', preview.stateVersion);
      setEditOpen(false);
      setMessage({ severity: 'success', text: 'تم حفظ تصحيح الدفعة وتحديث رصيد المشروع المتاح للصرف.' });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      await load();
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر تصحيح الدفعة.' });
    } finally {
      editLock.current = false;
      setSaving(false);
    }
  };

  const remove = () => {
    if (!canDelete) return;
    setRemoveReason('');
    setConfirmRemoveOpen(true);
  };

  const confirmRemove = async () => {
    if (!canDelete || !removeReason.trim()) return;
    setSaving(true);
    try {
      await deleteEmgTransaction('advance-payment', id, removeReason.trim());
      setConfirmRemoveOpen(false);
      await invalidateEmgFinancialCaches().catch(() => undefined);
      navigate(advance ? `/emg/projects/${advance.projectId}/advances` : '/emg/advances');
    } catch (error: any) {
      setMessage({ severity: 'error', text: error?.response?.data?.message || error?.message || 'تعذر إلغاء الدفعة.' });
    } finally {
      setSaving(false);
    }
  };

  if (loadError) return <Alert severity="error">تعذر تحميل تفاصيل الدفعة أو لا تملك صلاحية الوصول إليها.</Alert>;
  if (!advance) {
    return (
      <Box sx={{ p: 4 }}>
        <Typography>جاري تحميل تفاصيل الدفعة...</Typography>
      </Box>
    );
  }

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
          <Typography variant="h2">تفاصيل الدفعة</Typography>
          <Typography color="text.secondary">
            {advance.projectName} · العميل: {advance.clientName || 'غير محدد'} · الدافع: {advance.payerName || 'غير محدد'}
          </Typography>
        </Box>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {canEdit && (
            <Button onClick={openEdit} variant="outlined" startIcon={<IconEdit size={17} />}>
              تعديل
            </Button>
          )}
          {canDelete && (
            <Button onClick={remove} color="error" variant="outlined" startIcon={<IconTrash size={17} />}>
              إلغاء الدفعة
            </Button>
          )}
          <Button component={Link} to={`/emg/projects/${advance.projectId}`} variant="outlined" color="secondary">
            تفاصيل المشروع
          </Button>
          <Button
            component={Link}
            to={`/emg/projects/${advance.projectId}/advances`}
            endIcon={<IconArrowRight size={18} />}
            variant="outlined"
            sx={{ gap: 0.75 }}
          >
            كل الدفعات
          </Button>
        </Stack>
      </Stack>

      <Card sx={{ mb: 2 }}>
        <CardContent>
          <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap sx={{ mb: 0.75 }}>
            <Chip size="small" label={`الحالة: ${advance.status}`} color={advance.status === 'ملغى' ? 'error' : 'success'} sx={{ fontWeight: 700 }} />
            <Chip size="small" label={advance.currency} color="primary" variant="outlined" sx={{ fontWeight: 700 }} />
            {advance.reference && <Chip size="small" label={`المرجع: ${advance.reference}`} variant="outlined" />}
            {advance.paymentDate && <Chip size="small" label={new Date(advance.paymentDate).toLocaleDateString('ar-EG-u-nu-latn')} variant="outlined" />}
          </Stack>
          <Typography variant="body2" color="text.secondary">
            تُضاف جميع دفعات المالك إلى رصيد المشروع الموحّد لهذه العملة، ويتم الصرف مباشرة من المتاح للصرف دون تخصيص يدوي على دفعة محددة.
          </Typography>
          {advance.notes && (
            <Typography variant="body2" sx={{ mt: 1 }}>
              <strong>ملاحظات:</strong> {advance.notes}
            </Typography>
          )}
        </CardContent>
      </Card>

      {message && (
        <Alert severity={message.severity} sx={{ mb: 2 }} onClose={() => setMessage(null)}>
          {message.text}
        </Alert>
      )}

      <MainCard sx={{ mb: 2.5 }}>
        <Grid container spacing={2}>
          <Grid size={{ xs: 6, sm: 3 }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
              قيمة هذه الدفعة
            </Typography>
            <Typography variant="h3" sx={{ fontVariantNumeric: 'tabular-nums' }}>
              {fmt(advance.amount)}
            </Typography>
          </Grid>
          <Grid size={{ xs: 6, sm: 3 }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
              إجمالي الدفعات بالمشروع
            </Typography>
            <Typography variant="h3" color="secondary.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
              {liquidity ? fmt(liquidity.totalReceipts) : '—'}
            </Typography>
          </Grid>
          <Grid size={{ xs: 6, sm: 3 }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
              إجمالي المصروف من الدفعات
            </Typography>
            <Typography variant="h3" color="primary.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
              {liquidity ? fmt(liquidity.netOfficeSpending) : '—'}
            </Typography>
          </Grid>
          <Grid size={{ xs: 6, sm: 3 }}>
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
              المتاح للصرف بالمشروع
            </Typography>
            <Typography
              variant="h3"
              color={liquidity && liquidity.availableLiquidity < 0 ? 'error.main' : 'success.main'}
              sx={{ fontVariantNumeric: 'tabular-nums' }}
            >
              {liquidity ? fmt(liquidity.availableLiquidity) : '—'}
            </Typography>
          </Grid>
        </Grid>
      </MainCard>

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
                  if (file) void uploadAttachment(file);
                  event.target.value = '';
                }}
              />
            </Button>
          </Stack>
        }
      >
        <EmgAttachmentQualityControl
          preserveOriginal={draft.originalQuality}
          onChange={draft.changeQuality}
          attachment={draft.entries[0]?.result}
          disabled={uploading}
        />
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
                    <Button size="small" variant="outlined" onClick={() => void openPreview(file)} startIcon={<IconEye size={14} />}>
                      عرض
                    </Button>
                    <Button
                      size="small"
                      onClick={() => void downloadEmgAttachment(file.id, file.originalFileName)}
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

      <Dialog open={editOpen} onClose={() => !saving && setEditOpen(false)} fullWidth maxWidth="sm">
        <DialogTitle>تعديل الدفعة</DialogTitle>
        <DialogContent dividers>
          {message?.severity === 'error' && <Alert severity="error" sx={{ mb: 1.5 }}>{message.text}</Alert>}
          <Stack component="form" id="advance-edit-form" spacing={2} sx={{ pt: 1 }} onSubmit={saveEdit}>
            <TextField label="اسم العميل" value={editForm.clientName} onChange={(e) => setEditForm({ ...editForm, clientName: e.target.value })} />
            <TextField label="اسم الدافع" value={editForm.payerName} onChange={(e) => setEditForm({ ...editForm, payerName: e.target.value })} />
            <TextField required type="number" inputProps={{ step: 'any' }} label="قيمة الدفعة" value={editForm.amount} onChange={(e) => setEditForm({ ...editForm, amount: e.target.value })} />
            <TextField required type="date" label="تاريخ الدفع" value={editForm.paymentDate} onChange={(e) => setEditForm({ ...editForm, paymentDate: e.target.value })} InputLabelProps={{ shrink: true }} />
            <TextField label="المرجع (اختياري)" value={editForm.reference} onChange={(e) => setEditForm({ ...editForm, reference: e.target.value })} />
            <TextField label="ملاحظات" multiline minRows={2} value={editForm.notes} onChange={(e) => setEditForm({ ...editForm, notes: e.target.value })} />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => !saving && setEditOpen(false)}>إلغاء</Button>
          <Button type="submit" form="advance-edit-form" disabled={saving} variant="contained">
            حفظ
          </Button>
        </DialogActions>
      </Dialog>

      <Dialog open={Boolean(previewFile)} onClose={closePreview} fullWidth maxWidth="lg">
        <DialogTitle sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 2 }}>
          {previewFile?.originalFileName}
          <Button onClick={closePreview}>إغلاق</Button>
        </DialogTitle>
        <DialogContent
          dividers
          sx={{
            minHeight: { xs: 320, md: 560 },
            display: 'grid',
            placeItems: 'center',
            bgcolor: (t) => (t.palette.mode === 'dark' ? 'background.default' : 'grey.100')
          }}
        >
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
                onClick={() => previewFile && void downloadEmgAttachment(previewFile.id, previewFile.originalFileName)}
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
              سيتم إلغاء الأثر المالي لهذه الدفعة مع الاحتفاظ بسجل التدقيق وتحديث رصيد المشروع المتاح للصرف.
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
          <Button onClick={() => setConfirmRemoveOpen(false)} disabled={saving}>
            تراجع
          </Button>
          <Button color="error" variant="contained" disabled={saving || !removeReason.trim()} onClick={() => void confirmRemove()}>
            تأكيد الإلغاء
          </Button>
        </DialogActions>
      </Dialog>
    </Box>
  );
}
