import { useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Alert,
  Avatar,
  Box,
  Button,
  Card,
  CardActionArea,
  CardContent,
  Chip,
  FormControl,
  Grid,
  MenuItem,
  Select,
  Skeleton,
  Stack,
  Typography
} from '@mui/material';
import {
  IconBuilding,
  IconChevronLeft,
  IconClipboardList,
  IconClock,
  IconHammer,
  IconMapPin,
  IconPaint,
  IconPlus,
  IconShovel,
  IconTimeline,
  IconTruckDelivery,
  IconWall
} from '@tabler/icons-react';
import { EmgUnifiedOperationOptions, getEmgOperationEntryOptions } from 'api/emg';
import useAuth from 'hooks/useAuth';
import { useActiveProject } from 'contexts/ActiveProjectContext';
import { useTodayAttendanceCache } from 'hooks/useEmgData';
import { hasAnyPermission } from 'Modules/EMG/roleAccess';

function sectionVisual(operationType: string) {
  switch (operationType) {
    case 'movements':
      return { path: 'movements', icon: <IconClipboardList size={22} />, color: '#1565c0', bg: 'rgba(21,101,192,0.12)' };
    case 'excavation':
      return { path: 'excavation', icon: <IconShovel size={22} />, color: '#b45309', bg: 'rgba(180,83,9,0.12)' };
    case 'concrete':
      return { path: 'concrete', icon: <IconWall size={22} />, color: '#4527a0', bg: 'rgba(69,39,160,0.12)' };
    case 'steel':
      return { path: 'steel', icon: <IconHammer size={22} />, color: '#0f766e', bg: 'rgba(15,118,110,0.12)' };
    case 'finishing':
    default:
      return { path: 'finishing', icon: <IconPaint size={22} />, color: '#c2410c', bg: 'rgba(194,65,12,0.12)' };
  }
}

