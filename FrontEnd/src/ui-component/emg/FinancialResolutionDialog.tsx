import { FormEvent, useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControl,
  FormControlLabel,
  InputLabel,
  MenuItem,
  Radio,
  RadioGroup,
  Select,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { createEmgFinancialResolution, getReceivingCustodians } from 'api/emg';
import { formatEmgMoney } from 'utils/emgFormatting';

export type FinancialResolutionOption = 'refund' | 'credit' | 'reversal' | 'reallocation';
export type RefundRecipientKind = 'office' | 'engineer' | 'direct-owner';

export type ReallocationTargetOption = {
  id: number;
  label: string;
  remainingAmount: number;
  projectId: number;
  currency: string;
};

export type FinancialResolutionSuccess = {
  resolutionId?: number;
  resolutionType: FinancialResolutionOption;
  amount: number;
  remainingUnresolved?: number;
  currency: string;
  projectId: number | null;
  targetEntityId?: number;
};

type Props = {
  open: boolean;
  onClose: () => void;
  entityType: 'supplier-payment' | 'contractor-payment';
  entityId: number;
  projectId: number | null;
  paymentAmount: number;
  currency?: string;
  partyLabel: string;
  targetEntityType: 'supplier-supply' | 'contractor-statement';
  targetEntityLabel: string;
  eligibleTargets: ReallocationTargetOption[];
  onSuccess: (result: FinancialResolutionSuccess) => Promise<void> | void;
};

const RESOLUTION_OPTIONS: Array<{
  value: FinancialResolutionOption;
  title: string;
  hint: string;
}> = [
  {
    value: 'refund',
    title: 'الطرف الآخر رجّع الفلوس بالفعل',
    hint: 'تسجيل استرداد فعلي للأموال مع تحديد الجهة التي استلمت المبلغ.'
  },
  {
    value: 'credit',
    title: 'الفلوس لسه عند الطرف الآخر',
    hint: 'الاحتفاظ بالمبلغ كرصيد متاح لدى الطرف الآخر لاستخدامه في عملية أخرى لاحقًا.'
  },
  {
    value: 'reversal',
    title: 'الدفعة اتسجلت بالغلط',
    hint: 'الدفعة لم تحدث فعليًا؛ سيتم إلغاء أثرها المالي بالكامل دون إنشاء حركة نقدية جديدة.'
  },
  {
    value: 'reallocation',
    title: 'احسب جزءًا منها أو كلها على عملية أخرى',
    hint: 'تحويل جزء من الدفعة أو كاملها إلى التزام مؤهل لنفس الطرف والمشروع والعملة دون إنشاء دفعة نقدية جديدة.'
  }
];

export default function FinancialResolutionDialog({
  open,
  onClose,
  entityType,
  entityId,
  projectId,
  paymentAmount,
  currency = 'EGP',
  partyLabel,
  targetEntityType,
  targetEntityLabel,
  eligibleTargets,
  onSuccess
}: Props) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));

  const [resolutionType, setResolutionType] = useState<FinancialResolutionOption>('refund');
  const [amount, setAmount] = useState('');
  const [reason, setReason] = useState('');
  const [reference, setReference] = useState('');
  const [recipientKind, setRecipientKind] = useState<RefundRecipientKind>('office');
  const [receivingCustodianId, setReceivingCustodianId] = useState<string>('');
  const [targetEntityId, setTargetEntityId] = useState<string>('');
  const [custodians, setCustodians] = useState<Array<{ id: number; displayName: string }>>([]);
  const [loadingCustodians, setLoadingCustodians] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (!open) return;
    setResolutionType('refund');
    setAmount(paymentAmount > 0 ? String(paymentAmount) : '');
    setReason('');
    setReference('');
    setRecipientKind('office');
    setReceivingCustodianId('');
    setTargetEntityId('');
    setError('');
  }, [open, entityId, paymentAmount]);

  useEffect(() => {
    if (!open || !projectId) {
      setCustodians([]);
      return;
    }
    let active = true;
    setLoadingCustodians(true);
    getReceivingCustodians(projectId)
      .then((list) => {
        if (active) setCustodians(Array.isArray(list) ? list : []);
      })
      .catch(() => {
        if (active) setCustodians([]);
      })
      .finally(() => {
        if (active) setLoadingCustodians(false);
      });
    return () => {
      active = false;
    };
  }, [open, projectId]);

  useEffect(() => {
    if (resolutionType === 'reversal') {
      setAmount(paymentAmount > 0 ? String(paymentAmount) : '');
    }
    setError('');
  }, [resolutionType, paymentAmount]);

  const selectedTarget = useMemo(
    () => eligibleTargets.find((item) => String(item.id) === targetEntityId) || null,
    [eligibleTargets, targetEntityId]
  );

  const numericAmount = Number(amount);
  const maxAllowedAmount = useMemo(() => {
    if (resolutionType === 'reallocation' && selectedTarget) {
      return Math.min(paymentAmount, selectedTarget.remainingAmount);
    }
    return paymentAmount;
  }, [resolutionType, selectedTarget, paymentAmount]);

  const validationError = useMemo(() => {
    if (!reason.trim()) return 'يرجى كتابة سبب واضح للتوضيح في سجل التدقيق.';
    if (!Number.isFinite(numericAmount) || numericAmount <= 0) return 'يجب إدخال مبلغ أكبر من صفر.';
    if (resolutionType === 'reversal' && Math.round(numericAmount * 100) !== Math.round(paymentAmount * 100)) {
      return 'إلغاء الدفعة المسجلة بالخطأ يشمل كامل قيمة الدفعة المسجلة.';
    }
    if (numericAmount - paymentAmount > 0.001) {
      return `المبلغ يتجاوز قيمة الدفعة الأصلية (${formatEmgMoney(paymentAmount, currency)}).`;
    }
    if (resolutionType === 'refund' && recipientKind === 'engineer' && !receivingCustodianId) {
      return 'اختر المهندس المؤهل الذي استلم المبلغ فعليًا.';
    }
    if (resolutionType === 'reallocation') {
      if (eligibleTargets.length === 0) {
        return `لا يوجد ${targetEntityLabel} مؤهل بنفس الطرف والمشروع والعملة لإعادة التخصيص عليه.`;
      }
      if (!selectedTarget) return `اختر ${targetEntityLabel} المستهدف.`;
      if (numericAmount - selectedTarget.remainingAmount > 0.001) {
        return `المبلغ يتجاوز المتبقي على ${targetEntityLabel} المستهدف (${formatEmgMoney(selectedTarget.remainingAmount, currency)}).`;
      }
    }
    return '';
  }, [
    reason,
    numericAmount,
    resolutionType,
    paymentAmount,
    currency,
    recipientKind,
    receivingCustodianId,
    eligibleTargets.length,
    targetEntityLabel,
    selectedTarget
  ]);

  const handleSubmit = async (event: FormEvent) => {
    event.preventDefault();
    if (saving) return;
    if (validationError) {
      setError(validationError);
      return;
    }

    setSaving(true);
    setError('');
    try {
      const payload: Record<string, unknown> = {
        resolutionType,
        amount: Math.round(numericAmount * 100) / 100,
        currency,
        reason: reason.trim()
      };

      if (resolutionType === 'refund') {
        if (reference.trim()) payload.reference = reference.trim();
        if (recipientKind === 'direct-owner') {
          payload.directOwnerRecipient = true;
          payload.receivingCustodianId = null;
        } else if (recipientKind === 'engineer') {
          payload.directOwnerRecipient = false;
          payload.receivingCustodianId = Number(receivingCustodianId);
        } else {
          payload.directOwnerRecipient = false;
          payload.receivingCustodianId = null;
        }
      } else if (resolutionType === 'reallocation' && selectedTarget) {
        payload.targetEntityType = targetEntityType;
        payload.targetEntityId = selectedTarget.id;
      }

      const response = await createEmgFinancialResolution(entityType, entityId, payload);
      const rawId = Number(response?.resolutionId ?? response?.ResolutionId);
      const rawRemaining = Number(response?.remainingUnresolved ?? response?.RemainingUnresolved);

      await onSuccess({
        resolutionId: Number.isFinite(rawId) && rawId > 0 ? rawId : undefined,
        resolutionType,
        amount: Math.round(numericAmount * 100) / 100,
        remainingUnresolved: Number.isFinite(rawRemaining) ? rawRemaining : undefined,
        currency,
        projectId,
        targetEntityId: selectedTarget?.id
      });
      onClose();
    } catch (err: any) {
      const checks = err?.response?.data?.checks;
      const checkText = Array.isArray(checks) && checks.length > 0 ? checks.join(' — ') : '';
      setError(checkText || err?.response?.data?.message || err?.message || 'تعذر تنفيذ المعالجة المالية للدفعة.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={() => !saving && onClose()}
      fullWidth
      maxWidth="sm"
      fullScreen={downSM}
      aria-labelledby="financial-resolution-dialog-title"
    >
      <DialogTitle id="financial-resolution-dialog-title">معالجة دفعة {partyLabel}</DialogTitle>
      <DialogContent dividers>
        <Box component="form" id="financial-resolution-form" onSubmit={handleSubmit}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}

            <Alert severity="info">
              قيمة الدفعة المسجلة: <strong>{formatEmgMoney(paymentAmount, currency)}</strong>. اختر ما حدث فعليًا على أرض الواقع؛ لن يتم إنشاء
              دفعة نقدية جديدة.
            </Alert>

            <Box>
              <Typography variant="subtitle1" fontWeight={700} sx={{ mb: 1 }}>
                الفلوس اللي اتدفعت حصل فيها إيه؟
              </Typography>
              <RadioGroup
                value={resolutionType}
                onChange={(e) => setResolutionType(e.target.value as FinancialResolutionOption)}
              >
                <Stack spacing={1}>
                  {RESOLUTION_OPTIONS.map((option) => (
                    <Box
                      key={option.value}
                      sx={{
                        border: '1px solid',
                        borderColor: resolutionType === option.value ? 'primary.main' : 'divider',
                        borderRadius: 1.5,
                        px: 1.5,
                        py: 0.75,
                        bgcolor: resolutionType === option.value ? 'action.selected' : 'transparent'
                      }}
                    >
                      <FormControlLabel
                        value={option.value}
                        control={<Radio size="small" />}
                        label={
                          <Box>
                            <Typography variant="body1" fontWeight={700}>
                              {option.title}
                            </Typography>
                            <Typography variant="caption" color="text.secondary">
                              {option.hint}
                            </Typography>
                          </Box>
                        }
                        sx={{ m: 0, width: '100%', alignItems: 'flex-start' }}
                      />
                    </Box>
                  ))}
                </Stack>
              </RadioGroup>
            </Box>

            {resolutionType === 'refund' && (
              <Box>
                <Typography variant="subtitle2" fontWeight={700} sx={{ mb: 1 }}>
                  مين استلم الفلوس؟
                </Typography>
                <RadioGroup
                  value={recipientKind}
                  onChange={(e) => {
                    const next = e.target.value as RefundRecipientKind;
                    setRecipientKind(next);
                    if (next !== 'engineer') setReceivingCustodianId('');
                  }}
                >
                  <FormControlLabel value="office" control={<Radio size="small" />} label="المكتب" />
                  <FormControlLabel
                    value="engineer"
                    control={<Radio size="small" />}
                    label="مهندس مؤهل لاستلام عهدة المشروع"
                  />
                  <FormControlLabel value="direct-owner" control={<Radio size="small" />} label="المالك مباشرة" />
                </RadioGroup>

                {recipientKind === 'engineer' && (
                  <FormControl fullWidth size="small" sx={{ mt: 1 }} required>
                    <InputLabel>المهندس المستلم للعهدة</InputLabel>
                    <Select
                      label="المهندس المستلم للعهدة"
                      value={receivingCustodianId}
                      onChange={(e) => setReceivingCustodianId(String(e.target.value))}
                      disabled={loadingCustodians}
                    >
                      {custodians.length === 0 && (
                        <MenuItem value="" disabled>
                          {loadingCustodians ? 'جاري تحميل أمناء العهدة...' : 'لا يوجد مهندس مؤهل لاستلام العهدة في هذا المشروع'}
                        </MenuItem>
                      )}
                      {custodians.map((c) => (
                        <MenuItem key={c.id} value={String(c.id)}>
                          {c.displayName}
                        </MenuItem>
                      ))}
                    </Select>
                  </FormControl>
                )}

                {recipientKind === 'direct-owner' && (
                  <Alert severity="info" sx={{ mt: 1 }}>
                    سيتم تسجيل عودة المبلغ مباشرة إلى المالك دون إضافته إلى عهدة المكتب أو المهندس.
                  </Alert>
                )}
              </Box>
            )}

            {resolutionType === 'reallocation' && (
              <Stack spacing={1.5}>
                {eligibleTargets.length === 0 ? (
                  <Alert severity="warning">
                    لا يوجد {targetEntityLabel} مؤهل لنفس الطرف والمشروع والعملة برصيد متبقٍ حاليًا.
                  </Alert>
                ) : (
                  <>
                    <FormControl fullWidth size="small" required>
                      <InputLabel>{targetEntityLabel} المستهدف</InputLabel>
                      <Select
                        label={`${targetEntityLabel} المستهدف`}
                        value={targetEntityId}
                        onChange={(e) => {
                          const nextId = String(e.target.value);
                          setTargetEntityId(nextId);
                          const chosen = eligibleTargets.find((t) => String(t.id) === nextId);
                          if (chosen) {
                            const suggested = Math.min(paymentAmount, chosen.remainingAmount);
                            setAmount(String(Math.round(suggested * 100) / 100));
                          }
                        }}
                      >
                        {eligibleTargets.map((t) => (
                          <MenuItem key={t.id} value={String(t.id)}>
                            {t.label} — المتبقي: {formatEmgMoney(t.remainingAmount, t.currency)}
                          </MenuItem>
                        ))}
                      </Select>
                    </FormControl>
                    {selectedTarget && (
                      <Alert severity="info">
                        المتبقي على {targetEntityLabel} المستهدف:{' '}
                        <strong>{formatEmgMoney(selectedTarget.remainingAmount, selectedTarget.currency)}</strong> · الحد الأقصى المسموح
                        للتخصيص: <strong>{formatEmgMoney(maxAllowedAmount, currency)}</strong>.
                      </Alert>
                    )}
                  </>
                )}
              </Stack>
            )}

            {resolutionType === 'reversal' && (
              <Alert severity="warning">
                تؤكد هذه الخطوة أن الدفعة سُجلت بالخطأ ولم تُدفع فعليًا، وسيُعكس كامل مبلغها ({formatEmgMoney(paymentAmount, currency)}) مع
                الاحتفاظ بالسجل في التدقيق.
              </Alert>
            )}

            <TextField
              required
              fullWidth
              type="number"
              label={resolutionType === 'reallocation' ? 'المبلغ المراد تحويله' : 'المبلغ'}
              value={amount}
              disabled={resolutionType === 'reversal'}
              onChange={(e) => setAmount(e.target.value)}
              inputProps={{ min: 0.01, max: maxAllowedAmount, step: '0.01' }}
              helperText={
                resolutionType === 'reversal'
                  ? 'يشمل كامل قيمة الدفعة المسجلة.'
                  : `الحد الأقصى المتاح: ${formatEmgMoney(maxAllowedAmount, currency)}`
              }
            />

            {resolutionType === 'refund' && (
              <TextField
                fullWidth
                label="مرجع الاسترداد (اختياري)"
                value={reference}
                onChange={(e) => setReference(e.target.value)}
              />
            )}

            <TextField
              required
              fullWidth
              multiline
              minRows={2}
              label="السبب"
              placeholder="اكتب سبب الإجراء بوضوح..."
              value={reason}
              onChange={(e) => setReason(e.target.value)}
            />
          </Stack>
        </Box>
      </DialogContent>
      <DialogActions sx={{ flexWrap: 'wrap', gap: 1 }}>
        <Button onClick={onClose} disabled={saving}>
          تراجع
        </Button>
        <Button
          type="submit"
          form="financial-resolution-form"
          variant="contained"
          disabled={saving || Boolean(validationError)}
          startIcon={saving ? <CircularProgress size={16} color="inherit" /> : undefined}
        >
          {saving ? 'جاري الحفظ...' : 'تأكيد المعالجة'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
