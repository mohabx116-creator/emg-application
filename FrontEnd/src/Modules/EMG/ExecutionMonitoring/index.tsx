import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import {
  Alert,
  Avatar,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  CircularProgress,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  Divider,
  FormControl,
  Grid,
  IconButton,
  InputLabel,
  LinearProgress,
  MenuItem,
  Select,
  Skeleton,
  Stack,
  Tab,
  Tabs,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import {
  IconAdjustmentsHorizontal,
  IconArrowRight,
  IconBuilding,
  IconCalendar,
  IconCamera,
  IconChevronLeft,
  IconChevronRight,
  IconEdit,
  IconExternalLink,
  IconEyeOff,
  IconHistory,
  IconMapPin,
  IconPercentage,
  IconPhoto,
  IconPlus,
  IconRefresh,
  IconTimeline,
  IconVideo,
  IconX
} from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  downloadEmgExecutionUpdateMedia,
  EmgExecutionCamera,
  EmgExecutionProgressHistory,
  EmgExecutionSection,
  EmgExecutionSummary,
  EmgExecutionUpdate,
  EmgProject,
  getEmgExecutionCameras,
  getEmgExecutionHistory,
  getEmgExecutionSummary,
  getEmgExecutionUpdates,
  getEmgProject,
  hideEmgExecutionUpdate
} from 'api/emg';
import useAuth from 'hooks/useAuth';
import { useActiveProject } from 'contexts/ActiveProjectContext';
import { hasAnyPermission, hasPermission } from '../roleAccess';
import ExecutionUpdateDialog from './ExecutionUpdateDialog';
import ProgressRecordDialog from './ProgressRecordDialog';
import WeightsSettingsDialog from './WeightsSettingsDialog';
import CameraFormDialog from './CameraFormDialog';

type GalleryPhotoItem = {
  key: string;
  updateId: number;
  attachmentId: number;
  sectionId: number | null;
  sectionName: string | null;
  executionDate: string;
  title: string | null;
  authorDisplayName: string;
};

function fmtPct(value: number | null | undefined, isExplicitZero = false): string {
  if (value == null) return 'غير مقاس بعد';
  if (value === 0 && isExplicitZero) return '0%';
  return `${Number(value.toFixed(2))}%`;
}

function fmtDateAr(value: string | null | undefined): string {
  if (!value) return '—';
  const parsed = new Date(value.length === 10 ? `${value}T00:00:00` : value);
  if (Number.isNaN(parsed.getTime())) return value;
  return new Intl.DateTimeFormat('ar-EG-u-nu-latn', { dateStyle: 'medium' }).format(parsed);
}

function safeHttpsUrl(raw: string | null | undefined): string | null {
  if (!raw) return null;
  try {
    const u = new URL(raw);
    if (u.protocol === 'https:' && !u.username && !u.password) return u.toString();
    return null;
  } catch {
    return null;
  }
}

export default function EmgExecutionMonitoringPage() {
  const { projectId } = useParams();
  return <ExecutionMonitoringView key={projectId} projectId={Number(projectId)} />;
}

