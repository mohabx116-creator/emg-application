import { FormEvent, useEffect, useMemo, useRef, useState } from 'react';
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
  FormControl,
  IconButton,
  InputLabel,
  LinearProgress,
  MenuItem,
  Select,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import {
  IconCamera,
  IconCheck,
  IconPhoto,
  IconRefresh,
  IconTrash,
  IconVideo,
  IconX
} from '@tabler/icons-react';
import {
  createEmgExecutionUpdate,
  editEmgExecutionUpdate,
  EmgExecutionSection,
  EmgExecutionUpdate,
  EmgProject,
  uploadEmgExecutionUpdateMedia
} from 'api/emg';
import useAttachmentPreparation from 'hooks/useAttachmentPreparation';
import EmgAttachmentQualityControl from 'ui-component/emg/EmgAttachmentQualityControl';
import { getLocalIsoDate } from 'utils/emgFormatting';

const MAX_PHOTOS_PER_UPDATE = 10;

function formatPct(val: number | null | undefined): string {
  if (val == null) return 'غير مقاس بعد';
  return `${Number(val.toFixed(2))}%`;
}

type Props = {
  open: boolean;
  project: EmgProject;
  sections: EmgExecutionSection[];
  canRecordProgress: boolean;
  editUpdate?: EmgExecutionUpdate | null;
  onClose: () => void;
  onSaved: (update: EmgExecutionUpdate) => void;
};

