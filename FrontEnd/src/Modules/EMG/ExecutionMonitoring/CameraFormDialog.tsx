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
import { IconCheck, IconX } from '@tabler/icons-react';
import {
  createEmgExecutionCamera,
  EmgExecutionCamera,
  updateEmgExecutionCamera
} from 'api/emg';

type Props = {
  open: boolean;
  projectId: number;
  camera: EmgExecutionCamera | null;
  onClose: () => void;
  onSaved: () => void;
};

export default function CameraFormDialog({ open, projectId, camera, onClose, onSaved }: Props) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const isEdit = Boolean(camera);

  const [displayName, setDisplayName] = useState('');
  const [viewingUrl, setViewingUrl] = useState('');
  const [locationLabel, setLocationLabel] = useState('');
  const [description, setDescription] = useState('');
  const [isOwnerVisible, setIsOwnerVisible] = useState(true);
  const [isActive, setIsActive] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState('');

  useEffect(() => {
    if (!open) return;
    if (camera) {
      setDisplayName(camera.displayName);
      setViewingUrl(camera.viewingUrl);
      setLocationLabel(camera.locationLabel ?? '');
      setDescription(camera.description ?? '');
      setIsOwnerVisible(camera.isOwnerVisible);
      setIsActive(camera.isActive);
    } else {
      setDisplayName('');
      setViewingUrl('');
      setLocationLabel('');
      setDescription('');
      setIsOwnerVisible(true);
      setIsActive(true);
    }
    setError('');
  }, [open, camera]);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (saving) return;
    setError('');

    const name = displayName.trim();
    const url = viewingUrl.trim();
    if (!name) {
      setError('يرجى إدخال اسم الكاميرا.');
      return;
    }
    try {
      const parsed = new URL(url);
      if (parsed.protocol !== 'https:' || parsed.username || parsed.password) {
        setError('يجب أن يكون رابط الكاميرا رابط HTTPS آمن بدون اسم مستخدم أو كلمة مرور داخل الرابط.');
        return;
      }
    } catch {
      setError('صيغة رابط الكاميرا غير صالحة (يجب أن يبدأ بـ https://).');
      return;
    }

    setSaving(true);
    try {
      if (isEdit && camera) {
        await updateEmgExecutionCamera(projectId, camera.id, {
          displayName: name,
          viewingUrl: url,
          locationLabel: locationLabel.trim() || null,
          description: description.trim() || null,
          isOwnerVisible,
          isActive
        });
      } else {
        await createEmgExecutionCamera(projectId, {
          displayName: name,
          viewingUrl: url,
          locationLabel: locationLabel.trim() || null,
          description: description.trim() || null,
          isOwnerVisible
        });
      }
      onSaved();
      onClose();
    } catch (err: any) {
      setError(err?.response?.data?.message || err?.message || 'تعذر حفظ إعدادات الكاميرا.');
    } finally {
      setSaving(false);
    }
  };

  const inputFontSx = { '& input, & textarea': { fontSize: { xs: '1rem', sm: '0.95rem' } } };

  return (
    <Dialog
      open={open}
      onClose={() => !saving && onClose()}
      fullWidth
      maxWidth="xs"
      fullScreen={downSM}
      aria-labelledby="camera-form-dialog-title"
    >
      <Box component="form" onSubmit={handleSubmit} sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
        <DialogTitle
          id="camera-form-dialog-title"
          sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', py: 1.5 }}
        >
          <Typography variant="h4" sx={{ fontWeight: 900 }}>
            {isEdit ? 'تعديل الكاميرا المباشرة' : 'إضافة كاميرا بث مباشر'}
          </Typography>
          <IconButton aria-label="إغلاق" onClick={onClose} disabled={saving} size="small">
            <IconX size={20} />
          </IconButton>
        </DialogTitle>

        <DialogContent dividers sx={{ flex: 1, overflowY: 'auto' }}>
          <Stack spacing={2}>
            {error && <Alert severity="error">{error}</Alert>}

            <TextField
              fullWidth
              required
              size="small"
              label="اسم الكاميرا"
              placeholder="مثال: كاميرا المدخل الرئيسي"
              value={displayName}
              onChange={(e) => setDisplayName(e.target.value)}
              disabled={saving}
              sx={inputFontSx}
            />

            <TextField
              fullWidth
              required
              size="small"
              label="رابط المشاهدة الآمن (HTTPS)"
              placeholder="https://cameras.example.com/site-1"
              value={viewingUrl}
              onChange={(e) => setViewingUrl(e.target.value)}
              disabled={saving}
              inputProps={{ dir: 'ltr' }}
              helperText="يُقبل HTTPS فقط بدون بيانات دخول مضمّنة في الرابط."
              sx={inputFontSx}
            />

            <TextField
              fullWidth
              size="small"
              label="الموقع بالموقع الإنشائي (اختياري)"
              placeholder="مثال: الواجهة الشمالية"
              value={locationLabel}
              onChange={(e) => setLocationLabel(e.target.value)}
              disabled={saving}
              sx={inputFontSx}
            />

            <TextField
              fullWidth
              multiline
              minRows={2}
              size="small"
              label="وصف الكاميرا (اختياري)"
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              disabled={saving}
              sx={inputFontSx}
            />

            <FormControlLabel
              control={
                <Checkbox
                  size="small"
                  checked={isOwnerVisible}
                  onChange={(e) => setIsOwnerVisible(e.target.checked)}
                  disabled={saving}
                />
              }
              label="إتاحة رابط الكاميرا لصاحب المشروع"
            />

            {isEdit && (
              <FormControlLabel
                control={
                  <Checkbox
                    size="small"
                    checked={isActive}
                    onChange={(e) => setIsActive(e.target.checked)}
                    disabled={saving}
                  />
                }
                label="الكاميرا نشطة (إلغاء التفعيل يخفيها عن العرض العادي)"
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
            {saving ? 'جاري الحفظ...' : isEdit ? 'حفظ التعديلات' : 'إضافة الكاميرا'}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}
