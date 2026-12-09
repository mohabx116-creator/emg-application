import { useEffect, useState } from 'react';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import CircularProgress from '@mui/material/CircularProgress';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogContentText from '@mui/material/DialogContentText';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';
import { EmgTransactionImpactPreview, previewEmgTransaction } from 'api/emg';

export type ConfirmDialogProps = {
  open: boolean;
  title?: string;
  message: string;
  confirmLabel?: string;
  cancelLabel?: string;
  confirmColor?: 'error' | 'warning' | 'primary';
  loading?: boolean;
  requireReason?: boolean;
  reasonLabel?: string;
  impactTarget?: { entityType: string; entityId: number } | null;
  onConfirm: (reason?: string, previewStateVersion?: string) => void;
  onCancel: () => void;
};

export default function ConfirmDialog({
  open,
  title = 'تأكيد الإجراء',
  message,
  confirmLabel = 'تأكيد الحذف',
  cancelLabel = 'إلغاء',
  confirmColor = 'error',
  loading = false,
  requireReason = false,
  reasonLabel = 'سبب الإلغاء',
  impactTarget = null,
  onConfirm,
  onCancel
}: ConfirmDialogProps) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const [reason, setReason] = useState('');
  const [impact, setImpact] = useState<EmgTransactionImpactPreview | null>(null);
  const [loadingImpact, setLoadingImpact] = useState(false);

  useEffect(() => {
    if (!open) return;
    setReason('');
    setImpact(null);
    if (!impactTarget) return;
    let active = true;
    setLoadingImpact(true);
    previewEmgTransaction(impactTarget.entityType, impactTarget.entityId, {})
      .then((res) => {
        if (active) setImpact(res);
      })
      .catch(() => {
        if (active) setImpact(null);
      })
      .finally(() => {
        if (active) setLoadingImpact(false);
      });
    return () => {
      active = false;
    };
  }, [open, impactTarget?.entityType, impactTarget?.entityId]);

  const trimmedReason = reason.trim();
  const disableConfirm = loading || (requireReason && trimmedReason.length === 0);

  return (
    <Dialog
      open={open}
      onClose={loading ? undefined : onCancel}
      fullWidth
      maxWidth="xs"
      fullScreen={false}
      aria-labelledby="emg-confirm-dialog-title"
      aria-describedby="emg-confirm-dialog-description"
      PaperProps={{ sx: { borderRadius: downSM ? 2 : 3 } }}
    >
      <DialogTitle id="emg-confirm-dialog-title" sx={{ fontWeight: 800 }}>
        {title}
      </DialogTitle>
      <DialogContent>
        <DialogContentText id="emg-confirm-dialog-description" sx={{ color: 'text.primary' }}>
          {message}
        </DialogContentText>
        {loadingImpact && (
          <Stack direction="row" spacing={1} alignItems="center" sx={{ mt: 1.5 }}>
            <CircularProgress size={16} />
            <Typography variant="caption" color="text.secondary">
              جاري فحص الارتباطات والآثار المحاسبية...
            </Typography>
          </Stack>
        )}
        {impact && (
          <Alert severity="warning" sx={{ mt: 1.5 }}>
            <Stack spacing={0.5}>
              <Typography variant="caption" sx={{ fontWeight: 700 }}>
                الأثر المحاسبي المتوقع:
              </Typography>
              <Box component="div" sx={{ fontSize: '0.75rem' }}>
                قيمة العملية: {impact.originalAmount.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}
                {impact.existingPayments > 0 && ` | تسويات مرتبطة سيتم عكسها: ${impact.existingPayments.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`}
                {impact.existingAllocations > 0 && ` | تخصيصات سيتم تحريرها: ${impact.existingAllocations.toLocaleString('en-US', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}`}
              </Box>
              {impact.blockingDependencies.length > 0 &&
                impact.blockingDependencies.map((w: string, idx: number) => (
                  <Typography key={idx} variant="caption" display="block">
                    • {w}
                  </Typography>
                ))}
            </Stack>
          </Alert>
        )}
        {requireReason && (
          <TextField
            autoFocus
            required
            fullWidth
            multiline
            minRows={2}
            label={reasonLabel}
            value={reason}
            onChange={(e) => setReason(e.target.value)}
            sx={{ mt: 2 }}
          />
        )}
      </DialogContent>
      <DialogActions sx={{ px: 3, pb: 2, gap: 1 }}>
        <Button onClick={onCancel} disabled={loading} color="inherit">
          {cancelLabel}
        </Button>
        <Button
          onClick={() => onConfirm(requireReason ? trimmedReason : undefined, impact?.stateVersion)}
          disabled={disableConfirm}
          variant="contained"
          color={confirmColor}
          autoFocus={!requireReason}
        >
          {loading ? 'جاري التنفيذ...' : confirmLabel}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