export default function ExecutionUpdateDialog({
  open,
  project,
  sections,
  canRecordProgress,
  editUpdate,
  onClose,
  onSaved
}: Props) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const isEdit = Boolean(editUpdate);

  const [sectionId, setSectionId] = useState<string>('');
  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [completionPct, setCompletionPct] = useState('');
  const [externalVideoUrl, setExternalVideoUrl] = useState('');
  const [executionDate, setExecutionDate] = useState(getLocalIsoDate());

  const [saving, setSaving] = useState(false);
  const [uploadProgress, setUploadProgress] = useState<Record<number, number>>({});
  const [feedback, setFeedback] = useState<{ severity: 'error' | 'warning' | 'success'; text: string } | null>(null);
  const [createdUpdate, setCreatedUpdate] = useState<EmgExecutionUpdate | null>(null);
  const [failedUploads, setFailedUploads] = useState<Array<{ file: File; error: string }>>([]);
  const [retrying, setRetrying] = useState(false);

  const cameraInputRef = useRef<HTMLInputElement | null>(null);
  const galleryInputRef = useRef<HTMLInputElement | null>(null);

  const draft = useAttachmentPreparation(`exec-update:${project.id}:${editUpdate?.id ?? 'new'}:${open}`);

  // Thumbnail object URLs for selected photos
  const [previews, setPreviews] = useState<string[]>([]);
  useEffect(() => {
    const urls = draft.entries.map((entry) => URL.createObjectURL(entry.result?.file ?? entry.original));
    setPreviews(urls);
    return () => {
      urls.forEach((u) => URL.revokeObjectURL(u));
    };
  }, [draft.entries]);

  useEffect(() => {
    if (!open) return;
    if (editUpdate) {
      setSectionId(editUpdate.sectionId ? String(editUpdate.sectionId) : '');
      setTitle(editUpdate.title ?? '');
      setDescription(editUpdate.description ?? '');
      setCompletionPct(editUpdate.completionPercentage != null ? String(editUpdate.completionPercentage) : '');
      setExternalVideoUrl(editUpdate.externalVideoUrl ?? '');
      setExecutionDate(editUpdate.executionDate || getLocalIsoDate());
    } else {
      setSectionId('');
      setTitle('');
      setDescription('');
      setCompletionPct('');
      setExternalVideoUrl('');
      setExecutionDate(getLocalIsoDate());
    }
    setFeedback(null);
    setUploadProgress({});
    setCreatedUpdate(null);
    setFailedUploads([]);
  }, [open, editUpdate]);

  const enabledSections = useMemo(() => sections.filter((s) => s.isEnabled), [sections]);
  const selectedSection = useMemo(
    () => enabledSections.find((s) => String(s.id) === sectionId) ?? null,
    [enabledSections, sectionId]
  );

  const parsedPct = completionPct.trim() === '' ? null : Number(completionPct);
  const isDownwardChange =
    !isEdit &&
    selectedSection != null &&
    selectedSection.completionPercentage != null &&
    parsedPct != null &&
    Number.isFinite(parsedPct) &&
    parsedPct < selectedSection.completionPercentage;

  const handleFilesSelected = (files: FileList | null) => {
    if (!files || files.length === 0) return;
    const incoming = Array.from(files).filter((f) => f.type.startsWith('image/'));
    if (incoming.length === 0) {
      setFeedback({ severity: 'error', text: 'يرجى اختيار صور صالحة فقط (JPG, PNG, WEBP).' });
      return;
    }
    const availableSlots = MAX_PHOTOS_PER_UPDATE - draft.entries.length;
    if (availableSlots <= 0) {
      setFeedback({ severity: 'warning', text: `الحد الأقصى هو ${MAX_PHOTOS_PER_UPDATE} صور لكل تحديث تنفيذي.` });
      return;
    }
    const accepted = incoming.slice(0, availableSlots);
    if (incoming.length > availableSlots) {
      setFeedback({ severity: 'warning', text: `تمت إضافة أول ${availableSlots} صور فقط (الحد الأقصى ${MAX_PHOTOS_PER_UPDATE} صور).` });
    } else {
      setFeedback(null);
    }
    void draft.select(accepted, true);
  };

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    if (saving || retrying) return;

    // If update was already created and only photo uploads failed, retry instead of creating duplicate!
    if (createdUpdate && failedUploads.length > 0) {
      await retryFailedPhotos();
      return;
    }

    setFeedback(null);
    const trimmedTitle = title.trim();
    const trimmedDesc = description.trim();
    const trimmedVideo = externalVideoUrl.trim();
    const hasPhotos = draft.entries.length > 0;
    const hasPct = !isEdit && parsedPct !== null;

    if (!trimmedTitle && !trimmedDesc && !trimmedVideo && !hasPhotos && !hasPct) {
      setFeedback({ severity: 'error', text: 'يرجى إدخال وصف أو عنوان أو نسبة إنجاز أو إرفاق صورة على الأقل.' });
      return;
    }

    if (hasPct) {
      if (!sectionId) {
        setFeedback({ severity: 'error', text: 'يجب اختيار القسم التنفيذي عند تسجيل نسبة إنجاز.' });
        return;
      }
      if (!Number.isFinite(parsedPct) || parsedPct! < 0 || parsedPct! > 100) {
        setFeedback({ severity: 'error', text: 'نسبة الإنجاز يجب أن تكون بين 0 و 100.' });
        return;
      }
      if (isDownwardChange) {
        setFeedback({
          severity: 'warning',
          text: 'النسبة المدخلة أقل من النسبة السابقة؛ لتخفيض نسبة مسجلة استخدم نافذة «تحديث النسبة» مع سبب التصحيح المدقق.'
        });
        return;
      }
    }

    if (trimmedVideo) {
      try {
        const u = new URL(trimmedVideo);
        if (u.protocol !== 'https:' || u.username || u.password) {
          setFeedback({ severity: 'error', text: 'رابط الفيديو يجب أن يكون رابط HTTPS آمن بدون بيانات دخول مضمّنة.' });
          return;
        }
      } catch {
        setFeedback({ severity: 'error', text: 'صيغة رابط الفيديو غير صالحة.' });
        return;
      }
    }

    if (!isEdit && hasPhotos && draft.preparing) {
      setFeedback({ severity: 'warning', text: 'يرجى الانتظار لحظة حتى يكتمل تجهيز الصور.' });
      return;
    }

    setSaving(true);
    try {
      if (isEdit && editUpdate) {
        const updated = await editEmgExecutionUpdate(project.id, editUpdate.id, {
          title: trimmedTitle || null,
          description: trimmedDesc || null,
          externalVideoUrl: trimmedVideo || null,
          executionDate: executionDate || null,
          concurrencyVersion: editUpdate.concurrencyVersion
        });
        onSaved(updated);
        onClose();
        return;
      }

      const created = await createEmgExecutionUpdate(project.id, {
        sectionId: sectionId ? Number(sectionId) : null,
        title: trimmedTitle || null,
        description: trimmedDesc || null,
        externalVideoUrl: trimmedVideo || null,
        completionPercentage: canRecordProgress && hasPct ? parsedPct : null,
        executionDate: executionDate || null,
        awaitingMedia: hasPhotos && !trimmedTitle && !trimmedDesc && !trimmedVideo && !hasPct
      });
      setCreatedUpdate(created);

      if (hasPhotos) {
        const failed: Array<{ file: File; error: string }> = [];
        for (let i = 0; i < draft.entries.length; i++) {
          const file = draft.entries[i].result?.file ?? draft.entries[i].original;
          setUploadProgress((prev) => ({ ...prev, [i]: 5 }));
          try {
            await uploadEmgExecutionUpdateMedia(created.id, file, {
              prepared: true,
              onUploadProgress: (pct) => setUploadProgress((prev) => ({ ...prev, [i]: pct }))
            });
            setUploadProgress((prev) => ({ ...prev, [i]: 100 }));
          } catch (uploadErr: any) {
            failed.push({
              file,
              error: uploadErr?.response?.data?.message || uploadErr?.message || 'تعذر رفع الصورة.'
            });
          }
        }

        if (failed.length > 0) {
          setFailedUploads(failed);
          setFeedback({
            severity: 'warning',
            text: `تم نشر التحديث التنفيذي بنجاح، لكن تعذر رفع ${failed.length} صورة. يمكنك إعادة المحاولة دون تكرار التحديث.`
          });
          onSaved(created);
          return;
        }
      }

      onSaved(created);
      onClose();
    } catch (err: any) {
      const code = err?.response?.data?.code;
      if (code === 'EXECUTION_UPDATE_CONFLICT') {
        setFeedback({
          severity: 'error',
          text: 'تم تعديل هذا التحديث من مستخدم آخر. يرجى إغلاق النافذة وتحديث البيانات ثم المحاولة مجدداً.'
        });
      } else {
        setFeedback({
          severity: 'error',
          text: err?.response?.data?.message || err?.message || 'تعذر حفظ التحديث التنفيذي.'
        });
      }
    } finally {
      setSaving(false);
    }
  };

  const retryFailedPhotos = async () => {
    if (!createdUpdate || failedUploads.length === 0 || retrying) return;
    setRetrying(true);
    const remaining: Array<{ file: File; error: string }> = [];
    for (const item of failedUploads) {
      try {
        await uploadEmgExecutionUpdateMedia(createdUpdate.id, item.file, { prepared: true });
      } catch (uploadErr: any) {
        remaining.push({
          file: item.file,
          error: uploadErr?.response?.data?.message || uploadErr?.message || 'تعذر رفع الصورة.'
        });
      }
    }
    setRetrying(false);
    if (remaining.length === 0) {
      setFailedUploads([]);
      setFeedback({ severity: 'success', text: 'تمت إعادة رفع جميع الصور بنجاح دون تكرار التحديث.' });
      onSaved(createdUpdate);
      onClose();
    } else {
      setFailedUploads(remaining);
      setFeedback({ severity: 'warning', text: `لا يزال هناك ${remaining.length} صورة لم تُرفع: ${remaining[0].error}` });
    }
  };

  const inputFontSx = { '& input, & textarea': { fontSize: { xs: '1rem', sm: '0.95rem' } } };

  return (
    <Dialog
      open={open}
      onClose={() => !saving && !retrying && onClose()}
      fullWidth
      maxWidth="sm"
      fullScreen={downSM}
      aria-labelledby="execution-update-dialog-title"
    >
      <Box component="form" onSubmit={handleSubmit} sx={{ display: 'flex', flexDirection: 'column', height: '100%' }}>
        <DialogTitle
          id="execution-update-dialog-title"
          sx={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', py: 1.5 }}
        >
          <Box sx={{ minWidth: 0 }}>
            <Typography variant="h4" sx={{ fontWeight: 900 }}>
              {isEdit ? 'تعديل التحديث التنفيذي' : 'إضافة تحديث تنفيذي'}
            </Typography>
            <Typography variant="caption" color="text.secondary" noWrap>
              {project.name} ({project.code})
            </Typography>
          </Box>
          <IconButton aria-label="إغلاق" onClick={onClose} disabled={saving || retrying} size="small">
            <IconX size={20} />
          </IconButton>
        </DialogTitle>

        <DialogContent dividers sx={{ flex: 1, overflowY: 'auto' }}>
          <Stack spacing={2}>
            <Alert severity="info" icon={false} sx={{ py: 0.75, borderRadius: 2, fontWeight: 700 }}>
              سيظهر التحديث لصاحب المشروع فور النشر (بدون انتظار اعتماد إداري).
            </Alert>

            {feedback && (
              <Alert
                severity={feedback.severity}
                action={
                  failedUploads.length > 0 && createdUpdate ? (
                    <Button
                      color="inherit"
                      size="small"
                      startIcon={<IconRefresh size={15} />}
                      disabled={retrying}
                      onClick={() => void retryFailedPhotos()}
                    >
                      {retrying ? 'جاري الإعادة...' : 'إعادة رفع الصور'}
                    </Button>
                  ) : undefined
                }
              >
                {feedback.text}
              </Alert>
            )}

            {!isEdit && (
              <FormControl fullWidth size="small">
                <InputLabel id="exec-section-label">القسم التنفيذي (اختياري)</InputLabel>
                <Select
                  labelId="exec-section-label"
                  value={sectionId}
                  label="القسم التنفيذي (اختياري)"
                  onChange={(e) => setSectionId(String(e.target.value))}
                  disabled={saving || Boolean(createdUpdate)}
                >
                  <MenuItem value="">تحديث عام للمشروع</MenuItem>
                  {enabledSections.map((sec) => (
                    <MenuItem key={sec.id} value={String(sec.id)}>
                      {sec.name} ({formatPct(sec.completionPercentage)})
                    </MenuItem>
                  ))}
                </Select>
              </FormControl>
            )}

            <TextField
              fullWidth
              size="small"
              label="عنوان التحديث (اختياري)"
              placeholder="مثال: صب أعمدة الدور الثاني"
              value={title}
              onChange={(e) => setTitle(e.target.value)}
              disabled={saving || Boolean(createdUpdate)}
              sx={inputFontSx}
            />

            <TextField
              fullWidth
              multiline
              minRows={3}
              label="وصف الأعمال المنفّذة بالموقع"
              placeholder="اكتب ملخص ما تم تنفيذه اليوم والملاحظات الميدانية..."
              value={description}
              onChange={(e) => setDescription(e.target.value)}
              disabled={saving || Boolean(createdUpdate)}
              sx={inputFontSx}
            />

            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5}>
              {!isEdit && canRecordProgress && (
                <TextField
                  fullWidth
                  size="small"
                  type="number"
                  label="نسبة إنجاز القسم % (اختياري)"
                  placeholder="0 - 100"
                  value={completionPct}
                  onChange={(e) => setCompletionPct(e.target.value)}
                  disabled={saving || Boolean(createdUpdate)}
                  inputProps={{ min: 0, max: 100, step: '0.1', dir: 'ltr' }}
                  helperText={
                    selectedSection
                      ? `النسبة الحالية: ${formatPct(selectedSection.completionPercentage)}${parsedPct != null && Number.isFinite(parsedPct) ? ` ← الجديدة: ${parsedPct}%` : ''}`
                      : 'اختر قسماً تنفيذياً أولاً لتسجيل النسبة'
                  }
                  sx={inputFontSx}
                />
              )}

              <TextField
                fullWidth
                size="small"
                type="date"
                label="تاريخ التنفيذ"
                value={executionDate}
                onChange={(e) => setExecutionDate(e.target.value)}
                disabled={saving || Boolean(createdUpdate)}
                InputLabelProps={{ shrink: true }}
                sx={inputFontSx}
              />
            </Stack>

            <TextField
              fullWidth
              size="small"
              label="رابط فيديو خارجي (HTTPS اختياري)"
              placeholder="https://..."
              value={externalVideoUrl}
              onChange={(e) => setExternalVideoUrl(e.target.value)}
              disabled={saving || Boolean(createdUpdate)}
              InputProps={{
                startAdornment: <IconVideo size={17} style={{ marginInlineEnd: 8, opacity: 0.65 }} />
              }}
              inputProps={{ dir: 'ltr' }}
              sx={inputFontSx}
            />

            {!isEdit && !createdUpdate && (
              <Box
                sx={{
                  p: 1.5,
                  borderRadius: 2.5,
                  border: '1px dashed',
                  borderColor: 'divider',
                  bgcolor: 'background.default'
                }}
              >
                <Stack spacing={1.25}>
                  <Stack direction="row" justifyContent="space-between" alignItems="center">
                    <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                      صور الموقع ({draft.entries.length}/{MAX_PHOTOS_PER_UPDATE})
                    </Typography>
                    <Typography variant="caption" color="text.secondary">
                      ضغط تلقائي سريع
                    </Typography>
                  </Stack>

                  <Stack direction="row" spacing={1}>
                    <Button
                      fullWidth
                      variant="contained"
                      color="secondary"
                      size="small"
                      startIcon={<IconCamera size={17} />}
                      onClick={() => cameraInputRef.current?.click()}
                      disabled={saving || draft.entries.length >= MAX_PHOTOS_PER_UPDATE}
                      sx={{ minHeight: 42, borderRadius: 2, fontWeight: 800 }}
                    >
                      التقاط بالكاميرا
                    </Button>
                    <Button
                      fullWidth
                      variant="outlined"
                      size="small"
                      startIcon={<IconPhoto size={17} />}
                      onClick={() => galleryInputRef.current?.click()}
                      disabled={saving || draft.entries.length >= MAX_PHOTOS_PER_UPDATE}
                      sx={{ minHeight: 42, borderRadius: 2, fontWeight: 800 }}
                    >
                      اختيار من المعرض
                    </Button>
                  </Stack>

                  <input
                    ref={cameraInputRef}
                    hidden
                    type="file"
                    accept="image/*"
                    capture="environment"
                    onChange={(e) => {
                      handleFilesSelected(e.target.files);
                      e.currentTarget.value = '';
                    }}
                  />
                  <input
                    ref={galleryInputRef}
                    hidden
                    type="file"
                    accept="image/*"
                    multiple
                    onChange={(e) => {
                      handleFilesSelected(e.target.files);
                      e.currentTarget.value = '';
                    }}
                  />

                  {draft.entries.length > 0 && (
                    <>
                      <Box
                        sx={{
                          display: 'grid',
                          gridTemplateColumns: 'repeat(auto-fill, minmax(84px, 1fr))',
                          gap: 1
                        }}
                      >
                        {draft.entries.map((entry, idx) => (
                          <Box
                            key={`${entry.original.name}-${idx}`}
                            sx={{
                              position: 'relative',
                              borderRadius: 2,
                              overflow: 'hidden',
                              border: '1px solid',
                              borderColor: 'divider',
                              aspectRatio: '1 / 1',
                              bgcolor: 'background.paper'
                            }}
                          >
                            {previews[idx] && (
                              <Box
                                component="img"
                                src={previews[idx]}
                                alt={entry.original.name}
                                sx={{ width: '100%', height: '100%', objectFit: 'cover', display: 'block' }}
                              />
                            )}
                            {!saving && (
                              <IconButton
                                size="small"
                                aria-label={`إزالة الصورة ${entry.original.name}`}
                                onClick={() => draft.remove(idx)}
                                sx={{
                                  position: 'absolute',
                                  top: 3,
                                  left: 3,
                                  bgcolor: 'rgba(0,0,0,0.65)',
                                  color: '#fff',
                                  p: 0.4,
                                  '&:hover': { bgcolor: 'error.main' }
                                }}
                              >
                                <IconTrash size={14} />
                              </IconButton>
                            )}
                            {uploadProgress[idx] != null && (
                              <LinearProgress
                                variant="determinate"
                                value={uploadProgress[idx]}
                                sx={{ position: 'absolute', bottom: 0, left: 0, right: 0, height: 5 }}
                              />
                            )}
                          </Box>
                        ))}
                      </Box>

                      <EmgAttachmentQualityControl
                        preserveOriginal={draft.originalQuality}
                        onChange={draft.changeQuality}
                        attachments={draft.entries.map((e) => e.result).filter((r): r is NonNullable<typeof r> => Boolean(r))}
                        preparing={draft.preparing}
                        onClear={() => draft.reset()}
                        disabled={saving}
                      />
                    </>
                  )}
                </Stack>
              </Box>
            )}

            {isEdit && (
              <Chip
                size="small"
                variant="outlined"
                label="ملاحظة: تعديل نص التحديث لا يغيّر نسبة الإنجاز المسجلة."
                sx={{ alignSelf: 'flex-start', fontWeight: 700 }}
              />
            )}
          </Stack>
        </DialogContent>

        <DialogActions sx={{ px: 2, py: 1.5, gap: 1 }}>
          <Button onClick={onClose} disabled={saving || retrying} color="inherit" sx={{ fontWeight: 700 }}>
            إلغاء
          </Button>
          <Button
            type="submit"
            variant="contained"
            disabled={saving || retrying || (!isEdit && draft.preparing)}
            startIcon={saving || retrying ? <CircularProgress size={16} color="inherit" /> : <IconCheck size={18} />}
            sx={{ minHeight: 42, borderRadius: 2, fontWeight: 800, px: 3 }}
          >
            {saving
              ? 'جاري النشر...'
              : failedUploads.length > 0
                ? 'إعادة رفع الصور المتبقية'
                : isEdit
                  ? 'حفظ التعديلات'
                  : 'نشر التحديث الآن'}
          </Button>
        </DialogActions>
      </Box>
    </Dialog>
  );
}
