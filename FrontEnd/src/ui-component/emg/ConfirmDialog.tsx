import { useEffect, useState } from 'react';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogContentText from '@mui/material/DialogContentText';
import DialogTitle from '@mui/material/DialogTitle';
import TextField from '@mui/material/TextField';
import useMediaQuery from '@mui/material/useMediaQuery';
import { useTheme } from '@mui/material/styles';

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
  onConfirm: (reason?: string) => void;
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
  onConfirm,
  onCancel
}: ConfirmDialogProps) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const [reason, setReason] = useState('');

  useEffect(() => {
    if (open) setReason('');
  }, [open]);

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
          onClick={() => onConfirm(requireReason ? trimmedReason : undefined)}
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
