import { useState } from 'react';
import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import FormControlLabel from '@mui/material/FormControlLabel';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { returnEmgOperation } from 'api/emg';

type ReturnEntityType = 'site-movement' | 'excavation' | 'concrete' | 'steel' | 'finishing';

export type OperationReturnDialogProps = {
  open: boolean;
  entityType: ReturnEntityType;
  entityId: number;
  description: string;
  totalAmount: number;
  currency: string;
  onClose: () => void;
  onReturned?: () => void;
};

export default function OperationReturnDialog({
  open,
  entityType,
  entityId,
  description,
  totalAmount,
  currency,
  onClose,
  onReturned
}: OperationReturnDialogProps) {
  const [returnAmount, setReturnAmount] = useState(String(totalAmount));
  const [returnDate, setReturnDate] = useState(() => new Date().toISOString().slice(0, 10));
  const [reason, setReason] = useState('');
  const [cashRefunded, setCashRefunded] = useState(false);
  const [refundAmount, setRefundAmount] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const handleSubmit = async () => {
    const parsedReturn = Number(returnAmount);
    if (!Number.isFinite(parsedReturn) || parsedReturn <= 0 || parsedReturn > totalAmount) {
      setError(`أدخل قيمة مرتجع صحيحة لا تتجاوز ${totalAmount.toLocaleString('en-US')} ${currency}.`);
      return;
    }
    let parsedRefund: number | undefined;
    if (cashRefunded && refundAmount.trim()) {
      parsedRefund = Number(refundAmount);
      if (!Number.isFinite(parsedRefund) || parsedRefund <= 0 || parsedRefund > parsedReturn) {
        setError('قيمة الاسترداد النقدي يجب أن تكون موجبة ولا تتجاوز قيمة المرتجع.');
        return;
      }
    }

    setSaving(true);
    setError(null);
    try {
      await returnEmgOperation(entityType, entityId, {
        returnAmount: parsedReturn,
        returnDate,
        cashRefunded,
        refundAmount: cashRefunded ? parsedRefund : undefined,
        reason: reason.trim() || undefined
      });
      onReturned?.();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذّر تسجيل المرتجع.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onClose={saving ? undefined : onClose} fullWidth maxWidth="xs">
      <DialogTitle>تسجيل مرتجع عمل</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ pt: 1 }}>
          <Typography variant="body2" color="text.secondary">
            {description} — المتبقي الحالي:{' '}
            <strong dir="ltr">{totalAmount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })} {currency}</strong>
          </Typography>
          {error && <Alert severity="error">{error}</Alert>}
          <TextField
            label={`قيمة المرتجع (${currency})`}
            type="number"
            size="small"
            value={returnAmount}
            onChange={(e) => setReturnAmount(e.target.value)}
            inputProps={{ min: 0.01, max: totalAmount, step: '0.01' }}
            fullWidth
            required
          />
          <TextField
            label="تاريخ المرتجع"
            type="date"
            size="small"
            value={returnDate}
            onChange={(e) => setReturnDate(e.target.value)}
            InputLabelProps={{ shrink: true }}
            fullWidth
          />
          <FormControlLabel
            control={
              <Checkbox
                checked={cashRefunded}
                onChange={(e) => setCashRefunded(e.target.checked)}
                size="small"
              />
            }
            label="تم استرداد مبلغ نقدي فعليًا"
          />
          {cashRefunded && (
            <TextField
              label={`المبلغ المسترد نقديًا (${currency}) — اختياري`}
              type="number"
              size="small"
              value={refundAmount}
              onChange={(e) => setRefundAmount(e.target.value)}
              helperText="اتركه فارغًا إذا كان المسترد يساوي قيمة المرتجع بالكامل"
              inputProps={{ min: 0.01, step: '0.01' }}
              fullWidth
            />
          )}
          <TextField
            label="السبب (اختياري)"
            size="small"
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            multiline
            minRows={2}
            fullWidth
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={saving}>إلغاء</Button>
        <Button variant="contained" color="warning" onClick={handleSubmit} disabled={saving}>
          {saving ? 'جاري الحفظ...' : 'تأكيد المرتجع'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
