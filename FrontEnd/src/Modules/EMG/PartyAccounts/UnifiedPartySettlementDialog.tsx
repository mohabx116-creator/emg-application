import { useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Stack,
  TextField,
  Typography
} from '@mui/material';
import { IconCash, IconReceipt } from '@tabler/icons-react';
import {
  EmgPartyCurrencySummary,
  EmgPartyKind,
  EmgPartyProjectLiquidity,
  settleEmgPartyProject,
  uploadEmgAttachment
} from 'api/emg';
import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { formatEmgMoney, getLocalIsoDate } from 'utils/emgFormatting';

type Props = {
  open: boolean;
  kind: EmgPartyKind;
  partyId: number;
  partyName: string;
  projectId: number;
  projectName: string;
  balances: EmgPartyCurrencySummary[];
  projectLiquidity: EmgPartyProjectLiquidity[];
  onClose: () => void;
  onSettled: () => void;
};

export default function UnifiedPartySettlementDialog({
  open,
  kind,
  partyId,
  partyName,
  projectId,
  projectName,
  balances,
  projectLiquidity,
  onClose,
  onSettled
}: Props) {
  const payableCurrencies = useMemo(
    () => balances.filter((b) => b.outstandingLiability > 0),
    [balances]
  );

  const [currency, setCurrency] = useState('EGP');
  const [amount, setAmount] = useState('');
  const [paymentDate, setPaymentDate] = useState(getLocalIsoDate());
  const [notes, setNotes] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const draft = useAttachmentPreparation(`party-settle:${kind}:${partyId}:${projectId}:${open}`);
  const attachment = draft.entries[0]?.result?.file;

  useEffect(() => {
    if (!open) return;
    const defaultCur = payableCurrencies[0]?.currency ?? 'EGP';
    setCurrency(defaultCur);
    setAmount('');
    setPaymentDate(getLocalIsoDate());
    setNotes('');
    setError('');
    setSaving(false);
    draft.reset();
  }, [open, partyId, projectId]);

  const currentOutstanding = payableCurrencies.find((b) => b.currency === currency)?.outstandingLiability ?? 0;
  const availableFunding = projectLiquidity.find((l) => l.currency === currency)?.availableLiquidity ?? 0;
  const maxPermitted = Math.max(0, Math.min(currentOutstanding, availableFunding));
  const canPayAll = currentOutstanding > 0 && availableFunding >= currentOutstanding;
  const unit = currency === 'EGP' ? 'ج.م' : currency;

  const handlePayAll = () => {
    if (!canPayAll) return;
    setAmount(String(Number(currentOutstanding.toFixed(2))));
    setError('');
  };

  const handleSubmit = async () => {
    setError('');
    const numericAmount = Number(amount);
    if (!Number.isFinite(numericAmount) || numericAmount <= 0) {
      setError('يرجى إدخال مبلغ سداد موجب.');
      return;
    }
    if (numericAmount > currentOutstanding) {
      setError(`مبلغ السداد يتجاوز الرصيد المستحق (${formatEmgMoney(currentOutstanding, unit)}).`);
      return;
    }
    if (numericAmount > availableFunding) {
      setError(`المتاح للصرف بالمشروع (${formatEmgMoney(availableFunding, unit)}) غير كافٍ لتغطية هذا المبلغ.`);
      return;
    }

    if (!draft.beginSubmit()) return;
    setSaving(true);
    try {
      const result = await settleEmgPartyProject(kind, partyId, projectId, {
        amount: Number(numericAmount.toFixed(2)),
        currency,
        paymentDate,
        notes: notes.trim() || null
      });
      if (attachment) {
        await uploadEmgAttachment(result.entityType, result.paymentId, attachment, { prepared: true }).catch(() => undefined);
      }
      await invalidateEmgFinancialCaches().catch(() => undefined);
      draft.reset();
      onSettled();
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر تنفيذ السداد.');
    } finally {
      draft.endSubmit();
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onClose={() => !saving && onClose()} fullWidth maxWidth="sm">
      <DialogTitle sx={{ fontWeight: 850 }}>دفع المستحقات</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}

          <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'action.hover' }}>
            <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
              {partyName} · {projectName}
            </Typography>
            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={2} sx={{ mt: 0.75, fontVariantNumeric: 'tabular-nums' }}>
              <Typography variant="body2" color="warning.main" sx={{ fontWeight: 700 }}>
                المستحق حاليًا: {formatEmgMoney(currentOutstanding, unit)}
              </Typography>
              <Typography variant="body2" color={availableFunding > 0 ? 'success.main' : 'error.main'} sx={{ fontWeight: 700 }}>
                المتاح للصرف بالمشروع: {formatEmgMoney(availableFunding, unit)}
              </Typography>
            </Stack>
          </Box>

          {payableCurrencies.length > 1 && (
            <TextField
              select
              fullWidth
              size="small"
              label="العملة"
              value={currency}
              onChange={(e) => {
                setCurrency(e.target.value);
                setAmount('');
                setError('');
              }}
              disabled={saving}
            >
              {payableCurrencies.map((b) => (
                <MenuItem key={b.currency} value={b.currency}>
                  {b.currency} — المستحق: {formatEmgMoney(b.outstandingLiability, b.currency === 'EGP' ? 'ج.م' : b.currency)}
                </MenuItem>
              ))}
            </TextField>
          )}

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} alignItems={{ xs: 'stretch', sm: 'flex-start' }}>
            <TextField
              fullWidth
              required
              size="small"
              type="number"
              label={`مبلغ السداد (${currency}) *`}
              helperText={`الحد الأقصى المسموح به: ${formatEmgMoney(maxPermitted, unit)}`}
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
              inputProps={{ min: 0, max: maxPermitted, step: 'any' }}
              disabled={saving || maxPermitted <= 0}
            />
            <Button
              type="button"
              variant="outlined"
              color="success"
              disabled={saving || !canPayAll}
              onClick={handlePayAll}
              sx={{ minHeight: 40, whiteSpace: 'nowrap', fontWeight: 800 }}
            >
              دفع الكل
            </Button>
          </Stack>

          <TextField
            fullWidth
            size="small"
            type="date"
            label="تاريخ الدفع"
            value={paymentDate}
            onChange={(e) => setPaymentDate(e.target.value)}
            InputLabelProps={{ shrink: true }}
            disabled={saving}
          />

          <TextField
            fullWidth
            size="small"
            multiline
            minRows={2}
            label="ملاحظات (اختياري)"
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            disabled={saving}
          />

          <Box>
            <Button
              component="label"
              variant="outlined"
              size="small"
              disabled={saving}
              startIcon={<IconReceipt size={16} />}
            >
              {attachment ? `المرفق: ${attachment.name}` : 'إرفاق إيصال الدفع (اختياري)'}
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
            {draft.entries.length > 0 && (
              <EmgAttachmentQualityControl
                preserveOriginal={draft.originalQuality}
                onChange={draft.changeQuality}
                attachment={draft.entries[0]?.result}
                onClear={() => draft.reset()}
                disabled={saving}
              />
            )}
          </Box>

          <Alert severity="info">
            يتم سداد المستحقات من رصيد دفعات المشروع المتاح للصرف بنفس العملة دون الحاجة لتحديد فاتورة أو دفعة مالك معينة.
          </Alert>
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={saving}>
          إلغاء
        </Button>
        <Button
          variant="contained"
          color="success"
          startIcon={<IconCash size={18} />}
          disabled={saving || draft.preparing || !amount || maxPermitted <= 0}
          onClick={() => void handleSubmit()}
          sx={{ fontWeight: 800 }}
        >
          {saving ? 'جاري السداد...' : 'تأكيد السداد'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
