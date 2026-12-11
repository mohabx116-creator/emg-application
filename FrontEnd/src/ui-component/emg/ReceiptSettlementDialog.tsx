import { useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Autocomplete,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  Grid,
  IconButton,
  MenuItem,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconCash, IconPlus, IconTrash, IconX } from '@tabler/icons-react';
import {
  getEmgAdvanceSettlementTargets,
  settleFromEmgAdvance,
  type EmgAdvanceSettlementTargetsResponse,
  type EmgSettlementTarget
} from 'api/emg';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import useVirtualKeyboardOpen from 'hooks/useVirtualKeyboardOpen';
import { formatEmgMoney, getLocalIsoDate } from 'utils/emgFormatting';

type DraftRow = {
  uid: string;
  targetKind: 'supplier' | 'contractor' | 'partyless';
  selectedKey: string;
  amount: string;
  notes: string;
};

type Props = {
  open: boolean;
  advanceId: number | null;
  projectId?: number;
  onClose: () => void;
  onSettled?: () => void;
};

function targetKey(t: Pick<EmgSettlementTarget, 'targetKind' | 'sourceEntityType' | 'sourceEntityId'>) {
  return `${t.targetKind}:${t.sourceEntityType}:${t.sourceEntityId}`;
}

function currencyLabel(currency?: string) {
  return (currency || 'EGP').toUpperCase() === 'EGP' ? 'ج.م' : (currency || 'EGP').toUpperCase();
}

function newRow(kind: 'supplier' | 'contractor' | 'partyless' = 'supplier'): DraftRow {
  return {
    uid: `${Date.now()}-${Math.random().toString(36).slice(2, 7)}`,
    targetKind: kind,
    selectedKey: '',
    amount: '',
    notes: ''
  };
}

