import { FormEvent, useEffect, useMemo, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  IconButton,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconCheck, IconRefresh, IconX } from '@tabler/icons-react';
import {
  EmgExecutionSection,
  EmgExecutionSummary,
  initializeEmgExecutionSections,
  updateEmgExecutionWeights
} from 'api/emg';

type Props = {
  open: boolean;
  projectId: number;
  summary: EmgExecutionSummary | null;
  onClose: () => void;
  onUpdated: () => void;
};

export default function WeightsSettingsDialog({ open, projectId, summary, onClose, onUpdated }: Props) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));

  const [weights, setWeights] = useState<Record<number, string>>({});
  const [reason, setReason] = useState('');
  const [saving, setSaving] = useState(false);
  const [initializing, setInitializing] = useState(false);
  const [error, setError] = useState('');

  const enabledSections: EmgExecutionSection[] = useMemo(
    () => (summary?.sections ?? []).filter((s) => s.isEnabled),
    [summary]
  );

  useEffect(() => {
    if (!open || !summary) return;
    const map: Record<number, string> = {};
    for (const s of summary.sections) {
      map[s.id] = String(s.rawWeight ?? 0);
    }
    setWeights(map);
    setReason('');
    setError('');
  }, [open, summary]);

  const totalRaw = useMemo(
    () => enabledSections.reduce((sum, s) => sum + Math.max(0, Number(weights[s.id] ?? 0) || 0), 0),
    [enabledSections, weights]
  );

  const handleInitialize = async () => {
    setInitializing(true);
    setError('');
    try {
      await initializeEmgExecutionSections(projectId);
      onUpdated();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر مزامنة أقسام المشروع.');
    } finally {
      setInitializing(false);
    }
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (saving) return;
    setError('');

    const payloadSections = enabledSections.map((s) => ({
      sectionId: s.id,
      rawWeight: Number(weights[s.id] ?? 0)
    }));

    if (payloadSections.some((s) => !Number.isFinite(s.rawWeight) || s.rawWeight < 0)) {
      setError('يجب أن تكون الأوزان أرقاماً غير سالبة.');
      return;
    }
    if (payloadSections.reduce((sum, s) => sum + s.rawWeight, 0) <= 0) {
      setError('يجب أن يكون مجموع الأوزان الفعالة أكبر من صفر.');
      return;
    }

    setSaving(true);
    try {
      await updateEmgExecutionWeights(projectId, {
        sections: payloadSections,
        reason: reason.trim() || null
      });
      onUpdated();
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر حفظ إعدادات الأوزان.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={() => !saving && !initializing && onClose()}
      fullWidth
      maxWidth="sm"
      fullScreen={downSM}
      aria-labelledby="weights-settings-dialog-title"
    >
      <Box component="form" onSubmit={handleSubmit} sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
        <DialogTitle
          id="weights-settings-dialog-title"
          sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', py: 1.5 }}
        >
          <Box>
            <Typography variant="h4" sx={{ fontWeight: 900 }}>
              إعدادات أوزان الأقسام (متقدم)
            </Typography>
            <Typography variant="caption" color="text.secondary">
              الإصدار الحالي: {summary?.weights ? `v${summary.weights.version}` : 'افتراضي'} · يتم التطبيع تلقائياً إلى 100%
            </Typography>
          </Box>
          <IconButton aria-label="إغلاق" onClick={onClose} disabled={saving || initializing} size="small">
            <IconX size={20} />
          </IconButton>
        </DialogTitle>

        <DialogContent dividers sx={{ flex: 1, overflowY: 'auto' }}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}

            <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
              <Typography variant="body2" color="text.secondary">
                يُنشئ كل حفظ إصدار أوزان جديداً محفوظاً في سجل التدقيق دون تغيير القياسات التاريخية السابقة.
              </Typography>
              <Button
                size="small"
                variant="outlined"
                startIcon={initializing ? <CircularProgress size={14} /> : <IconRefresh size={15} />}
                onClick={() => void handleInitialize()}
                disabled={saving || initializing}
                sx={{ borderRadius: 2, fontWeight: 700 }}
              >
                مزامنة أقسام المشروع
              </Button>
            </Stack>

            {enabledSections.length === 0 ? (
              <Alert severity="info">لا توجد أقسام مفعّلة حالياً. اضغط «مزامنة أقسام المشروع» لتهيئة الأقسام.</Alert>
            ) : (
              <Stack spacing={1.25}>
                {enabledSections.map((sec) => {
                  const raw = Math.max(0, Number(weights[sec.id] ?? 0) || 0);
                  const previewNorm = totalRaw > 0 ? ((raw / totalRaw) * 100).toFixed(1) : '0.0';
                  return (
                    <Stack
                      key={sec.id}
                      direction="row"
                      alignItems="center"
                      justifyContent="space-between"
                      spacing={1.5}
                      sx={{
                        p: 1.25,
                        borderRadius: 2,
                        border: '1px solid',
                        borderColor: 'divider'
                      }}
                    >
                      <Box sx={{ minWidth: 0, flex: 1 }}>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800 }} noWrap>
                          {sec.name}
                        </Typography>
                        <Chip
                          size="small"
                          variant="outlined"
                          label={`الوزن المطبع: ${previewNorm}%`}
                          sx={{ mt: 0.4, height: 22, fontVariantNumeric: 'tabular-nums', fontWeight: 700 }}
                        />
                      </Box>
                      <TextField
                        size="small"
                        type="number"
                        label="الوزن الخام"
                        value={weights[sec.id] ?? '0'}
                        onChange={(e) => setWeights((prev) => ({ ...prev, [sec.id]: e.target.value }))}
                        disabled={saving}
                        inputProps={{ min: 0, step: '0.5', dir: 'ltr' }}
                        sx={{ width: 120, '& input': { fontVariantNumeric: 'tabular-nums' } }}
                      />
                    </Stack>
                  );
                })}
              </Stack>
            )}

            <TextField
              fullWidth
              size="small"
              label="سبب تعديل الأوزان (اختياري)"
              placeholder="مثال: تحديث أوزان البنود وفقاً للجدول الزمني"
              value={reason}
              onChange={(e) => setReason(e.target.value)}
              disabled={saving}
            />
          </Stack>
        </DialogContent>

        <DialogActions sx={{ px: 2, py: 1.5, gap: 1 }}>
          <Button onClick={onClose} disabled={saving || initializing} color="inherit" sx={{ fontWeight: 700 }}>
            إلغاء
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={saving || initializing || enabledSections.length === 0}
            startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconCheck size={18} />}
            sx={{ minHeight: 42, borderRadius: 2, fontWeight: 800, px: 3 }}
          >
            {saving ? 'جاري الحفظ...' : 'حفظ الأوزان'}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}
