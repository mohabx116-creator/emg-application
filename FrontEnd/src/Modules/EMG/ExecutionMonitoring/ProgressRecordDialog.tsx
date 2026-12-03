import { FormEvent, useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Checkbox,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  FormControlLabel,
  IconButton,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconArrowLeft, IconCheck, IconX } from '@tabler/icons-react';
import { EmgExecutionSection, EmgExecutionSummary, recordEmgExecutionProgress } from 'api/emg';
import { getLocalIsoDate } from 'utils/emgFormatting';

type Props = {
  open: boolean;
  projectId: number;
  section: EmgExecutionSection | null;
  onClose: () => void;
  onRecorded: (summary: EmgExecutionSummary) => void;
};

export default function ProgressRecordDialog({ open, projectId, section, onClose, onRecorded }: Props) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));

  const [percentage, setPercentage] = useState('');
  const [executionDate, setExecutionDate] = useState(getLocalIsoDate());
  const [isCorrection, setIsCorrection] = useState(false);
  const [correctionReason, setCorrectionReason] = useState('');
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (!open || !section) return;
    setPercentage(section.completionPercentage != null ? String(section.completionPercentage) : '');
    setExecutionDate(getLocalIsoDate());
    setIsCorrection(false);
    setCorrectionReason('');
    setError('');
  }, [open, section]);

  if (!section) return null;

  const numericPct = percentage.trim() === '' ? NaN : Number(percentage);
  const previous = section.completionPercentage;
  const requiresCorrection = previous != null && Number.isFinite(numericPct) && numericPct < previous;

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (saving) return;
    setError('');

    if (!Number.isFinite(numericPct) || numericPct < 0 || numericPct > 100) {
      setError('يرجى إدخال نسبة صحيحة بين 0 و 100.');
      return;
    }

    const effectiveCorrection = requiresCorrection || isCorrection;
    if (requiresCorrection && !correctionReason.trim()) {
      setError('التعديل التنازلي لنسبة الإنجاز يتطلب توثيق سبب التصحيح.');
      return;
    }

    setSaving(true);
    try {
      const updatedSummary = await recordEmgExecutionProgress(projectId, section.id, {
        percentage: numericPct,
        executionDate: executionDate || null,
        isCorrection: effectiveCorrection,
        correctionReason: effectiveCorrection ? correctionReason.trim() || null : null
      });
      onRecorded(updatedSummary);
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر تسجيل نسبة الإنجاز.');
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog
      open={open}
      onClose={() => !saving && onClose()}
      fullWidth
      maxWidth="xs"
      fullScreen={downSM}
      aria-labelledby="progress-record-dialog-title"
    >
      <Box component="form" onSubmit={handleSubmit} sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
        <DialogTitle
          id="progress-record-dialog-title"
          sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', py: 1.5 }}
        >
          <Box sx={{ minWidth: 0 }}>
            <Typography variant="h4" sx={{ fontWeight: 900 }}>
              تحديث نسبة الإنجاز
            </Typography>
            <Typography variant="caption" color="text.secondary" noWrap>
              {section.name}
            </Typography>
          </Box>
          <IconButton aria-label="إغلاق" onClick={onClose} disabled={saving} size="small">
            <IconX size={20} />
          </IconButton>
        </DialogTitle>

        <DialogContent dividers sx={{ flex: 1, overflowY: 'auto' }}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}

            <Box
              sx={{
                p: 1.5,
                borderRadius: 2.5,
                bgcolor: 'background.default',
                border: '1px solid',
                borderColor: 'divider'
              }}
            >
              <Stack direction="row" justifyContent="space-around" alignItems="center" spacing={1}>
                <Box sx={{ textAlign: 'center' }}>
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                    النسبة السابقة
                  </Typography>
                  <Typography variant="h3" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
                    {previous == null ? 'غير مقاس' : `${Number(previous.toFixed(2))}%`}
                  </Typography>
                </Box>
                <IconArrowLeft size={20} />
                <Box sx={{ textAlign: 'center' }}>
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                    النسبة الجديدة
                  </Typography>
                  <Typography
                    variant="h3"
                    color={requiresCorrection ? 'warning.main' : 'primary.main'}
                    sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}
                  >
                    {Number.isFinite(numericPct) ? `${numericPct}%` : '—'}
                  </Typography>
                </Box>
              </Stack>
            </Box>

            <TextField
              fullWidth
              required
              autoFocus
              type="number"
              label="نسبة الإنجاز الجديدة (%)"
              value={percentage}
              onChange={(e) => setPercentage(e.target.value)}
              disabled={saving}
              inputProps={{ min: 0, max: 100, step: '0.1', dir: 'ltr' }}
              sx={{ '& input': { fontSize: { xs: '1rem', sm: '0.95rem' }, fontVariantNumeric: 'tabular-nums' } }}
            />

            <TextField
              fullWidth
              type="date"
              label="تاريخ التقييم"
              value={executionDate}
              onChange={(e) => setExecutionDate(e.target.value)}
              disabled={saving}
              InputLabelProps={{ shrink: true }}
              sx={{ '& input': { fontSize: { xs: '1rem', sm: '0.95rem' } } }}
            />

            {requiresCorrection ? (
              <Alert severity="warning" sx={{ borderRadius: 2 }}>
                النسبة الجديدة أقل من النسبة السابقة؛ سيتم تسجيل هذا التعديل كـ <strong>تصحيح مدقق</strong> في سجل التقدم.
              </Alert>
            ) : (
              <FormControlLabel
                control={
                  <Checkbox
                    size="small"
                    checked={isCorrection}
                    onChange={(e) => setIsCorrection(e.target.checked)}
                    disabled={saving}
                  />
                }
                label="تسجيل كتصحيح مدقق مع سبب"
              />
            )}

            {(requiresCorrection || isCorrection) && (
              <TextField
                fullWidth
                required={requiresCorrection}
                multiline
                minRows={2}
                label="سبب التصحيح المدقق"
                placeholder="مثال: إعادة قياس الكميات المنفّذة بالموقع"
                value={correctionReason}
                onChange={(e) => setCorrectionReason(e.target.value)}
                disabled={saving}
                sx={{ '& textarea': { fontSize: { xs: '1rem', sm: '0.95rem' } } }}
              />
            )}
          </Stack>
        </DialogContent>

        <DialogActions sx={{ px: 2, py: 1.5, gap: 1 }}>
          <Button onClick={onClose} disabled={saving} color="inherit" sx={{ fontWeight: 700 }}>
            إلغاء
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={saving}
            startIcon={saving ? <CircularProgress size={16} color="inherit" /> : <IconCheck size={18} />}
            sx={{ minHeight: 42, borderRadius: 2, fontWeight: 800, px: 3 }}
          >
            {saving ? 'جاري الحفظ...' : 'حفظ النسبة'}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}