export default function EngineerMobileDashboard() {
  const { user } = useAuth();
  const {
    projects,
    activeProject,
    activeProjectId,
    setActiveProjectId,
    loading: projectsLoading,
    failed,
    openOperationEntry
  } = useActiveProject();
  const { data: attendance } = useTodayAttendanceCache(true);

  const [entryOptions, setEntryOptions] = useState<EmgUnifiedOperationOptions | null>(null);
  const [optionsLoading, setOptionsLoading] = useState(false);

  const canCreateAnyOperation = hasAnyPermission(user, [
    'site-movements.create',
    'excavation.create',
    'concrete.create',
    'steel.create',
    'finishing.create'
  ]);
  const canAttendance = hasAnyPermission(user, ['attendance.view', 'attendance.manage']);
  const canSuppliers = hasAnyPermission(user, ['suppliers.view', 'suppliers.manage']);
  const canExecutionMonitoring = hasAnyPermission(user, ['execution-monitoring.view']);

  useEffect(() => {
    setEntryOptions(null);
    if (!activeProjectId) {
      return;
    }
    let active = true;
    setOptionsLoading(true);
    getEmgOperationEntryOptions(activeProjectId)
      .then((opts) => {
        if (active) setEntryOptions(opts);
      })
      .catch(() => {
        if (active) setEntryOptions(null);
      })
      .finally(() => {
        if (active) setOptionsLoading(false);
      });
    return () => {
      active = false;
    };
  }, [activeProjectId]);

  const canViewSection = (operationType: string) => {
    switch (operationType) {
      case 'movements':
        return hasAnyPermission(user, ['site-movements.view', 'site-movements.create', 'projects.view']);
      case 'excavation':
        return hasAnyPermission(user, ['excavation.view', 'excavation.create']);
      case 'concrete':
        return hasAnyPermission(user, ['concrete.view', 'concrete.create']);
      case 'steel':
        return hasAnyPermission(user, ['steel.view', 'steel.create']);
      case 'finishing':
        return hasAnyPermission(user, ['finishing.view', 'finishing.create']);
      default:
        return true;
    }
  };

  const workModules = useMemo(() => {
    if (!activeProjectId) return [];
    const items: Array<{ key: string; label: string; to: string; icon: React.ReactNode; color: string; bg: string }> = [];

    if (entryOptions && entryOptions.projectId === activeProjectId && entryOptions.sections.length > 0) {
      for (const sec of entryOptions.sections) {
        if (!canViewSection(sec.operationType)) continue;
        const visual = sectionVisual(sec.operationType);
        const query = sec.operationType === 'finishing' ? `?section=${encodeURIComponent(sec.name)}` : '';
        items.push({
          key: `${sec.key}-${sec.name}`,
          label: sec.name,
          to: `/emg/projects/${activeProjectId}/${visual.path}${query}`,
          icon: visual.icon,
          color: visual.color,
          bg: visual.bg
        });
      }
    }

    if (canExecutionMonitoring) {
      items.unshift({
        key: 'execution-monitoring',
        label: 'متابعة التنفيذ',
        to: `/emg/projects/${activeProjectId}/execution`,
        icon: <IconTimeline size={22} />,
        color: '#0284c7',
        bg: 'rgba(2,132,199,0.12)'
      });
    }

    if (canSuppliers) {
      items.push({
        key: 'suppliers',
        label: 'الموردون',
        to: '/emg/suppliers',
        icon: <IconTruckDelivery size={22} />,
        color: '#1d4ed8',
        bg: 'rgba(29,78,216,0.12)'
      });
    }
    return items;
  }, [activeProjectId, entryOptions, canSuppliers, canExecutionMonitoring]);

  if (projectsLoading) {
    return (
      <Stack spacing={1.75} sx={{ pb: 3 }}>
        <Skeleton variant="rounded" height={170} sx={{ borderRadius: 3.5 }} />
        <Skeleton variant="rounded" height={52} sx={{ borderRadius: 2.5 }} />
        <Grid container spacing={1.25}>
          {[0, 1, 2, 3].map((i) => (
            <Grid key={i} size={6}>
              <Skeleton variant="rounded" height={86} sx={{ borderRadius: 3 }} />
            </Grid>
          ))}
        </Grid>
      </Stack>
    );
  }

  if (failed) return <Alert severity="error">تعذر تحميل المشروعات المسندة لحسابك.</Alert>;

  return (
    <Box sx={{ pb: 3, maxWidth: 960, mx: 'auto', width: '100%' }}>
      {/* 1. Active Project Hero Card First + Fast Switcher */}
      <Card
        sx={{
          borderRadius: 3.5,
          color: '#fff',
          background: 'linear-gradient(135deg, #0d47a1 0%, #1565c0 55%, #1e88e5 100%)',
          boxShadow: '0 14px 30px rgba(13, 71, 161, 0.24)',
          mb: 1.5
        }}
      >
        <CardContent sx={{ p: { xs: 2, sm: 2.5 } }}>
          <Stack spacing={1.5}>
            <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1}>
              <Typography variant="caption" sx={{ color: 'rgba(255,255,255,0.88)', fontWeight: 700 }} noWrap>
                المشروع النشط · {user?.name || 'مهندس الموقع'}
              </Typography>
              {activeProject && (
                <Chip
                  size="small"
                  label={activeProject.code}
                  sx={{ bgcolor: 'rgba(255,255,255,0.2)', color: '#fff', fontWeight: 800, height: 24, flexShrink: 0 }}
                />
              )}
            </Stack>

            {projects.length === 0 ? (
              <Alert severity="info" sx={{ borderRadius: 2 }}>
                لا توجد مشروعات مسندة لحسابك حالياً.
              </Alert>
            ) : (
              <>
                <Stack
                  direction={{ xs: 'column', sm: 'row' }}
                  justifyContent="space-between"
                  alignItems={{ xs: 'stretch', sm: 'center' }}
                  spacing={1.25}
                >
                  <Box sx={{ minWidth: 0 }}>
                    <Typography variant="h2" sx={{ color: '#fff', fontWeight: 900, fontSize: { xs: '1.3rem', sm: '1.6rem' } }}>
                      {activeProject?.name}
                    </Typography>
                    <Stack direction="row" spacing={0.75} alignItems="center" sx={{ mt: 0.35, color: 'rgba(255,255,255,0.88)' }}>
                      <IconMapPin size={15} />
                      <Typography variant="body2" sx={{ color: 'rgba(255,255,255,0.88)' }} noWrap>
                        {activeProject?.location || 'موقع المشروع'}
                      </Typography>
                    </Stack>
                  </Box>

                  {projects.length > 1 && (
                    <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 220 } }}>
                      <Select
                        value={String(activeProjectId ?? '')}
                        aria-label="تبديل المشروع النشط"
                        onChange={(e) => setActiveProjectId(Number(e.target.value))}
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

                {/* Primary One-Handed CTA: Opens Unified Operation Entry Modal */}
                <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1}>
                  {canCreateAnyOperation && activeProjectId && (
                    <Button
                      fullWidth
                      variant="contained"
                      size="large"
                      startIcon={<IconPlus size={20} />}
                      onClick={() => openOperationEntry({ projectId: activeProjectId })}
                      sx={{
                        minHeight: 46,
                        borderRadius: 2.5,
                        bgcolor: '#ffffff',
                        color: '#0d47a1',
                        fontWeight: 900,
                        fontSize: '0.96rem',
                        '&:hover': { bgcolor: '#eef5ff' }
                      }}
                    >
                      تسجيل عملية جديدة
                    </Button>
                  )}
                  {canAttendance && (
                    <Button
                      component={Link}
                      to="/emg/attendance"
                      variant="outlined"
                      size="large"
                      startIcon={<IconClock size={18} />}
                      sx={{
                        minHeight: 46,
                        minWidth: { sm: 185 },
                        borderRadius: 2.5,
                        color: '#fff',
                        borderColor: 'rgba(255,255,255,0.45)',
                        fontWeight: 800,
                        '&:hover': { borderColor: '#fff', bgcolor: 'rgba(255,255,255,0.12)' }
                      }}
                    >
                      {attendance ? 'تم تسجيل الحضور' : 'تسجيل الحضور'}
                    </Button>
                  )}
                </Stack>
              </>
            )}
          </Stack>
        </CardContent>
      </Card>

      {/* 2. Project Details CTA directly below Active Project */}
      {activeProjectId && (
        <Button
          component={Link}
          to={`/emg/projects/${activeProjectId}`}
          fullWidth
          variant="outlined"
          color="primary"
          startIcon={<IconBuilding size={18} />}
          endIcon={<IconChevronLeft size={18} />}
          sx={{
            mb: 2,
            minHeight: 46,
            borderRadius: 2.5,
            fontWeight: 800,
            justifyContent: 'space-between',
            px: 2
          }}
        >
          تفاصيل المشروع
        </Button>
      )}

      {/* 3. Dynamic Execution Shortcuts from enabled project sections */}
      {activeProjectId && (
        <Box>
          <Typography variant="h4" sx={{ fontWeight: 800, mb: 1.25 }}>
            أقسام التنفيذ السريعة
          </Typography>
          {optionsLoading ? (
            <Grid container spacing={1.25}>
              {[0, 1, 2, 3].map((i) => (
                <Grid key={i} size={{ xs: 6, sm: 4 }}>
                  <Skeleton variant="rounded" height={86} sx={{ borderRadius: 3 }} />
                </Grid>
              ))}
            </Grid>
          ) : workModules.length === 0 ? (
            <Alert severity="info" sx={{ borderRadius: 2.5 }}>
              لا توجد أقسام تنفيذ مفعّلة لهذا المشروع.
            </Alert>
          ) : (
            <Grid container spacing={1.25}>
              {workModules.map((mod) => (
                <Grid key={mod.key} size={{ xs: 6, sm: 4 }}>
                  <Card variant="outlined" sx={{ borderRadius: 3, height: '100%' }}>
                    <CardActionArea component={Link} to={mod.to} sx={{ height: '100%', p: 1.5 }}>
                      <Stack spacing={0.85} alignItems="center" textAlign="center">
                        <Avatar sx={{ width: 44, height: 44, borderRadius: 2.5, bgcolor: mod.bg, color: mod.color }}>
                          {mod.icon}
                        </Avatar>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800, lineHeight: 1.25 }}>
                          {mod.label}
                        </Typography>
                      </Stack>
                    </CardActionArea>
                  </Card>
                </Grid>
              ))}
            </Grid>
          )}
        </Box>
      )}

      {/* Quick link to All Projects if engineer has multiple */}
      {projects.length > 1 && (
        <Button
          component={Link}
          to="/emg/projects"
          fullWidth
          variant="text"
          startIcon={<IconBuilding size={17} />}
          sx={{ mt: 2, minHeight: 42, borderRadius: 2.5, fontWeight: 700 }}
        >
          عرض جميع المشروعات المسندة ({projects.length})
        </Button>
      )}
    </Box>
  );
}