export default function ReceiptSettlementDialog({ open, advanceId, projectId, onClose, onSettled }: Props) {
  const theme = useTheme();
  const isMobile = useMediaQuery(theme.breakpoints.down('sm'));
  const keyboardOpen = useVirtualKeyboardOpen(open);

  const [loading, setLoading] = useState(false);
  const [data, setData] = useState<EmgAdvanceSettlementTargetsResponse | null>(null);
  const [rows, setRows] = useState<DraftRow[]>([newRow('supplier')]);
  const [paymentDate, setPaymentDate] = useState<string>(getLocalIsoDate());
  const [paymentMethod, setPaymentMethod] = useState<string>('نقدي');
  const [batchNotes, setBatchNotes] = useState<string>('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string>('');

  useEffect(() => {
    if (!open || !advanceId) return;
    let active = true;
    setLoading(true);
    setError('');
    setSaving(false);
    setPaymentDate(getLocalIsoDate());
    setPaymentMethod('نقدي');
    setBatchNotes('');
    setRows([newRow('supplier')]);

    void getEmgAdvanceSettlementTargets(advanceId)
      .then((res) => {
        if (!active) return;
        setData(res);
        // Default first row kind to whichever kind has open obligations
        const firstKind = res.targets[0]?.targetKind ?? 'supplier';
        setRows([newRow(firstKind)]);
      })
      .catch((err: any) => {
        if (active) setError(err?.response?.data?.message || 'تعذر تحميل الالتزامات المستحقة للتسوية.');
      })
      .finally(() => {
        if (active) setLoading(false);
      });

    return () => {
      active = false;
    };
  }, [open, advanceId]);

  const targetByKey = useMemo(() => {
    const map = new Map<string, EmgSettlementTarget>();
    for (const t of data?.targets ?? []) {
      map.set(targetKey(t), t);
    }
    return map;
  }, [data]);

  const totalDraft = useMemo(
    () =>
      Number(
        rows
          .reduce((acc, r) => {
            const v = Number(r.amount);
            return acc + (Number.isFinite(v) && v > 0 ? v : 0);
          }, 0)
          .toFixed(2)
      ),
    [rows]
  );

  const maxAllowed = data?.maxDistributableAmount ?? 0;
  const remainingAfter = Number((maxAllowed - totalDraft).toFixed(2));
  const cur = currencyLabel(data?.currency);

  const updateRow = (uid: string, patch: Partial<DraftRow>) => {
    setRows((prev) => prev.map((r) => (r.uid === uid ? { ...r, ...patch } : r)));
  };

  const handleFillRemaining = (row: DraftRow) => {
    const target = targetByKey.get(row.selectedKey);
    if (!target || !data) return;
    const otherTotal = rows
      .filter((r) => r.uid !== row.uid)
      .reduce((acc, r) => acc + (Number.isFinite(Number(r.amount)) && Number(r.amount) > 0 ? Number(r.amount) : 0), 0);
    const roomInReceipt = Math.max(0, Number((maxAllowed - otherTotal).toFixed(2)));
    const suggested = Math.min(target.remainingAmount, roomInReceipt);
    updateRow(row.uid, { amount: suggested > 0 ? String(Number(suggested.toFixed(2))) : '' });
  };

  const validationError = useMemo(() => {
    if (!data) return null;
    if (rows.length === 0) return 'أضف بند تسوية واحدًا على الأقل.';
    const sumByTarget = new Map<string, number>();
    for (const r of rows) {
      if (!r.selectedKey) return 'اختر الالتزام المستحق في كل سطر.';
      const target = targetByKey.get(r.selectedKey);
      if (!target) return 'بند الالتزام المحدد غير صالح.';
      const val = Number(r.amount);
      if (!Number.isFinite(val) || val <= 0) return `أدخل مبلغًا صحيحًا أكبر من صفر لبند «${target.description}».`;
      const prev = sumByTarget.get(r.selectedKey) ?? 0;
      const next = Number((prev + val).toFixed(2));
      sumByTarget.set(r.selectedKey, next);
      if (next > target.remainingAmount + 0.001) {
        return `المبلغ المحدد لبند «${target.description}» يتجاوز المتبقي (${formatEmgMoney(target.remainingAmount, cur)}).`;
      }
    }
    if (totalDraft > maxAllowed + 0.001) {
      return `إجمالي التسويات (${formatEmgMoney(totalDraft, cur)}) يتجاوز المتاح للتوزيع والصرف (${formatEmgMoney(maxAllowed, cur)}).`;
    }
    return null;
  }, [data, rows, targetByKey, totalDraft, maxAllowed, cur]);

  const handleSubmit = async () => {
    if (!advanceId || !data || saving) return;
    if (validationError) {
      setError(validationError);
      return;
    }
    setSaving(true);
    setError('');
    try {
      const items = rows.map((r) => {
        const target = targetByKey.get(r.selectedKey)!;
        return {
          targetKind: target.targetKind,
          sourceEntityType: target.sourceEntityType,
          sourceEntityId: target.sourceEntityId,
          amount: Number(Number(r.amount).toFixed(2)),
          notes: r.notes.trim() || undefined
        };
      });
      await settleFromEmgAdvance(advanceId, {
        items,
        paymentDate,
        paymentMethod,
        notes: batchNotes.trim() || undefined
      });
      await invalidateEmgFinancialCaches().catch(() => undefined);
      onSettled?.();
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || 'تعذر تنفيذ التسويات. راجع الأرصدة وحاول مرة أخرى.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={() => !saving && onClose()}
      fullScreen={isMobile}
      fullWidth
      maxWidth="md"
      dir="rtl"
    >
      <DialogTitle sx={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', pb: 1.5 }}>
        <Stack direction="row" spacing={1} alignItems="center">
          <IconCash size={22} color={theme.palette.primary.main} />
          <Typography variant="h4" sx={{ fontWeight: 800 }}>
            توزيع الدفعة وتسوية الالتزامات
          </Typography>
        </Stack>
        <IconButton onClick={() => !saving && onClose()} size="small" aria-label="إغلاق">
          <IconX size={18} />
        </IconButton>
      </DialogTitle>

      <DialogContent dividers sx={{ pt: 2 }}>
        {loading ? (
          <Stack alignItems="center" justifyContent="center" sx={{ py: 6 }}>
            <CircularProgress size={32} />
            <Typography variant="body2" color="text.secondary" sx={{ mt: 1.5 }}>
              جاري تحميل الالتزامات المستحقة والسيولة المتاحة...
            </Typography>
          </Stack>
        ) : (
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}

            {data && (
              <>
                <Alert severity="info" sx={{ py: 0.75 }}>
                  تأكيد التسويات يُسجل <strong>دفعات سداد فعلية</strong> فورًا ويخفض الرصيد المستحق على الموردين/المقاولين ورصيد{' '}
                  <strong>{data.payingCustody === 'engineer' ? 'عهدة المهندس' : 'عهدة المكتب'}</strong> دون إنشاء أي رصيد محجوز.
                </Alert>

                <Grid container spacing={1.25}>
                  <Grid size={{ xs: 6, sm: 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'background.default' }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                        قيمة الدفعة
                      </Typography>
                      <Typography variant="subtitle1" sx={{ fontWeight: 850, fontVariantNumeric: 'tabular-nums' }}>
                        {formatEmgMoney(data.receiptAmount, cur)}
                      </Typography>
                    </Box>
                  </Grid>
                  <Grid size={{ xs: 6, sm: 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'background.default' }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                        المتبقي بالدفعة
                      </Typography>
                      <Typography variant="subtitle1" color="primary.main" sx={{ fontWeight: 850, fontVariantNumeric: 'tabular-nums' }}>
                        {formatEmgMoney(data.remainingReceiptCapacity, cur)}
                      </Typography>
                    </Box>
                  </Grid>
                  <Grid size={{ xs: 6, sm: 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'background.default' }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                        السيولة المتاحة للصرف
                      </Typography>
                      <Typography
                        variant="subtitle1"
                        color={data.availableCustodyCash > 0 ? 'success.main' : 'error.main'}
                        sx={{ fontWeight: 850, fontVariantNumeric: 'tabular-nums' }}
                      >
                        {formatEmgMoney(data.availableCustodyCash, cur)}
                      </Typography>
                    </Box>
                  </Grid>
                  <Grid size={{ xs: 6, sm: 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, border: '1px solid', borderColor: remainingAfter < 0 ? 'error.main' : 'divider', bgcolor: 'background.default' }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                        المتبقي بعد التأكيد
                      </Typography>
                      <Typography
                        variant="subtitle1"
                        color={remainingAfter < 0 ? 'error.main' : 'text.primary'}
                        sx={{ fontWeight: 850, fontVariantNumeric: 'tabular-nums' }}
                      >
                        {formatEmgMoney(remainingAfter, cur)}
                      </Typography>
                    </Box>
                  </Grid>
                </Grid>

                {data.targets.length === 0 ? (
                  <Alert severity="success">لا توجد التزامات مستحقة مفتوحة في هذا المشروع بنفس العملة.</Alert>
                ) : (
                  <Stack spacing={1.5}>
                    {rows.map((row, idx) => {
                      const filteredTargets = data.targets.filter((t) => t.targetKind === row.targetKind);
                      const selectedTarget = targetByKey.get(row.selectedKey) ?? null;

                      return (
                        <Box
                          key={row.uid}
                          sx={{
                            p: 1.5,
                            borderRadius: 2,
                            border: '1px solid',
                            borderColor: 'divider',
                            bgcolor: 'background.paper'
                          }}
                        >
                          <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1.25 }}>
                            <Chip label={`بند تسوية #${idx + 1}`} size="small" color="primary" variant="outlined" />
                            {rows.length > 1 && (
                              <IconButton
                                size="small"
                                color="error"
                                onClick={() => setRows((prev) => prev.filter((r) => r.uid !== row.uid))}
                                aria-label="حذف السطر"
                              >
                                <IconTrash size={16} />
                              </IconButton>
                            )}
                          </Stack>

                          <Grid container spacing={1.25} alignItems="flex-start">
                            <Grid size={{ xs: 12, sm: 3 }}>
                              <TextField
                                select
                                fullWidth
                                size="small"
                                label="نوع الطرف"
                                value={row.targetKind}
                                onChange={(e) =>
                                  updateRow(row.uid, {
                                    targetKind: e.target.value as DraftRow['targetKind'],
                                    selectedKey: '',
                                    amount: ''
                                  })
                                }
                              >
                                <MenuItem value="supplier">مورد</MenuItem>
                                <MenuItem value="contractor">مقاول</MenuItem>
                                <MenuItem value="partyless">مصروف مباشر</MenuItem>
                              </TextField>
                            </Grid>

                            <Grid size={{ xs: 12, sm: 9 }}>
                              <Autocomplete
                                size="small"
                                options={filteredTargets}
                                value={selectedTarget}
                                getOptionLabel={(opt) =>
                                  `${opt.partyName ? `${opt.partyName} — ` : ''}${opt.description} (متبقي: ${formatEmgMoney(opt.remainingAmount, cur)})`
                                }
                                isOptionEqualToValue={(a, b) => targetKey(a) === targetKey(b)}
                                noOptionsText="لا توجد التزامات مستحقة من هذا النوع"
                                onChange={(_, val) =>
                                  updateRow(row.uid, {
                                    selectedKey: val ? targetKey(val) : '',
                                    amount: ''
                                  })
                                }
                                renderInput={(params) => (
                                  <TextField {...params} label="الطرف والالتزام المستحق" placeholder="ابحث بالاسم أو وصف البند..." />
                                )}
                              />
                            </Grid>

                            <Grid size={{ xs: 12, sm: 5 }}>
                              <Stack direction="row" spacing={1} alignItems="center">
                                <TextField
                                  fullWidth
                                  size="small"
                                  type="number"
                                  label={`قيمة التسوية (${cur})`}
                                  value={row.amount}
                                  inputProps={{ min: 0.01, step: '0.01' }}
                                  onChange={(e) => updateRow(row.uid, { amount: e.target.value })}
                                />
                                <Button
                                  variant="outlined"
                                  size="small"
                                  disabled={!selectedTarget || maxAllowed <= 0}
                                  onClick={() => handleFillRemaining(row)}
                                  sx={{ whiteSpace: 'nowrap', flexShrink: 0 }}
                                >
                                  سداد المتبقي
                                </Button>
                              </Stack>
                            </Grid>

                            <Grid size={{ xs: 12, sm: 7 }}>
                              <TextField
                                fullWidth
                                size="small"
                                label="ملاحظة السطر (اختياري)"
                                value={row.notes}
                                onChange={(e) => updateRow(row.uid, { notes: e.target.value })}
                              />
                            </Grid>
                          </Grid>
                        </Box>
                      );
                    })}

                    <Box>
                      <Button
                        variant="text"
                        size="small"
                        startIcon={<IconPlus size={16} />}
                        onClick={() => setRows((prev) => [...prev, newRow(prev[prev.length - 1]?.targetKind ?? 'supplier')])}
                      >
                        إضافة بند تسوية آخر
                      </Button>
                    </Box>

                    <Divider />

                    <Grid container spacing={1.25}>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <TextField
                          fullWidth
                          size="small"
                          type="date"
                          label="تاريخ السداد"
                          value={paymentDate}
                          onChange={(e) => setPaymentDate(e.target.value)}
                          InputLabelProps={{ shrink: true }}
                        />
                      </Grid>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <TextField
                          select
                          fullWidth
                          size="small"
                          label="طريقة السداد"
                          value={paymentMethod}
                          onChange={(e) => setPaymentMethod(e.target.value)}
                        >
                          <MenuItem value="نقدي">نقدي</MenuItem>
                          <MenuItem value="تحويل">تحويل بنكي</MenuItem>
                          <MenuItem value="شيك">شيك</MenuItem>
                          <MenuItem value="انستا باي">إنستا باي</MenuItem>
                        </TextField>
                      </Grid>
                      <Grid size={{ xs: 12, sm: 4 }}>
                        <TextField
                          fullWidth
                          size="small"
                          label="ملاحظة عامة (اختياري)"
                          value={batchNotes}
                          onChange={(e) => setBatchNotes(e.target.value)}
                        />
                      </Grid>
                    </Grid>
                  </Stack>
                )}
              </>
            )}
          </Stack>
        )}
      </DialogContent>

      {!(isMobile && keyboardOpen) && (
        <DialogActions sx={{ px: 2.5, py: 1.5, justifyContent: 'space-between', flexWrap: 'wrap', gap: 1 }}>
          <Typography variant="subtitle2" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
            إجمالي التسويات: {formatEmgMoney(totalDraft, cur)}
          </Typography>
          <Stack direction="row" spacing={1}>
            <Button onClick={onClose} disabled={saving} color="inherit">
              إلغاء
            </Button>
            <Button
              variant="contained"
              onClick={() => void handleSubmit()}
              disabled={saving || loading || !data || data.targets.length === 0 || !!validationError}
            >
              {saving ? 'جاري التنفيذ...' : 'تأكيد التسويات'}
            </Button>
          </Stack>
        </DialogActions>
      )}
    </Dialog>
  );
}
