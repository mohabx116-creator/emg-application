import { useEffect, useState } from 'react';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Stack, TextField, Typography } from '@mui/material';
import { IconReceipt } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import axios from 'utils/axios';
import { uploadEmgAttachment } from 'api/emg';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import useAuth from 'hooks/useAuth';
import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { hasPermission } from '../roleAccess';

type Fee = { id: number; amount: number; currency: string; paymentDate: string; fundingSource: string; reference: string; notes?: string; status: string };
const empty = () => ({ amount: '', currency: 'EGP', paymentDate: new Date().toLocaleDateString('en-CA'), notes: '' });

export default function OfficeFeePayments({
  projectId,
  arabic,
  readOnly = false,
  onChange
}: {
  projectId: number;
  arabic: boolean;
  readOnly?: boolean;
  onChange: () => void;
}) {
  const { user } = useAuth();
  const label = (ar: string, en: string) => (arabic ? ar : en);
  const path = `/api/final-accounts/projects/${projectId}/office-fee-payments`;
  const [open, setOpen] = useState(false);
  const [rows, setRows] = useState<Fee[]>([]);
  const [form, setForm] = useState(empty);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [cancelTarget, setCancelTarget] = useState<Fee | null>(null);
  const [cancelReason, setCancelReason] = useState('');
  const [revision, refresh] = useState(0);
  const draft = useAttachmentPreparation(`office-fee:${projectId}:${open}`);
  const attachment = draft.entries[0]?.result?.file;

  useEffect(() => {
    if (!open) return;
    const abort = new AbortController();
    axios
      .get<Fee[]>(path, { signal: abort.signal })
      .then((r) => setRows(r.data))
      .catch((err: any) => {
        if (!abort.signal.aborted) setError(err?.response?.data?.message || label('تعذر تحميل مقبوضات أتعاب المكتب.', 'Failed to load office fee receipts.'));
      });
    return () => abort.abort();
  }, [open, path, revision]);

  async function submitFee(event: React.FormEvent) {
    event.preventDefault();
    if (readOnly || busy) return;
    if (!draft.beginSubmit()) return;
    setBusy(true);
    setError('');
    try {
      const payload = {
        amount: Number(form.amount),
        currency: form.currency,
        paymentDate: form.paymentDate,
        fundingSource: 'مالك مباشر',
        reference: '',
        notes: form.notes.trim() || null
      };
      const res = await axios.post<Fee>(path, payload);
      if (attachment && res.data?.id) {
        await uploadEmgAttachment('office-fee-payment', res.data.id, attachment, { prepared: true }).catch(() => undefined);
      }
      setForm(empty());
      draft.reset();
      refresh((v) => v + 1);
      await invalidateEmgFinancialCaches().catch(() => undefined);
      onChange();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || label('تعذر حفظ مقبوض أتعاب المكتب.', 'Failed to save office fee receipt.'));
    } finally {
      draft.endSubmit();
      setBusy(false);
    }
  }

  return (
    <MainCard sx={{ my: 2 }}>
      <Button aria-expanded={open} onClick={() => setOpen(!open)} sx={{ fontWeight: 800 }}>
        {label('تحصيل أتعاب المكتب (مستقل عن دفعات المشروع)', 'Office fee receipts')}
      </Button>
      {open && (
        <Stack spacing={2} sx={{ mt: 1.5 }}>
          {error && <Alert severity="error">{error}</Alert>}
          {!readOnly && hasPermission(user, 'final-accounts.office-fees.pay') && (
            <Stack component="form" spacing={1.25} onSubmit={(e) => void submitFee(e)}>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25}>
                <TextField
                  required
                  fullWidth
                  size="small"
                  type="number"
                  label={label('المبلغ', 'Amount')}
                  inputProps={{ min: 0.01, step: 0.01 }}
                  value={form.amount}
                  onChange={(e) => setForm({ ...form, amount: e.target.value })}
                />
                <TextField
                  select
                  fullWidth
                  size="small"
                  label={label('العملة', 'Currency')}
                  value={form.currency}
                  onChange={(e) => setForm({ ...form, currency: e.target.value })}
                >
                  <MenuItem value="EGP">EGP</MenuItem>
                  <MenuItem value="USD">USD</MenuItem>
                </TextField>
                <TextField
                  required
                  fullWidth
                  size="small"
                  type="date"
                  label={label('التاريخ', 'Date')}
                  InputLabelProps={{ shrink: true }}
                  value={form.paymentDate}
                  onChange={(e) => setForm({ ...form, paymentDate: e.target.value })}
                />
              </Stack>
              <TextField
                fullWidth
                size="small"
                label={label('ملاحظات (اختياري)', 'Notes (optional)')}
                value={form.notes}
                onChange={(e) => setForm({ ...form, notes: e.target.value })}
              />
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ xs: 'stretch', sm: 'center' }}>
                <Button component="label" variant="outlined" size="small" disabled={busy} startIcon={<IconReceipt size={16} />}>
                  {attachment ? `المرفق: ${attachment.name}` : label('إرفاق إيصال (اختياري)', 'Attach receipt (optional)')}
                  <input
                    hidden
                    type="file"
                    accept=".pdf,.jpg,.jpeg,.png,.webp"
                    onChange={(e) => {
                      const file = e.target.files?.[0];
                      if (file) void draft.select([file]);
                      e.currentTarget.value = '';
                    }}
                  />
                </Button>
                <Button disabled={busy || draft.preparing} variant="contained" type="submit" sx={{ fontWeight: 800 }}>
                  {label('تسجيل مقبوض أتعاب', 'Record office fee receipt')}
                </Button>
              </Stack>
              {draft.entries.length > 0 && (
                <EmgAttachmentQualityControl
                  preserveOriginal={draft.originalQuality}
                  onChange={draft.changeQuality}
                  attachment={draft.entries[0]?.result}
                  onClear={() => draft.reset()}
                  disabled={busy}
                />
              )}
            </Stack>
          )}
          {rows.map((row) => (
            <Stack key={row.id} direction={{ xs: 'column', sm: 'row' }} spacing={1} alignItems={{ xs: 'flex-start', sm: 'center' }}>
              <Typography variant="body2" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                {row.amount} {row.currency} · {row.paymentDate.slice(0, 10)} · {row.status}
                {row.notes ? ` · ${row.notes}` : ''}
              </Typography>
              {!readOnly && row.status !== 'ملغى' && hasPermission(user, 'transactions.cancel') && (
                <Button size="small" disabled={busy} color="error" onClick={() => { setCancelTarget(row); setCancelReason(''); }}>
                  {label('حذف العملية', 'Cancel')}
                </Button>
              )}
            </Stack>
          ))}
        </Stack>
      )}
      <Dialog open={cancelTarget !== null} onClose={() => !busy && setCancelTarget(null)} fullWidth maxWidth="sm">
        <DialogTitle>{label('حذف عملية أتعاب المكتب', 'Cancel office fee receipt')}</DialogTitle>
        <DialogContent>
          <Typography sx={{ mb: 2 }}>
            {label('سيتم عكس الأثر المالي لهذه العملية مع الاحتفاظ بسجل التدقيق الداخلي.', 'The financial effect will be reversed while preserving audit history.')}
          </Typography>
          <TextField autoFocus required fullWidth multiline minRows={2} label={label('السبب', 'Reason')} value={cancelReason} onChange={(e) => setCancelReason(e.target.value)} />
        </DialogContent>
        <DialogActions>
          <Button disabled={busy} onClick={() => setCancelTarget(null)}>{label('تراجع', 'Back')}</Button>
          <Button
            disabled={busy || cancelReason.trim().length === 0}
            color="error"
            variant="contained"
            onClick={async () => {
              if (!cancelTarget) return;
              setBusy(true);
              try {
                await axios.delete(`${path}/${cancelTarget.id}`, { data: { reason: cancelReason.trim() } });
                setCancelTarget(null);
                refresh((v) => v + 1);
                await invalidateEmgFinancialCaches().catch(() => undefined);
                onChange();
              } catch (err: any) {
                setError(err?.response?.data?.message || label('تعذر حذف العملية.', 'Cancellation failed.'));
              } finally {
                setBusy(false);
              }
            }}
          >
            {label('تأكيد الحذف', 'Confirm')}
          </Button>
        </DialogActions>
      </Dialog>
    </MainCard>
  );
}