function ExecutionMonitoringView({ projectId }: { projectId: number }) {
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const navigate = useNavigate();
  const { user } = useAuth();
  const { projects, setActiveProjectId } = useActiveProject();

  const canView = hasPermission(user, 'execution-monitoring.view');
  const canCreateUpdate = hasPermission(user, 'execution-monitoring.updates-create');
  const canEditOwn = hasPermission(user, 'execution-monitoring.updates-edit-own');
  const canManageUpdates = hasPermission(user, 'execution-monitoring.updates-manage');
  const canRecordProgress = hasPermission(user, 'execution-monitoring.progress-record');
  const canManageWeights = hasPermission(user, 'execution-monitoring.weights-manage');
  const canViewCameras = hasAnyPermission(user, ['execution-monitoring.cameras-view', 'execution-monitoring.cameras-manage']);
  const canManageCameras = hasPermission(user, 'execution-monitoring.cameras-manage');
  const currentUserId = Number(user?.id ?? 0);

  const [project, setProject] = useState<EmgProject | null>(null);
  const [summary, setSummary] = useState<EmgExecutionSummary | null>(null);
  const [updates, setUpdates] = useState<EmgExecutionUpdate[]>([]);
  const [history, setHistory] = useState<EmgExecutionProgressHistory[]>([]);
  const [cameras, setCameras] = useState<EmgExecutionCamera[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const [toast, setToast] = useState<{ severity: 'success' | 'info' | 'warning' | 'error'; text: string } | null>(null);

  const [activeTab, setActiveTab] = useState(0);
  const [historySectionFilter, setHistorySectionFilter] = useState<string>('all');
  const [gallerySectionFilter, setGallerySectionFilter] = useState<string>('all');
  const [galleryDateFilter, setGalleryDateFilter] = useState<string>('');

  // Dialogs
  const [updateDialogOpen, setUpdateDialogOpen] = useState(false);
  const [editingUpdate, setEditingUpdate] = useState<EmgExecutionUpdate | null>(null);
  const [progressSection, setProgressSection] = useState<EmgExecutionSection | null>(null);
  const [weightsOpen, setWeightsOpen] = useState(false);
  const [cameraDialogOpen, setCameraDialogOpen] = useState(false);
  const [editingCamera, setEditingCamera] = useState<EmgExecutionCamera | null>(null);

  // Hide update dialog
  const [hidingUpdate, setHidingUpdate] = useState<EmgExecutionUpdate | null>(null);
  const [hideReason, setHideReason] = useState('');
  const [hideSaving, setHideSaving] = useState(false);
  const [hideError, setHideError] = useState('');

  // Authenticated private media blob cache (key: `${updateId}:${attachmentId}` -> objectURL)
  const [mediaUrls, setMediaUrls] = useState<Record<string, string>>({});
  const mediaUrlsRef = useRef<Record<string, string>>({});
  const mediaRequestedRef = useRef<Set<string>>(new Set());
  const [lightboxIndex, setLightboxIndex] = useState<number | null>(null);

  useEffect(() => {
    if (Number.isInteger(projectId) && projectId > 0) {
      setActiveProjectId(projectId);
    }
  }, [projectId, setActiveProjectId]);

  useEffect(() => {
    return () => {
      Object.values(mediaUrlsRef.current).forEach((u) => URL.revokeObjectURL(u));
      mediaUrlsRef.current = {};
      mediaRequestedRef.current.clear();
    };
  }, []);

  const loadAll = useCallback(async () => {
    if (!Number.isInteger(projectId) || projectId <= 0) {
      setError('معرف المشروع غير صالح.');
      setLoading(false);
      return;
    }
    setLoading(true);
    setError('');
    try {
      const [projRes, sumRes, updRes, histRes, camRes] = await Promise.allSettled([
        getEmgProject(projectId),
        canView ? getEmgExecutionSummary(projectId) : Promise.resolve(null),
        canView ? getEmgExecutionUpdates(projectId, 1, 100) : Promise.resolve([]),
        canView ? getEmgExecutionHistory(projectId) : Promise.resolve([]),
        canViewCameras ? getEmgExecutionCameras(projectId) : Promise.resolve([])
      ]);

      if (projRes.status === 'fulfilled') {
        setProject(projRes.value);
      } else {
        setError('تعذر تحميل بيانات المشروع أو لا تملك صلاحية الوصول لهذا المشروع.');
      }

      if (sumRes.status === 'fulfilled') {
        setSummary(sumRes.value);
      } else if (canView) {
        const status = (sumRes.reason as any)?.response?.status;
        if (status === 403) {
          setError('لا تملك صلاحية عرض متابعة التنفيذ لهذا المشروع.');
        }
      }

      if (updRes.status === 'fulfilled') setUpdates(updRes.value ?? []);
      if (histRes.status === 'fulfilled') setHistory(histRes.value ?? []);
      if (camRes.status === 'fulfilled') setCameras(camRes.value ?? []);
    } finally {
      setLoading(false);
    }
  }, [projectId, canView, canViewCameras]);

  useEffect(() => {
    void loadAll();
  }, [loadAll]);

  // Build project-scoped photo list from published updates
  const allGalleryPhotos = useMemo<GalleryPhotoItem[]>(() => {
    const list: GalleryPhotoItem[] = [];
    for (const u of updates) {
      if (u.isHidden || !u.attachmentIds?.length) continue;
      for (const attId of u.attachmentIds) {
        list.push({
          key: `${u.id}:${attId}`,
          updateId: u.id,
          attachmentId: attId,
          sectionId: u.sectionId,
          sectionName: u.sectionName,
          executionDate: u.executionDate,
          title: u.title || u.description,
          authorDisplayName: u.authorDisplayName
        });
      }
    }
    return list;
  }, [updates]);

  const ensureMediaLoaded = useCallback((updateId: number, attachmentId: number) => {
    const key = `${updateId}:${attachmentId}`;
    if (mediaRequestedRef.current.has(key) || mediaUrlsRef.current[key]) return;
    mediaRequestedRef.current.add(key);
    void downloadEmgExecutionUpdateMedia(updateId, attachmentId)
      .then((blob) => {
        const url = URL.createObjectURL(blob);
        mediaUrlsRef.current[key] = url;
        setMediaUrls((prev) => ({ ...prev, [key]: url }));
      })
      .catch(() => {
        mediaRequestedRef.current.delete(key);
      });
  }, []);

  // Load thumbnails for visible updates / gallery
  useEffect(() => {
    if (!canView || allGalleryPhotos.length === 0) return;
    allGalleryPhotos.slice(0, 30).forEach((item) => {
      ensureMediaLoaded(item.updateId, item.attachmentId);
    });
  }, [allGalleryPhotos, canView, ensureMediaLoaded]);

  const filteredGalleryPhotos = useMemo(() => {
    return allGalleryPhotos.filter((item) => {
      if (gallerySectionFilter !== 'all') {
        if (gallerySectionFilter === 'general') {
          if (item.sectionId != null) return false;
        } else if (String(item.sectionId) !== gallerySectionFilter) {
          return false;
        }
      }
      if (galleryDateFilter && item.executionDate !== galleryDateFilter) return false;
      return true;
    });
  }, [allGalleryPhotos, gallerySectionFilter, galleryDateFilter]);

  const filteredHistory = useMemo(() => {
    if (historySectionFilter === 'all') return history;
    return history.filter((h) => String(h.sectionId) === historySectionFilter);
  }, [history, historySectionFilter]);

  const authorNameById = useMemo(() => {
    const map = new Map<number, string>();
    for (const u of updates) {
      if (u.authorId && u.authorDisplayName) map.set(u.authorId, u.authorDisplayName);
    }
    return map;
  }, [updates]);

  const handleConfirmHide = async () => {
    if (!hidingUpdate || hideSaving) return;
    if (!hideReason.trim()) {
      setHideError('يرجى كتابة سبب إخفاء التحديث.');
      return;
    }
    setHideSaving(true);
    setHideError('');
    try {
      await hideEmgExecutionUpdate(projectId, hidingUpdate.id, {
        reason: hideReason.trim(),
        concurrencyVersion: hidingUpdate.concurrencyVersion
      });
      setHidingUpdate(null);
      setHideReason('');
      setToast({ severity: 'info', text: 'تم إخفاء التحديث التنفيذي بنجاح مع الإبقاء على نسب الإنجاز المسجلة.' });
      await loadAll();
    } catch (err: any) {
      const code = err?.response?.data?.code;
      setHideError(
        code === 'EXECUTION_UPDATE_CONFLICT'
          ? 'تم تعديل التحديث من مستخدم آخر؛ يرجى تحديث الصفحة ثم المحاولة مجدداً.'
          : err?.response?.data?.message || err?.message || 'تعذر إخفاء التحديث.'
      );
    } finally {
      setHideSaving(false);
    }
  };

  if (loading && !project) {
    return (
      <Stack spacing={2} sx={{ pb: 4 }}>
        <Skeleton variant="rounded" height={160} sx={{ borderRadius: 3 }} />
        <Skeleton variant="rounded" height={150} sx={{ borderRadius: 3 }} />
        <Skeleton variant="rounded" height={240} sx={{ borderRadius: 3 }} />
      </Stack>
    );
  }

  if (error && !project) {
    return (
      <Alert severity="error" action={<Button onClick={() => void loadAll()}>إعادة المحاولة</Button>}>
        {error}
      </Alert>
    );
  }

  const enabledSections = (summary?.sections ?? []).filter((s) => s.isEnabled);
  const weightedSections = enabledSections.filter((s) => s.normalizedWeight > 0);
  const overallProgress = summary?.overallProgress ?? null;
  const remainingProgress =
    summary?.isComplete && overallProgress != null
      ? Math.max(0, Number((100 - overallProgress).toFixed(2)))
      : null;

  const stateMeta =
    summary?.state === 'complete'
      ? { label: 'التقييم مكتمل 100%', color: 'success' as const }
      : summary?.state === 'unconfigured'
        ? { label: 'الأقسام غير مهيأة بعد', color: 'default' as const }
        : { label: `تغطية التقييم غير مكتملة (${Number((summary?.assessmentCoverage ?? 0).toFixed(1))}%)`, color: 'warning' as const };

  return (
    <Box sx={{ pb: 4, maxWidth: 1120, mx: 'auto', width: '100%' }}>
      {/* 1. Active Project Header */}
      <Card
        sx={{
          borderRadius: 3.5,
          color: '#fff',
          background: 'linear-gradient(135deg, #0d47a1 0%, #1565c0 55%, #1e88e5 100%)',
          boxShadow: '0 14px 30px rgba(13, 71, 161, 0.22)',
          mb: 2
        }}
      >
        <CardContent sx={{ p: { xs: 2, sm: 2.5 } }}>
          <Stack spacing={1.5}>
            <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
              <Button
                component={Link}
                to={`/emg/projects/${projectId}`}
                size="small"
                startIcon={<IconArrowRight size={16} />}
                sx={{ color: '#fff', bgcolor: 'rgba(255,255,255,0.16)', borderRadius: 2, fontWeight: 700, '&:hover': { bgcolor: 'rgba(255,255,255,0.26)' } }}
              >
                تفاصيل المشروع
              </Button>
              <Stack direction="row" spacing={1} alignItems="center">
                {project?.code && (
                  <Chip
                    size="small"
                    label={project.code}
                    sx={{ bgcolor: 'rgba(255,255,255,0.2)', color: '#fff', fontWeight: 800, height: 24 }}
                  />
                )}
                <IconButton
                  size="small"
                  aria-label="تحديث البيانات"
                  onClick={() => void loadAll()}
                  sx={{ color: '#fff', bgcolor: 'rgba(255,255,255,0.14)' }}
                >
                  <IconRefresh size={17} />
                </IconButton>
              </Stack>
            </Stack>

            <Stack
              direction={{ xs: 'column', sm: 'row' }}
              justifyContent="space-between"
              alignItems={{ xs: 'stretch', sm: 'center' }}
              spacing={1.25}
            >
              <Box sx={{ minWidth: 0 }}>
                <Typography variant="caption" sx={{ color: 'rgba(255,255,255,0.85)', fontWeight: 700 }}>
                  متابعة التنفيذ الميداني
                </Typography>
                <Typography variant="h2" sx={{ color: '#fff', fontWeight: 900, fontSize: { xs: '1.3rem', sm: '1.65rem' } }}>
                  {project?.name}
                </Typography>
                <Stack direction="row" spacing={0.75} alignItems="center" sx={{ mt: 0.35, color: 'rgba(255,255,255,0.88)' }}>
                  <IconMapPin size={15} />
                  <Typography variant="body2" sx={{ color: 'rgba(255,255,255,0.88)' }} noWrap>
                    {project?.location || 'موقع المشروع'}
                  </Typography>
                </Stack>
              </Box>

              {projects.length > 1 && (
                <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 230 } }}>
                  <Select
                    value={String(projectId)}
                    aria-label="تبديل المشروع النشط"
                    onChange={(e) => {
                      const nextId = Number(e.target.value);
                      setActiveProjectId(nextId);
                      navigate(`/emg/projects/${nextId}/execution`);
                    }}
                    sx={{
                      bgcolor: 'rgba(255,255,255,0.16)',
                      color: '#fff',
                      borderRadius: 2.5,
                      fontWeight: 700,
                      fontSize: { xs: '1rem', sm: '0.875rem' },
                      '& .MuiOutlinedInput-notchedOutline': { borderColor: 'rgba(255,255,255,0.35)' },
                      '& .MuiSvgIcon-root': { color: '#fff' }
                    }}
                  >
                    {projects.map((p) => (
                      <MenuItem key={p.id} value={String(p.id)}>
                        {p.name} ({p.code})
                      </MenuItem>
                    ))}
                  </Select>
                </FormControl>
              )}
            </Stack>

            <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
              {canCreateUpdate && (
                <Button
                  fullWidth={downSM}
                  variant="contained"
                  size="large"
                  startIcon={<IconPlus size={20} />}
                  onClick={() => {
                    setEditingUpdate(null);
                    setUpdateDialogOpen(true);
                  }}
                  sx={{
                    minHeight: 46,
                    borderRadius: 2.5,
                    bgcolor: '#ffffff',
                    color: '#0d47a1',
                    fontWeight: 900,
                    px: 2.5,
                    '&:hover': { bgcolor: '#eef5ff' }
                  }}
                >
                  إضافة تحديث تنفيذي
                </Button>
              )}

              {canManageWeights && (
                <Button
                  fullWidth={downSM}
                  variant="outlined"
                  size="large"
                  startIcon={<IconAdjustmentsHorizontal size={18} />}
                  onClick={() => setWeightsOpen(true)}
                  sx={{
                    minHeight: 46,
                    borderRadius: 2.5,
                    color: '#fff',
                    borderColor: 'rgba(255,255,255,0.45)',
                    fontWeight: 800,
                    '&:hover': { borderColor: '#fff', bgcolor: 'rgba(255,255,255,0.12)' }
                  }}
                >
                  إعدادات الأوزان
                </Button>
              )}
            </Stack>
          </Stack>
        </CardContent>
      </Card>

      {toast && (
        <Alert severity={toast.severity} onClose={() => setToast(null)} sx={{ mb: 2, borderRadius: 2.5, fontWeight: 700 }}>
          {toast.text}
        </Alert>
      )}
      {error && (
        <Alert severity="error" sx={{ mb: 2, borderRadius: 2.5 }}>
          {error}
        </Alert>
      )}

      {/* 2. Authoritative Weighted Completion Summary */}
      {canView && summary && (
        <MainCard sx={{ mb: 2, borderRadius: 3 }}>
          <Stack spacing={2}>
            <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1}>
              <Stack direction="row" spacing={1} alignItems="center">
                <Avatar sx={{ width: 38, height: 38, bgcolor: 'primary.light', color: 'primary.dark', borderRadius: 2 }}>
                  <IconTimeline size={21} />
                </Avatar>
                <Box>
                  <Typography variant="h4" sx={{ fontWeight: 900 }}>
                    مؤشر الإنجاز الموزون للمشروع
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    محسوب تلقائياً من الخادم حسب الأوزان المعتمدة للأقسام المفعّلة
                  </Typography>
                </Box>
              </Stack>
              <Chip label={stateMeta.label} color={stateMeta.color} size="small" sx={{ fontWeight: 800 }} />
            </Stack>

            <Grid container spacing={1.5}>
              <Grid size={{ xs: 12, sm: 4 }}>
                <Box
                  sx={{
                    p: 1.75,
                    borderRadius: 2.5,
                    border: '1px solid',
                    borderColor: 'divider',
                    bgcolor: 'background.default',
                    height: '100%'
                  }}
                >
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                    نسبة الإنجاز الكلية
                  </Typography>
                  <Typography
                    variant="h2"
                    color={summary.isComplete ? 'primary.main' : 'warning.main'}
                    sx={{ fontWeight: 900, mt: 0.5, fontVariantNumeric: 'tabular-nums' }}
                  >
                    {summary.isComplete && overallProgress != null
                      ? `${Number(overallProgress.toFixed(2))}%`
                      : summary.state === 'unconfigured'
                        ? 'غير مهيأ'
                        : 'قيد الاستكمال'}
                  </Typography>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5 }}>
                    {summary.isComplete
                      ? 'جميع الأقسام الموزونة مقاسة بالكامل'
                      : `المساهمة المؤكدة حتى الآن: ${Number(summary.confirmedContribution.toFixed(2))}%`}
                  </Typography>
                </Box>
              </Grid>

              <Grid size={{ xs: 6, sm: 4 }}>
                <Box
                  sx={{
                    p: 1.75,
                    borderRadius: 2.5,
                    border: '1px solid',
                    borderColor: 'divider',
                    bgcolor: 'background.default',
                    height: '100%'
                  }}
                >
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                    المتبقي للاكتمال
                  </Typography>
                  <Typography variant="h2" sx={{ fontWeight: 900, mt: 0.5, fontVariantNumeric: 'tabular-nums' }}>
                    {remainingProgress != null ? `${remainingProgress}%` : '—'}
                  </Typography>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5 }}>
                    {remainingProgress != null ? 'من إجمالي نطاق المشروع' : 'يتحدد عند قياس جميع الأقسام'}
                  </Typography>
                </Box>
              </Grid>

              <Grid size={{ xs: 6, sm: 4 }}>
                <Box
                  sx={{
                    p: 1.75,
                    borderRadius: 2.5,
                    border: '1px solid',
                    borderColor: 'divider',
                    bgcolor: 'background.default',
                    height: '100%'
                  }}
                >
                  <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                    تغطية التقييم
                  </Typography>
                  <Typography
                    variant="h2"
                    color={summary.assessmentCoverage >= 100 ? 'success.main' : 'warning.main'}
                    sx={{ fontWeight: 900, mt: 0.5, fontVariantNumeric: 'tabular-nums' }}
                  >
                    {Number(summary.assessmentCoverage.toFixed(1))}%
                  </Typography>
                  <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.5 }}>
                    لا يتم افتراض الصفر للأقسام غير المقاسة
                  </Typography>
                </Box>
              </Grid>
            </Grid>

            {summary.state === 'incomplete' && (
              <Alert severity="warning" sx={{ borderRadius: 2 }}>
                تغطية التقييم غير مكتملة ({Number(summary.assessmentCoverage.toFixed(1))}%): توجد أقسام تنفيذية لم تُسجَّل لها نسبة إنجاز بعد. المساهمة المؤكدة حالياً هي{' '}
                <strong>{Number(summary.confirmedContribution.toFixed(2))}%</strong> ولا يتم احتساب الأقسام غير المقاسة كصفر.
              </Alert>
            )}

            {summary.state === 'unconfigured' && (
              <Alert
                severity="info"
                sx={{ borderRadius: 2 }}
                action={
                  canManageWeights ? (
                    <Button size="small" color="inherit" onClick={() => setWeightsOpen(true)}>
                      تهيئة الأقسام
                    </Button>
                  ) : undefined
                }
              >
                لم يتم تفعيل أقسام تنفيذية موزونة لهذا المشروع بعد.
              </Alert>
            )}

            {/* Dynamic Section Progress Bars */}
            {weightedSections.length > 0 && (
              <>
                <Divider />
                <Typography variant="subtitle1" sx={{ fontWeight: 900 }}>
                  تقدم الأقسام التنفيذية ({weightedSections.length})
                </Typography>
                <Grid container spacing={1.5}>
                  {weightedSections.map((sec) => {
                    const measured = sec.completionPercentage != null;
                    const barVal = measured ? Math.min(100, Math.max(0, sec.completionPercentage ?? 0)) : 0;
                    return (
                      <Grid key={sec.id} size={{ xs: 12, md: 6 }}>
                        <Card variant="outlined" sx={{ borderRadius: 2.5, height: '100%' }}>
                          <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                            <Stack spacing={1}>
                              <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1}>
                                <Box sx={{ minWidth: 0 }}>
                                  <Typography variant="subtitle1" sx={{ fontWeight: 800 }} noWrap>
                                    {sec.name}
                                  </Typography>
                                  <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                    الوزن المعتمد: {Number(sec.normalizedWeight.toFixed(1))}%
                                  </Typography>
                                </Box>
                                <Stack direction="row" spacing={0.75} alignItems="center">
                                  <Chip
                                    size="small"
                                    label={fmtPct(sec.completionPercentage, sec.isExplicitZero)}
                                    color={!measured ? 'default' : barVal >= 100 ? 'success' : 'primary'}
                                    variant={measured ? 'filled' : 'outlined'}
                                    sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}
                                  />
                                  {canRecordProgress && (
                                    <Button
                                      size="small"
                                      variant="outlined"
                                      startIcon={<IconPercentage size={14} />}
                                      onClick={() => setProgressSection(sec)}
                                      sx={{ borderRadius: 2, fontWeight: 700, minWidth: 0, px: 1.25 }}
                                    >
                                      تحديث النسبة
                                    </Button>
                                  )}
                                </Stack>
                              </Stack>

                              <LinearProgress
                                variant="determinate"
                                value={barVal}
                                color={!measured ? 'inherit' : barVal >= 100 ? 'success' : 'primary'}
                                sx={{
                                  height: 9,
                                  borderRadius: 5,
                                  bgcolor: theme.palette.mode === 'dark' ? 'rgba(255,255,255,0.08)' : 'rgba(0,0,0,0.07)'
                                }}
                              />
                            </Stack>
                          </CardContent>
                        </Card>
                      </Grid>
                    );
                  })}
                </Grid>
              </>
            )}
          </Stack>
        </MainCard>
      )}

      {/* 3. Main Content Tabs: Updates | Progress History | Photo Gallery | Live Cameras */}
      <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden' }}>
        <Tabs
          value={activeTab}
          onChange={(_, v) => setActiveTab(v)}
          variant="scrollable"
          scrollButtons="auto"
          sx={{ borderBottom: 1, borderColor: 'divider', px: 1 }}
        >
          <Tab label={`التحديثات التنفيذية (${updates.length})`} icon={<IconBuilding size={17} />} iconPosition="start" sx={{ fontWeight: 800 }} />
          <Tab label={`سجل التقدم (${history.length})`} icon={<IconHistory size={17} />} iconPosition="start" sx={{ fontWeight: 800 }} />
          <Tab label={`معرض الصور (${allGalleryPhotos.length})`} icon={<IconPhoto size={17} />} iconPosition="start" sx={{ fontWeight: 800 }} />
          {canViewCameras && (
            <Tab label={`الكاميرات المباشرة (${cameras.length})`} icon={<IconCamera size={17} />} iconPosition="start" sx={{ fontWeight: 800 }} />
          )}
        </Tabs>

        <Box sx={{ p: { xs: 1.5, sm: 2.25 } }}>
          {/* TAB 0: Latest Execution Updates */}
          {activeTab === 0 && (
            <Stack spacing={1.5}>
              {updates.length === 0 ? (
                <Box sx={{ py: 5, textAlign: 'center' }}>
                  <Typography variant="subtitle1" color="text.secondary" sx={{ fontWeight: 700, mb: 1.5 }}>
                    لا توجد تحديثات تنفيذية منشورة لهذا المشروع حتى الآن.
                  </Typography>
                  {canCreateUpdate && (
                    <Button
                      variant="contained"
                      startIcon={<IconPlus size={18} />}
                      onClick={() => {
                        setEditingUpdate(null);
                        setUpdateDialogOpen(true);
                      }}
                      sx={{ borderRadius: 2, fontWeight: 800 }}
                    >
                      نشر أول تحديث تنفيذي
                    </Button>
                  )}
                </Box>
              ) : (
                updates.map((upd) => {
                  const canEditThis = canManageUpdates || (canEditOwn && upd.authorId === currentUserId);
                  const videoHref = safeHttpsUrl(upd.externalVideoUrl);
                  return (
                    <Card key={upd.id} variant="outlined" sx={{ borderRadius: 2.5 }}>
                      <CardContent sx={{ p: { xs: 1.5, sm: 2 } }}>
                        <Stack spacing={1.25}>
                          <Stack direction="row" justifyContent="space-between" alignItems="flex-start" spacing={1}>
                            <Box sx={{ minWidth: 0 }}>
                              <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap alignItems="center">
                                <Typography variant="subtitle1" sx={{ fontWeight: 900 }}>
                                  {upd.title || upd.sectionName || 'تحديث تنفيذي'}
                                </Typography>
                                {upd.sectionName && (
                                  <Chip size="small" label={upd.sectionName} color="primary" variant="outlined" sx={{ fontWeight: 700, height: 22 }} />
                                )}
                                {upd.completionPercentage != null && (
                                  <Chip
                                    size="small"
                                    label={`إنجاز: ${Number(upd.completionPercentage.toFixed(2))}%`}
                                    color="success"
                                    sx={{ fontWeight: 800, height: 22, fontVariantNumeric: 'tabular-nums' }}
                                  />
                                )}
                              </Stack>
                              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.35 }}>
                                {upd.authorDisplayName} · {fmtDateAr(upd.executionDate)}
                              </Typography>
                            </Box>

                            <Stack direction="row" spacing={0.5} flexShrink={0}>
                              {canEditThis && (
                                <IconButton
                                  size="small"
                                  aria-label="تعديل التحديث"
                                  onClick={() => {
                                    setEditingUpdate(upd);
                                    setUpdateDialogOpen(true);
                                  }}
                                >
                                  <IconEdit size={17} />
                                </IconButton>
                              )}
                              {canManageUpdates && (
                                <IconButton
                                  size="small"
                                  color="error"
                                  aria-label="إخفاء التحديث"
                                  onClick={() => {
                                    setHidingUpdate(upd);
                                    setHideReason('');
                                    setHideError('');
                                  }}
                                >
                                  <IconEyeOff size={17} />
                                </IconButton>
                              )}
                            </Stack>
                          </Stack>

                          {upd.description && (
                            <Typography variant="body2" sx={{ whiteSpace: 'pre-wrap', lineHeight: 1.65 }}>
                              {upd.description}
                            </Typography>
                          )}

                          {videoHref && (
                            <Button
                              component="a"
                              href={videoHref}
                              target="_blank"
                              rel="noopener noreferrer"
                              size="small"
                              variant="outlined"
                              color="secondary"
                              startIcon={<IconVideo size={16} />}
                              endIcon={<IconExternalLink size={14} />}
                              sx={{ alignSelf: 'flex-start', borderRadius: 2, fontWeight: 700 }}
                            >
                              مشاهدة الفيديو الخارجي
                            </Button>
                          )}

                          {upd.attachmentIds?.length > 0 && (
                            <Box
                              sx={{
                                display: 'grid',
                                gridTemplateColumns: 'repeat(auto-fill, minmax(92px, 1fr))',
                                gap: 1,
                                pt: 0.5
                              }}
                            >
                              {upd.attachmentIds.map((attId) => {
                                const key = `${upd.id}:${attId}`;
                                const src = mediaUrls[key];
                                const idxInGallery = filteredGalleryPhotos.findIndex((p) => p.key === key);
                                return (
                                  <Box
                                    key={key}
                                    role="button"
                                    tabIndex={0}
                                    aria-label="عرض الصورة بالحجم الكامل"
                                    onClick={() => {
                                      ensureMediaLoaded(upd.id, attId);
                                      if (idxInGallery >= 0) {
                                        setLightboxIndex(idxInGallery);
                                      } else {
                                        setGallerySectionFilter('all');
                                        setGalleryDateFilter('');
                                        const allIdx = allGalleryPhotos.findIndex((p) => p.key === key);
                                        if (allIdx >= 0) setLightboxIndex(allIdx);
                                      }
                                    }}
                                    onKeyDown={(e) => {
                                      if (e.key === 'Enter' || e.key === ' ') {
                                        e.preventDefault();
                                        const allIdx = allGalleryPhotos.findIndex((p) => p.key === key);
                                        if (allIdx >= 0) setLightboxIndex(allIdx);
                                      }
                                    }}
                                    sx={{
                                      borderRadius: 2,
                                      overflow: 'hidden',
                                      border: '1px solid',
                                      borderColor: 'divider',
                                      aspectRatio: '1 / 1',
                                      cursor: 'pointer',
                                      bgcolor: 'background.default',
                                      display: 'grid',
                                      placeItems: 'center'
                                    }}
                                  >
                                    {src ? (
                                      <Box
                                        component="img"
                                        src={src}
                                        alt={upd.title || 'صورة تنفيذية'}
                                        sx={{ width: '100%', height: '100%', objectFit: 'cover', display: 'block' }}
                                      />
                                    ) : (
                                      <CircularProgress size={20} />
                                    )}
                                  </Box>
                                );
                              })}
                            </Box>
                          )}
                        </Stack>
                      </CardContent>
                    </Card>
                  );
                })
              )}
            </Stack>
          )}

          {/* TAB 1: Progress History */}
          {activeTab === 1 && (
            <Stack spacing={1.5}>
              <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1}>
                <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
                  السجل التاريخي لقياسات الإنجاز
                </Typography>
                <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 220 } }}>
                  <InputLabel>تصفية حسب القسم</InputLabel>
                  <Select
                    value={historySectionFilter}
                    label="تصفية حسب القسم"
                    onChange={(e) => setHistorySectionFilter(String(e.target.value))}
                  >
                    <MenuItem value="all">كل الأقسام</MenuItem>
                    {enabledSections.map((s) => (
                      <MenuItem key={s.id} value={String(s.id)}>
                        {s.name}
                      </MenuItem>
                    ))}
                  </Select>
                </FormControl>
              </Stack>

              {filteredHistory.length === 0 ? (
                <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center', fontWeight: 600 }}>
                  لا توجد قياسات مسجلة في سجل التقدم حتى الآن.
                </Typography>
              ) : (
                filteredHistory.map((ev) => (
                  <Card key={ev.id} variant="outlined" sx={{ borderRadius: 2.5 }}>
                    <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                      <Stack spacing={0.75}>
                        <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                          <Stack direction="row" spacing={0.75} alignItems="center" flexWrap="wrap" useFlexGap>
                            <Typography variant="subtitle2" sx={{ fontWeight: 900 }}>
                              {ev.sectionName}
                            </Typography>
                            <Chip
                              size="small"
                              color={ev.isCorrection ? 'warning' : 'primary'}
                              label={`${ev.previousPercentage == null ? 'غير مقاس' : `${Number(ev.previousPercentage.toFixed(2))}%`} ← ${Number(ev.newPercentage.toFixed(2))}%`}
                              sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}
                            />
                            {ev.isCorrection && (
                              <Chip size="small" color="warning" variant="outlined" label="تصحيح مدقق" sx={{ fontWeight: 800 }} />
                            )}
                          </Stack>
                          <Typography variant="caption" color="text.secondary">
                            {fmtDateAr(ev.executionDate)}
                          </Typography>
                        </Stack>

                        <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                          المسجّل: {authorNameById.get(ev.authorId) || `مستخدم #${ev.authorId}`} · إصدار الأوزان v{ev.weightConfigurationVersion} · تغطية التقييم{' '}
                          {Number(ev.assessmentCoverage.toFixed(1))}%
                          {ev.calculatedProjectProgress != null
                            ? ` · إنجاز المشروع الناتج: ${Number(ev.calculatedProjectProgress.toFixed(2))}%`
                            : ''}
                        </Typography>

                        {ev.correctionReason && (
                          <Alert severity="warning" icon={false} sx={{ py: 0.4, px: 1.25, borderRadius: 1.5, fontSize: '0.8rem' }}>
                            سبب التصحيح: {ev.correctionReason}
                          </Alert>
                        )}
                      </Stack>
                    </CardContent>
                  </Card>
                ))
              )}
            </Stack>
          )}

          {/* TAB 2: Project-Scoped Photo Gallery */}
          {activeTab === 2 && (
            <Stack spacing={1.75}>
              <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} alignItems={{ xs: 'stretch', sm: 'center' }}>
                <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 210 } }}>
                  <InputLabel>القسم التنفيذي</InputLabel>
                  <Select
                    value={gallerySectionFilter}
                    label="القسم التنفيذي"
                    onChange={(e) => setGallerySectionFilter(String(e.target.value))}
                  >
                    <MenuItem value="all">كل الأقسام</MenuItem>
                    <MenuItem value="general">تحديثات عامة</MenuItem>
                    {enabledSections.map((s) => (
                      <MenuItem key={s.id} value={String(s.id)}>
                        {s.name}
                      </MenuItem>
                    ))}
                  </Select>
                </FormControl>

                <TextField
                  size="small"
                  type="date"
                  label="تصفية بالتاريخ"
                  value={galleryDateFilter}
                  onChange={(e) => setGalleryDateFilter(e.target.value)}
                  InputLabelProps={{ shrink: true }}
                  sx={{ minWidth: { xs: '100%', sm: 185 } }}
                />

                {(gallerySectionFilter !== 'all' || galleryDateFilter) && (
                  <Button
                    size="small"
                    color="inherit"
                    onClick={() => {
                      setGallerySectionFilter('all');
                      setGalleryDateFilter('');
                    }}
                  >
                    مسح الفلاتر
                  </Button>
                )}
              </Stack>

              {filteredGalleryPhotos.length === 0 ? (
                <Box sx={{ py: 5, textAlign: 'center' }}>
                  <Typography color="text.secondary" sx={{ fontWeight: 700 }}>
                    {allGalleryPhotos.length === 0
                      ? 'لا توجد صور مرفوعة لهذا المشروع حتى الآن. أضف تحديثاً تنفيذياً مع صور الموقع لتظهر هنا.'
                      : 'لا توجد صور مطابقة لمعايير التصفية الحالية.'}
                  </Typography>
                </Box>
              ) : (
                <Grid container spacing={1.25}>
                  {filteredGalleryPhotos.map((photo, idx) => {
                    const src = mediaUrls[photo.key];
                    return (
                      <Grid key={photo.key} size={{ xs: 6, sm: 4, md: 3 }}>
                        <Card
                          variant="outlined"
                          onClick={() => {
                            ensureMediaLoaded(photo.updateId, photo.attachmentId);
                            setLightboxIndex(idx);
                          }}
                          sx={{ borderRadius: 2.5, overflow: 'hidden', cursor: 'pointer', height: '100%' }}
                        >
                          <Box
                            sx={{
                              aspectRatio: '4 / 3',
                              bgcolor: 'background.default',
                              display: 'grid',
                              placeItems: 'center',
                              overflow: 'hidden'
                            }}
                          >
                            {src ? (
                              <Box
                                component="img"
                                src={src}
                                alt={photo.title || 'صورة موقع'}
                                sx={{ width: '100%', height: '100%', objectFit: 'cover', display: 'block' }}
                              />
                            ) : (
                              <CircularProgress size={22} />
                            )}
                          </Box>
                          <CardContent sx={{ p: 1, '&:last-child': { pb: 1 } }}>
                            <Typography variant="caption" sx={{ fontWeight: 800, display: 'block' }} noWrap>
                              {photo.sectionName || 'تحديث عام'}
                            </Typography>
                            <Stack direction="row" spacing={0.5} alignItems="center" color="text.secondary">
                              <IconCalendar size={12} />
                              <Typography variant="caption" color="text.secondary" noWrap>
                                {fmtDateAr(photo.executionDate)}
                              </Typography>
                            </Stack>
                          </CardContent>
                        </Card>
                      </Grid>
                    );
                  })}
                </Grid>
              )}
            </Stack>
          )}

          {/* TAB 3: Live Camera Links */}
          {activeTab === 3 && canViewCameras && (
            <Stack spacing={1.75}>
              <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={1}>
                <Box>
                  <Typography variant="subtitle1" sx={{ fontWeight: 900 }}>
                    روابط الكاميرات المباشرة للموقع
                  </Typography>
                  <Typography variant="caption" color="text.secondary">
                    روابط مشاهدة خارجية آمنة (HTTPS) فقط — تفتح في نافذة منفصلة
                  </Typography>
                </Box>
                {canManageCameras && (
                  <Button
                    variant="contained"
                    size="small"
                    startIcon={<IconPlus size={16} />}
                    onClick={() => {
                      setEditingCamera(null);
                      setCameraDialogOpen(true);
                    }}
                    sx={{ borderRadius: 2, fontWeight: 800 }}
                  >
                    إضافة كاميرا
                  </Button>
                )}
              </Stack>

              {cameras.length === 0 ? (
                <Alert severity="info" sx={{ borderRadius: 2.5 }}>
                  لم يتم ربط أي كاميرات بث مباشر لهذا المشروع حتى الآن.
                  {canManageCameras ? ' يمكنك إضافة رابط كاميرا HTTPS آمن من زر «إضافة كاميرا».' : ''}
                </Alert>
              ) : (
                <Grid container spacing={1.5}>
                  {cameras.map((cam) => {
                    const href = safeHttpsUrl(cam.viewingUrl);
                    return (
                      <Grid key={cam.id} size={{ xs: 12, sm: 6 }}>
                        <Card variant="outlined" sx={{ borderRadius: 2.5, height: '100%' }}>
                          <CardContent sx={{ p: 1.75 }}>
                            <Stack spacing={1.25}>
                              <Stack direction="row" justifyContent="space-between" alignItems="flex-start" spacing={1}>
                                <Box sx={{ minWidth: 0 }}>
                                  <Typography variant="subtitle1" sx={{ fontWeight: 900 }} noWrap>
                                    {cam.displayName}
                                  </Typography>
                                  {cam.locationLabel && (
                                    <Typography variant="caption" color="text.secondary" noWrap>
                                      الموقع: {cam.locationLabel}
                                    </Typography>
                                  )}
                                </Box>
                                <Stack direction="row" spacing={0.5} alignItems="center">
                                  <Chip
                                    size="small"
                                    label={cam.isActive ? 'نشطة' : 'معطلة'}
                                    color={cam.isActive ? 'success' : 'default'}
                                    sx={{ fontWeight: 700 }}
                                  />
                                  {canManageCameras && (
                                    <IconButton
                                      size="small"
                                      aria-label="تعديل الكاميرا"
                                      onClick={() => {
                                        setEditingCamera(cam);
                                        setCameraDialogOpen(true);
                                      }}
                                    >
                                      <IconEdit size={16} />
                                    </IconButton>
                                  )}
                                </Stack>
                              </Stack>

                              {cam.description && (
                                <Typography variant="body2" color="text.secondary">
                                  {cam.description}
                                </Typography>
                              )}

                              {href ? (
                                <Button
                                  component="a"
                                  href={href}
                                  target="_blank"
                                  rel="noopener noreferrer"
                                  variant="outlined"
                                  color="primary"
                                  startIcon={<IconCamera size={17} />}
                                  endIcon={<IconExternalLink size={15} />}
                                  disabled={!cam.isActive}
                                  sx={{ borderRadius: 2, fontWeight: 800, alignSelf: 'flex-start' }}
                                >
                                  فتح رابط البث المباشر
                                </Button>
                              ) : (
                                <Typography variant="caption" color="error">
                                  رابط غير صالح
                                </Typography>
                              )}
                            </Stack>
                          </CardContent>
                        </Card>
                      </Grid>
                    );
                  })}
                </Grid>
              )}
            </Stack>
          )}
        </Box>
      </MainCard>

      {/* Dialogs */}
      {project && (
        <ExecutionUpdateDialog
          open={updateDialogOpen}
          project={project}
          sections={summary?.sections ?? []}
          canRecordProgress={canRecordProgress}
          editUpdate={editingUpdate}
          onClose={() => {
            setUpdateDialogOpen(false);
            setEditingUpdate(null);
          }}
          onSaved={() => {
            setToast({
              severity: 'success',
              text: editingUpdate ? 'تم حفظ تعديلات التحديث التنفيذي.' : 'تم نشر التحديث التنفيذي بنجاح وتحديث نسب الإنجاز.'
            });
            void loadAll();
          }}
        />
      )}

      <ProgressRecordDialog
        open={Boolean(progressSection)}
        projectId={projectId}
        section={progressSection}
        onClose={() => setProgressSection(null)}
        onRecorded={(updatedSummary) => {
          setSummary(updatedSummary);
          const msg =
            updatedSummary.isComplete && updatedSummary.overallProgress != null
              ? `تم تحديث النسبة — إنجاز المشروع المعتمد الآن: ${Number(updatedSummary.overallProgress.toFixed(2))}%`
              : `تم تحديث النسبة — المساهمة المؤكدة الآن: ${Number(updatedSummary.confirmedContribution.toFixed(2))}% (تغطية التقييم ${Number(updatedSummary.assessmentCoverage.toFixed(1))}%)`;
          setToast({ severity: 'success', text: msg });
          void loadAll();
        }}
      />

      <WeightsSettingsDialog
        open={weightsOpen}
        projectId={projectId}
        summary={summary}
        onClose={() => setWeightsOpen(false)}
        onUpdated={() => {
          setToast({ severity: 'success', text: 'تم تحديث إعدادات أوزان الأقسام وإعادة احتساب التقدم.' });
          void loadAll();
        }}
      />

      <CameraFormDialog
        open={cameraDialogOpen}
        projectId={projectId}
        camera={editingCamera}
        onClose={() => {
          setCameraDialogOpen(false);
          setEditingCamera(null);
        }}
        onSaved={() => {
          setToast({ severity: 'success', text: editingCamera ? 'تم تحديث بيانات الكاميرا.' : 'تمت إضافة الكاميرا المباشرة بنجاح.' });
          void loadAll();
        }}
      />

      {/* Hide Update Confirmation Dialog */}
      <Dialog
        open={Boolean(hidingUpdate)}
        onClose={() => !hideSaving && setHidingUpdate(null)}
        fullWidth
        maxWidth="xs"
        aria-labelledby="hide-update-dialog-title"
      >
        <DialogTitle id="hide-update-dialog-title" sx={{ fontWeight: 900 }}>
          إخفاء التحديث التنفيذي
        </DialogTitle>
        <DialogContent dividers>
          <Stack spacing={1.5}>
            {hideError && <Alert severity="error">{hideError}</Alert>}
            <Alert severity="info">
              سيتم إخفاء محتوى التحديث من العرض العام مع الاحتفاظ بأثر التدقيق، ولن تتأثر نسب الإنجاز المسجلة.
            </Alert>
            <TextField
              fullWidth
              required
              autoFocus
              multiline
              minRows={2}
              label="سبب الإخفاء (إلزامي)"
              placeholder="مثال: تكرار أو خطأ في النص"
              value={hideReason}
              onChange={(e) => setHideReason(e.target.value)}
              disabled={hideSaving}
            />
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={() => setHidingUpdate(null)} disabled={hideSaving} color="inherit">
            إلغاء
          </Button>
          <Button
            variant="contained"
            color="error"
            disabled={hideSaving || !hideReason.trim()}
            onClick={() => void handleConfirmHide()}
          >
            {hideSaving ? 'جاري الإخفاء...' : 'تأكيد الإخفاء'}
          </Button>
        </DialogActions>
      </Dialog>

      {/* Full-Screen Photo Lightbox */}
      <Dialog
        open={lightboxIndex !== null && Boolean(filteredGalleryPhotos[lightboxIndex])}
        onClose={() => setLightboxIndex(null)}
        fullScreen
        PaperProps={{ sx: { bgcolor: 'rgba(10, 14, 22, 0.96)', color: '#fff' } }}
      >
        {lightboxIndex !== null && filteredGalleryPhotos[lightboxIndex] && (
          <Stack sx={{ height: '100%', width: '100%' }}>
            <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ p: 1.5, borderBottom: '1px solid rgba(255,255,255,0.12)' }}>
              <Box sx={{ minWidth: 0 }}>
                <Typography variant="subtitle1" sx={{ fontWeight: 800, color: '#fff' }} noWrap>
                  {filteredGalleryPhotos[lightboxIndex].sectionName || 'صورة تنفيذية'} · {fmtDateAr(filteredGalleryPhotos[lightboxIndex].executionDate)}
                </Typography>
                <Typography variant="caption" sx={{ color: 'rgba(255,255,255,0.75)' }} noWrap>
                  {filteredGalleryPhotos[lightboxIndex].authorDisplayName} ({lightboxIndex + 1} / {filteredGalleryPhotos.length})
                </Typography>
              </Box>
              <IconButton aria-label="إغلاق العارض" onClick={() => setLightboxIndex(null)} sx={{ color: '#fff' }}>
                <IconX size={22} />
              </IconButton>
            </Stack>

            <Box sx={{ flex: 1, display: 'flex', alignItems: 'center', justifyContent: 'center', position: 'relative', p: 2, overflow: 'hidden' }}>
              {filteredGalleryPhotos.length > 1 && (
                <IconButton
                  aria-label="الصورة السابقة"
                  onClick={() =>
                    setLightboxIndex((prev) => (prev == null ? 0 : (prev - 1 + filteredGalleryPhotos.length) % filteredGalleryPhotos.length))
                  }
                  sx={{ position: 'absolute', right: 12, bgcolor: 'rgba(255,255,255,0.16)', color: '#fff', '&:hover': { bgcolor: 'rgba(255,255,255,0.28)' } }}
                >
                  <IconChevronRight size={24} />
                </IconButton>
              )}

              {mediaUrls[filteredGalleryPhotos[lightboxIndex].key] ? (
                <Box
                  component="img"
                  src={mediaUrls[filteredGalleryPhotos[lightboxIndex].key]}
                  alt={filteredGalleryPhotos[lightboxIndex].title || 'صورة تنفيذية'}
                  sx={{ maxWidth: '100%', maxHeight: '100%', objectFit: 'contain', borderRadius: 2 }}
                />
              ) : (
                <CircularProgress color="inherit" />
              )}

              {filteredGalleryPhotos.length > 1 && (
                <IconButton
                  aria-label="الصورة التالية"
                  onClick={() => setLightboxIndex((prev) => (prev == null ? 0 : (prev + 1) % filteredGalleryPhotos.length))}
                  sx={{ position: 'absolute', left: 12, bgcolor: 'rgba(255,255,255,0.16)', color: '#fff', '&:hover': { bgcolor: 'rgba(255,255,255,0.28)' } }}
                >
                  <IconChevronLeft size={24} />
                </IconButton>
              )}
            </Box>
          </Stack>
        )}
      </Dialog>
    </Box>
  );
}
