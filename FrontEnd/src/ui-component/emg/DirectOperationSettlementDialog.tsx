import { useEffect, useState } from 'react';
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
import {
  createEmgContractorPayment,
  createEmgSiteMovementSettlement,
  createEmgSupplierPayment
} from 'api/emg';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import PayingCustodian from 'Modules/EMG/PayingCustodian';
import { formatEmgMoney, getLocalIsoDate } from 'utils/emgFormatting';

export type DirectSettlementContext = {
  kind: 'supplier' | 'contractor' | 'site-movement';
  projectId: number;
  partyId?: number | null;
  partyName?: string;
  description: string;
  currency?: string;
  totalAmount?: number;
  outstandingAmount?: number;
  invoiceId?: number | null;
  supplyId?: number | null;
  siteMovementId?: number | null;
  contractorStatementId?: number | null;
  sourceEntityType?: string | null;
  sourceEntityId?: number | null;
};

type Props = {
  open: boolean;
  context: DirectSettlementContext | null;
  onClose: () => void;
  onSettled?: () => void;
};

export default function DirectOperationSettlementDialog({ open, context, onClose, onSettled }: Props) {
  const [amount, setAmount] = useState('');
  const [paymentDate, setPaymentDate] = useState(getLocalIsoDate());
  const [paymentSource, setPaymentSource] = useState<'مكتب' | 'مهندس' | 'مالك مباشر'>('مكتب');
  const [payingCustodianId, setPayingCustodianId] = useState<number | null>(null);
  const [paymentMethod, setPaymentMethod] = useState('نقدي');
  const [reference, setReference] = useState('');
  const [notes, setNotes] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  const currency = (context?.currency || 'EGP').toUpperCase();
  const suggestedAmount = context?.outstandingAmount ?? context?.totalAmount ?? 0;

  useEffect(() => {
    if (!open || !context) return;
    setError('');
    setSaving(false);
    setAmount(suggestedAmount > 0 ? String(Number(suggestedAmount.toFixed(2))) : '');
    setPaymentDate(getLocalIsoDate());
    setPaymentSource('مكتب');
    setPayingCustodianId(null);
    setPaymentMethod('نقدي');
    setReference('');
    setNotes('');
  }, [open, context?.kind, context?.partyId, context?.invoiceId, context?.supplyId, context?.siteMovementId, context?.sourceEntityType, context?.sourceEntityId]);

  if (!context) return null;

  const handleSubmit = async () => {
    setError('');
    const numericAmount = Number(amount);
    if (!Number.isFinite(numericAmount) || numericAmount <= 0) {
      setError('يرجى إدخال مبلغ سداد موجب.');
      return;
    }
    if (paymentSource === 'مهندس' && !payingCustodianId) {
      setError('يرجى اختيار المهندس صاحب العهدة.');
      return;
    }

    setSaving(true);
    try {
      if (context.kind === 'supplier') {
        if (!context.partyId) throw new Error('المورد غير محدد.');
        const payload: Record<string, unknown> = {
          projectId: context.projectId,
          amount: Number(numericAmount.toFixed(2)),
          paymentDate,
          paymentMethod,
          paymentSource,
          reference: reference.trim() || null,
          notes: notes.trim() || null,
          ...(paymentSource === 'مهندس' ? { custody: { payingCustodianId, financedAmount: 0 } } : {})
        };
        if (context.invoiceId) {
          payload.invoiceId = context.invoiceId;
        } else if (context.supplyId) {
          payload.supplyId = context.supplyId;
        } else if (context.sourceEntityType && context.sourceEntityId) {
          payload.sourceEntityType = context.sourceEntityType;
          payload.sourceEntityId = context.sourceEntityId;
        }
        await createEmgSupplierPayment(context.partyId, payload);
      } else if (context.kind === 'contractor') {
        if (!context.partyId) throw new Error('المقاول غير محدد.');
        const payload: Record<string, unknown> = {
          projectId: context.projectId,
          amount: Number(numericAmount.toFixed(2)),
          currency,
          paymentDate,
          paymentMethod,
          paymentSource,
          reference: reference.trim() || null,
          notes: notes.trim() || null,
          ...(paymentSource === 'مهندس' ? { custody: { payingCustodianId, financedAmount: 0 } } : {})
        };
        if (context.contractorStatementId) {
          payload.contractorStatementId = context.contractorStatementId;
        } else if (context.siteMovementId) {
          payload.siteMovementId = context.siteMovementId;
        } else if (context.sourceEntityType && context.sourceEntityId) {
          payload.sourceEntityType = context.sourceEntityType;
          payload.sourceEntityId = context.sourceEntityId;
        }
        await createEmgContractorPayment(context.partyId, payload);
      } else {
        const movementId = context.siteMovementId ?? context.sourceEntityId;
        if (!movementId) throw new Error('حركة الموقع غير محددة.');
        await createEmgSiteMovementSettlement(movementId, {
          amount: Number(numericAmount.toFixed(2)),
          paymentDate,
          paymentMethod,
          paymentSource,
          reference: reference.trim() || null,
          notes: notes.trim() || null,
          ...(paymentSource === 'مهندس' ? { custody: { payingCustodianId, financedAmount: 0 } } : {})
        });
      }

      await invalidateEmgFinancialCaches().catch(() => undefined);
      onSettled?.();
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر تسجيل السداد.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onClose={() => !saving && onClose()} fullWidth maxWidth="sm">
      <DialogTitle sx={{ fontWeight: 800 }}>تسجيل سداد</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          {error && <Alert severity="error">{error}</Alert>}

          <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'action.hover' }}>
            <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
              {context.description}
            </Typography>
            <Stack direction="row" spacing={2} flexWrap="wrap" sx={{ mt: 0.5, fontVariantNumeric: 'tabular-nums' }}>
              {context.partyName && (
                <Typography variant="caption" color="text.secondary">
                  الطرف: <strong>{context.partyName}</strong>
                </Typography>
              )}
              {typeof context.totalAmount === 'number' && (
                <Typography variant="caption" color="text.secondary">
                  قيمة الالتزام: <strong>{formatEmgMoney(context.totalAmount, currency)}</strong>
                </Typography>
              )}
              {typeof context.outstandingAmount === 'number' && (
                <Typography variant="caption" color="warning.main">
                  المتبقي للسداد: <strong>{formatEmgMoney(context.outstandingAmount, currency)}</strong>
                </Typography>
              )}
            </Stack>
          </Box>

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <TextField
              fullWidth
              required
              size="small"
              type="number"
              label={`مبلغ السداد (${currency}) *`}
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
              inputProps={{ min: 0, step: 'any' }}
              disabled={saving}
            />
            <TextField
              fullWidth
              size="small"
              type="date"
              label="تاريخ السداد"
              value={paymentDate}
              onChange={(e) => setPaymentDate(e.target.value)}
              InputLabelProps={{ shrink: true }}
              disabled={saving}
            />
          </Stack>

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <TextField
              select
              fullWidth
              size="small"
              label="مصدر الدفع *"
              value={paymentSource}
              onChange={(e) => {
                const next = e.target.value as 'مكتب' | 'مهندس' | 'مالك مباشر';
                setPaymentSource(next);
                if (next !== 'مهندس') setPayingCustodianId(null);
              }}
              disabled={saving}
            >
              <MenuItem value="مكتب">مكتب (عهدة المكتب)</MenuItem>
              <MenuItem value="مهندس">مهندس (عهدة مهندس الموقع)</MenuItem>
              <MenuItem value="مالك مباشر">مالك مباشر (دفع مباشر من المالك)</MenuItem>
            </TextField>

            <TextField
              select
              fullWidth
              size="small"
              label="طريقة الدفع"
              value={paymentMethod}
              onChange={(e) => setPaymentMethod(e.target.value)}
              disabled={saving}
            >
              <MenuItem value="نقدي">نقدي</MenuItem>
              <MenuItem value="تحويل بنكي">تحويل بنكي</MenuItem>
              <MenuItem value="شيك">شيك</MenuItem>
              <MenuItem value="إنستاباي">إنستاباي</MenuItem>
            </TextField>
          </Stack>

          {paymentSource === 'مهندس' && (
            <PayingCustodian projectId={context.projectId} value={payingCustodianId} change={setPayingCustodianId} />
          )}

          <TextField
            fullWidth
            size="small"
            label="المرجع / رقم الإيصال (اختياري)"
            value={reference}
            onChange={(e) => setReference(e.target.value)}
            disabled={saving}
          />

          <TextField
            fullWidth
            size="small"
            label="ملاحظات (اختياري)"
            value={notes}
            onChange={(e) => setNotes(e.target.value)}
            disabled={saving}
          />
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button onClick={onClose} disabled={saving}>
          إلغاء
        </Button>
        <Button variant="contained" onClick={() => void handleSubmit()} disabled={saving || !amount}>
          {saving ? 'جاري التسجيل...' : 'تأكيد السداد'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
