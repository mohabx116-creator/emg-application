import { useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  CircularProgress,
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
  allocateEmgAdvance,
  getEmgAdvanceAllocationTargets,
  getEmgAdvances,
  type EmgAdvance,
  type EmgAdvanceAllocationTarget
} from 'api/emg';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import { formatEmgMoney, getLocalIsoDate } from 'utils/emgFormatting';

export type AllocationTargetContext = {
  kind: 'movement' | 'supplier' | 'excavation' | 'concrete' | 'steel' | 'finishing' | 'supplier-supply' | 'supplier-invoice' | 'contractor-statement';
  id: number;
  description: string;
  totalAmount: number;
  currency?: string;
  accountCategory?: string;
};

type Props = {
  open: boolean;
  projectId: number;
  target?: AllocationTargetContext | null;
  fixedAdvanceId?: number | null;
  eligibleCategories?: string[];
  onClose: () => void;
  onAllocated?: () => void;
};

const DEFAULT_CATEGORIES = [
  'الموقع',
  'العرب',
  'المقاول',
  'المحطة',
  'الحديد',
  'المباني',
  'المحارة',
  'العزل',
  'الكهرباء',
  'السباكة',
  'الجبس',
  'الأرضيات',
  'المكتب'
];

export default function FundingAllocationDialog({
  open,
  projectId,
  target = null,
  fixedAdvanceId = null,
  eligibleCategories,
  onClose,
  onAllocated
}: Props) {
  const [advances, setAdvances] = useState<EmgAdvance[]>([]);
  const [loadingAdvances, setLoadingAdvances] = useState(false);
  const [selectedAdvanceId, setSelectedAdvanceId] = useState<string>('');
  const [targets, setTargets] = useState<EmgAdvanceAllocationTarget[]>([]);
  const [loadingTargets, setLoadingTargets] = useState(false);
  const [accountCategory, setAccountCategory] = useState<string>('');
  const [amount, setAmount] = useState<string>('');
  const [allocationDate, setAllocationDate] = useState<string>(getLocalIsoDate());
  const [notes, setNotes] = useState<string>('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string>('');

  const targetCurrency = (target?.currency || 'EGP').toUpperCase();
  const categories = eligibleCategories?.length ? eligibleCategories : DEFAULT_CATEGORIES;

  useEffect(() => {
    if (!open || !projectId) return;
    let active = true;
    setError('');
    setSaving(false);
    setSelectedAdvanceId(fixedAdvanceId ? String(fixedAdvanceId) : '');
    setTargets([]);
    setAccountCategory(target?.accountCategory && categories.includes(target.accountCategory) ? target.accountCategory : '');
    setAmount('');
    setAllocationDate(getLocalIsoDate());
    setNotes(target ? `تخصيص تمويلي: ${target.description}` : '');
    setLoadingAdvances(true);
    void getEmgAdvances(projectId)
      .then((list) => {
        if (!active) return;
        const eligible = list.filter(
          (a) =>
            (a.status === 'مرحّل' || a.status === 'معتمد') &&
            a.unallocatedAmount > 0 &&
            (!target || (a.currency || 'EGP').toUpperCase() === targetCurrency)
        );
        setAdvances(eligible);
      })
      .catch((err: any) => {
        if (active) setError(err?.response?.data?.message || 'تعذر تحميل دفعات التمويل المتاحة.');
      })
      .finally(() => {
        if (active) setLoadingAdvances(false);
      });
    return () => {
      active = false;
    };
  }, [open, projectId, fixedAdvanceId, target?.kind, target?.id, targetCurrency]);

  const selectedAdvance = useMemo(
    () => advances.find((a) => String(a.id) === selectedAdvanceId) ?? null,
    [advances, selectedAdvanceId]
  );

  useEffect(() => {
    if (!open || !selectedAdvanceId) {
      setTargets([]);
      return;
    }
    let active = true;
    setLoadingTargets(true);
    setError('');
    void getEmgAdvanceAllocationTargets(Number(selectedAdvanceId))
      .then((list) => {
        if (!active) return;
        setTargets(list);
        if (target) {
          const matchKind = target.kind === 'supplier-invoice' ? 'movement' : target.kind;
          const matched = list.find((t) => t.kind === matchKind && t.id === target.id);
          if (matched) {
            if (!accountCategory && matched.accountCategory) {
              setAccountCategory(matched.accountCategory);
            }
            const maxAllowed = Math.min(matched.remaining, selectedAdvance?.unallocatedAmount ?? matched.remaining);
            if (maxAllowed > 0) {
              setAmount(String(Number(maxAllowed.toFixed(2))));
            }
          }
        }
      })
      .catch(() => {
        if (active) setTargets([]);
      })
      .finally(() => {
        if (active) setLoadingTargets(false);
      });
    return () => {
      active = false;
    };
  }, [open, selectedAdvanceId]);

  const matchedTarget = useMemo(() => {
    if (!target) return null;
    const matchKind = target.kind === 'supplier-invoice' ? 'movement' : target.kind;
    return targets.find((t) => t.kind === matchKind && t.id === target.id) ?? null;
  }, [targets, target]);

  const maxAllocatable = useMemo(() => {
    if (!selectedAdvance) return 0;
    const receiptCap = selectedAdvance.unallocatedAmount;
    if (matchedTarget) return Math.min(receiptCap, matchedTarget.remaining);
    return receiptCap;
  }, [selectedAdvance, matchedTarget]);

  const handleSubmit = async () => {
    setError('');
    if (!selectedAdvance) {
      setError('يرجى اختيار دفعة تمويل صالحة للتخصيص.');
      return;
    }
    const numericAmount = Number(amount);
    if (!Number.isFinite(numericAmount) || numericAmount <= 0) {
      setError('يرجى إدخال مبلغ تخصيص موجب.');
      return;
    }
    if (numericAmount > selectedAdvance.unallocatedAmount + 0.0001) {
      setError('مبلغ التخصيص يتجاوز السعة المتبقية للدفعة المختارة.');
      return;
    }
    if (matchedTarget && numericAmount > matchedTarget.remaining + 0.0001) {
      setError('مبلغ التخصيص يتجاوز السعة المتبقية للعملية المستهدفة.');
      return;
    }
    const resolvedCategory = accountCategory || matchedTarget?.accountCategory || target?.accountCategory || '';
    if (!target && !resolvedCategory) {
      setError('يرجى اختيار البند المالي للتخصيص.');
      return;
    }

    setSaving(true);
    try {
      const payload: Record<string, unknown> = {
        amount: Number(numericAmount.toFixed(2)),
        allocationDate,
        currency: selectedAdvance.currency || 'EGP',
        accountCategory: resolvedCategory || undefined,
        notes: notes.trim() || undefined
      };
      if (target) {
        if (target.kind === 'movement') {
          payload.siteMovementId = target.id;
        } else if (target.kind === 'supplier') {
          payload.supplierPaymentId = target.id;
        } else {
          payload.sourceEntityType = target.kind;
          payload.sourceEntityId = target.id;
        }
      }
      await allocateEmgAdvance(selectedAdvance.id, payload);
      await invalidateEmgFinancialCaches().catch(() => undefined);
      onAllocated?.();
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || 'تعذر تنفيذ التخصيص التمويلي.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open={open} onClose={() => !saving && onClose()} fullWidth maxWidth="sm">
      <DialogTitle sx={{ fontWeight: 800 }}>تخصيص تمويلي</DialogTitle>
      <DialogContent dividers>
        <Stack spacing={2} sx={{ pt: 0.5 }}>
          <Alert severity="info" sx={{ py: 0.5 }}>
            التخصيص التمويلي يوزع التمويل المستلم على البند أو العملية فقط، ولا ينشئ دفعة جديدة ولا يقلل النقدية الفعلية بالعهدة.
          </Alert>

          {error && <Alert severity="error">{error}</Alert>}

          {target && (
            <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'action.hover' }}>
              <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block' }}>
                العملية المستهدفة
              </Typography>
              <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                {target.description}
              </Typography>
              <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                قيمة العملية: {formatEmgMoney(target.totalAmount, targetCurrency)}
                {matchedTarget ? ` · المتبقي للتخصيص: ${formatEmgMoney(matchedTarget.remaining, targetCurrency)}` : ''}
              </Typography>
            </Box>
          )}

          {loadingAdvances ? (
            <Stack direction="row" spacing={1} alignItems="center">
              <CircularProgress size={18} />
              <Typography variant="body2">جاري تحميل دفعات التمويل المتاحة...</Typography>
            </Stack>
          ) : (
            <TextField
              select
              fullWidth
              size="small"
              label="اختر دفعة التمويل المستلمة *"
              value={selectedAdvanceId}
              disabled={Boolean(fixedAdvanceId) || saving}
              onChange={(e) => setSelectedAdvanceId(e.target.value)}
              helperText={
                advances.length === 0
                  ? 'لا توجد دفعات تمويل متاحة برصيد غير مخصص لهذا المشروع والعملة.'
                  : 'اختر الدفعة يدوياً (لا يتم اختيار أي دفعة تلقائياً).'
              }
            >
              <MenuItem value="">— اختر الدفعة —</MenuItem>
              {advances.map((adv) => (
                <MenuItem key={adv.id} value={String(adv.id)}>
                  {`دفعة #${adv.id} · ${adv.payerName || adv.clientName || 'المالك'} · المتاح: ${formatEmgMoney(adv.unallocatedAmount, adv.currency)} (من ${formatEmgMoney(adv.amount, adv.currency)})`}
                </MenuItem>
              ))}
            </TextField>
          )}

          {selectedAdvance && (
            <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'primary.light', bgcolor: 'background.default' }}>
              <Stack spacing={0.5} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                <Typography variant="caption" color="text.secondary">
                  قيمة الدفعة الأصلية: <strong>{formatEmgMoney(selectedAdvance.amount, selectedAdvance.currency)}</strong>
                </Typography>
                <Typography variant="caption" color="text.secondary">
                  المخصص فعلياً سابقاً: <strong>{formatEmgMoney(selectedAdvance.allocatedAmount, selectedAdvance.currency)}</strong>
                </Typography>
                <Typography variant="caption" color="primary.main">
                  السعة المتبقية للتخصيص: <strong>{formatEmgMoney(selectedAdvance.unallocatedAmount, selectedAdvance.currency)}</strong>
                </Typography>
              </Stack>
            </Box>
          )}

          {loadingTargets && (
            <Stack direction="row" spacing={1} alignItems="center">
              <CircularProgress size={16} />
              <Typography variant="caption">جاري فحص السعة المتبقية للعملية...</Typography>
            </Stack>
          )}

          <TextField
            select
            fullWidth
            size="small"
            label="البند المالي"
            value={accountCategory}
            onChange={(e) => setAccountCategory(e.target.value)}
            disabled={saving}
          >
            <MenuItem value="">— تلقائي من العملية / اختر بنداً —</MenuItem>
            {categories.map((cat) => (
              <MenuItem key={cat} value={cat}>
                {cat}
              </MenuItem>
            ))}
          </TextField>

          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
            <TextField
              fullWidth
              required
              size="small"
              type="number"
              label={`مبلغ التخصيص (${selectedAdvance?.currency || targetCurrency}) *`}
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
              inputProps={{ min: 0, step: 'any' }}
              helperText={maxAllocatable > 0 ? `الحد الأقصى المتاح: ${formatEmgMoney(maxAllocatable, selectedAdvance?.currency || targetCurrency)}` : undefined}
              disabled={saving}
            />
            <TextField
              fullWidth
              size="small"
              type="date"
              label="تاريخ التخصيص"
              value={allocationDate}
              onChange={(e) => setAllocationDate(e.target.value)}
              InputLabelProps={{ shrink: true }}
              disabled={saving}
            />
          </Stack>

          <TextField
            fullWidth
            size="small"
            label="ملاحظات التخصيص"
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
        <Button
          variant="contained"
          onClick={() => void handleSubmit()}
          disabled={saving || !selectedAdvance || !amount}
        >
          {saving ? 'جاري التخصيص...' : 'تأكيد التخصيص التمويلي'}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
