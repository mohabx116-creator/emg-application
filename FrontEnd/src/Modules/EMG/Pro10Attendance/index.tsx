import { useMemo, useState } from 'react';
import {
  Alert, Avatar, Box, Button, Card, CardContent, Chip, CircularProgress, Divider,
  Grid, InputAdornment, Stack, TextField, Typography
} from '@mui/material';
import {
  IconCalendar, IconClock, IconCurrentLocation, IconMapPin, IconMapPinCheck,
  IconSearch, IconUsers, IconLogout, IconLogin, IconRefresh
} from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import useAuth from 'hooks/useAuth';
import { hasRole } from '../roleAccess';

type AttendanceStatus = 'present' | 'checked-out' | 'missing';
type EngineerRow = { id: number; name: string; initials: string; checkIn: string | null; checkOut: string | null; status: AttendanceStatus; location: string };

const previewRows: EngineerRow[] = [
  { id: 1, name: 'أحمد محمد', initials: 'أم', checkIn: '08:12', checkOut: null, status: 'present', location: 'مدينة نصر، القاهرة' },
  { id: 2, name: 'محمد علي', initials: 'مع', checkIn: '08:27', checkOut: null, status: 'present', location: 'التجمع الخامس، القاهرة' },
  { id: 3, name: 'عمر خالد', initials: 'عخ', checkIn: '07:58', checkOut: '16:05', status: 'checked-out', location: 'العبور، القليوبية' },
  { id: 4, name: 'محمود حسن', initials: 'مح', checkIn: null, checkOut: null, status: 'missing', location: 'لم يسجل موقعًا' }
];

const statusLabel: Record<AttendanceStatus, string> = { present: 'حاضر', 'checked-out': 'انصرف', missing: 'لم يسجل' };
const statusColor: Record<AttendanceStatus, 'success' | 'info' | 'warning'> = { present: 'success', 'checked-out': 'info', missing: 'warning' };

export default function Pro10Attendance() {
  const { user } = useAuth();
  const isManagement = hasRole(user, 'admin') || hasRole(user, 'director');
  const [checkIn, setCheckIn] = useState<{ time: string; latitude: number; longitude: number; accuracy: number } | null>(null);
  const [checkOut, setCheckOut] = useState<{ time: string; latitude: number; longitude: number; accuracy: number } | null>(null);
  const [locating, setLocating] = useState<'in' | 'out' | null>(null);
  const [error, setError] = useState('');
  const [query, setQuery] = useState('');
  const [filter, setFilter] = useState<'all' | AttendanceStatus>('all');

  const rows = useMemo(() => previewRows.filter((row) =>
    (filter === 'all' || row.status === filter) && row.name.includes(query.trim())
  ), [filter, query]);

  const captureLocation = (kind: 'in' | 'out') => {
    setError('');
    if (!navigator.geolocation) { setError('المتصفح لا يدعم تحديد الموقع.'); return; }
    setLocating(kind);
    navigator.geolocation.getCurrentPosition(
      (position) => {
        const captured = {
          time: new Date().toLocaleTimeString('ar-EG-u-nu-latn', { hour: '2-digit', minute: '2-digit' }),
          latitude: position.coords.latitude,
          longitude: position.coords.longitude,
          accuracy: position.coords.accuracy
        };
        if (kind === 'in') setCheckIn(captured); else setCheckOut(captured);
        setLocating(null);
      },
      (geoError) => {
        setError(geoError.code === 1 ? 'يرجى السماح بالوصول إلى موقعك لتسجيل الحضور.' : 'تعذر تحديد موقعك. تحقق من GPS وحاول مرة أخرى.');
        setLocating(null);
      },
      { enableHighAccuracy: true, timeout: 15000, maximumAge: 0 }
    );
  };

  if (isManagement) {
    const present = previewRows.filter((row) => row.status === 'present').length;
    const checkedOut = previewRows.filter((row) => row.status === 'checked-out').length;
    const missing = previewRows.filter((row) => row.status === 'missing').length;
    return (
      <Stack spacing={2.5} sx={{ pb: 3 }}>
        <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'stretch', sm: 'center' }} spacing={1}>
          <Box>
            <Typography variant="h3" fontWeight={800}>متابعة حضور المهندسين</Typography>
            <Typography color="text.secondary" variant="body2">نظرة يومية على تسجيل الحضور والانصراف والمواقع</Typography>
          </Box>
          <Chip icon={<IconCalendar size={16} />} label={new Date().toLocaleDateString('ar-EG')} variant="outlined" />
        </Stack>
        <Alert severity="info">هذه معاينة تصميم ببيانات توضيحية فقط. لن تظهر كبيانات حضور فعلية قبل ربط واجهات PRO-10.</Alert>
        <Grid container spacing={1.5}>
          {[
            { label: 'إجمالي المهندسين', value: previewRows.length, icon: <IconUsers />, color: 'primary.main' },
            { label: 'حضروا', value: present, icon: <IconMapPinCheck />, color: 'success.main' },
            { label: 'لم يسجلوا', value: missing, icon: <IconClock />, color: 'warning.main' },
            { label: 'انصرفوا', value: checkedOut, icon: <IconLogout />, color: 'info.main' }
          ].map((item) => (
            <Grid key={item.label} size={{ xs: 6, sm: 3 }}>
              <Card variant="outlined" sx={{ height: '100%', borderRadius: 3 }}>
                <CardContent sx={{ p: 2, '&:last-child': { pb: 2 } }}>
                  <Stack direction="row" alignItems="center" justifyContent="space-between">
                    <Box sx={{ color: item.color }}>{item.icon}</Box>
                    <Typography variant="h3" fontWeight={800}>{item.value}</Typography>
                  </Stack>
                  <Typography variant="body2" color="text.secondary" sx={{ mt: 1 }}>{item.label}</Typography>
                </CardContent>
              </Card>
            </Grid>
          ))}
        </Grid>
        <MainCard content={false} title="حركة المهندسين اليوم" secondary={<IconRefresh size={18} />}>
          <Box sx={{ p: 2 }}>
            <TextField fullWidth size="small" placeholder="ابحث باسم المهندس" value={query} onChange={(event) => setQuery(event.target.value)} InputProps={{ startAdornment: <InputAdornment position="start"><IconSearch size={18} /></InputAdornment> }} />
            <Stack direction="row" spacing={1} sx={{ mt: 1.5, overflowX: 'auto', pb: 0.5 }}>
              {([{ id: 'all', label: 'الكل' }, { id: 'present', label: 'حاضر' }, { id: 'missing', label: 'لم يسجل' }, { id: 'checked-out', label: 'انصرف' }] as const).map((item) => (
                <Chip key={item.id} label={item.label} clickable color={filter === item.id ? 'primary' : 'default'} variant={filter === item.id ? 'filled' : 'outlined'} onClick={() => setFilter(item.id)} />
              ))}
            </Stack>
            <Stack divider={<Divider flexItem />} sx={{ mt: 1 }}>
              {rows.map((row) => (
                <Stack key={row.id} direction="row" alignItems="center" spacing={1.5} sx={{ py: 1.5, minWidth: 0 }}>
                  <Avatar sx={{ bgcolor: 'primary.light', color: 'primary.dark', fontWeight: 700 }}>{row.initials}</Avatar>
                  <Box sx={{ flex: 1, minWidth: 0 }}>
                    <Typography fontWeight={700} noWrap>{row.name}</Typography>
                    <Stack direction="row" alignItems="center" spacing={0.5}>
                      <IconMapPin size={14} />
                      <Typography variant="caption" color="text.secondary" noWrap>{row.location}</Typography>
                    </Stack>
                    <Typography variant="caption" color="text.secondary">الحضور: {row.checkIn || '—'} · الانصراف: {row.checkOut || '—'}</Typography>
                  </Box>
                  <Chip size="small" color={statusColor[row.status]} label={statusLabel[row.status]} />
                </Stack>
              ))}
              {rows.length === 0 && <Typography color="text.secondary" textAlign="center" sx={{ py: 4 }}>لا توجد نتائج مطابقة.</Typography>}
            </Stack>
          </Box>
        </MainCard>
      </Stack>
    );
  }

  return (
    <Stack spacing={2.5} sx={{ pb: 3, maxWidth: 720, mx: 'auto' }}>
      <Box sx={{ pt: { xs: 1, sm: 2 } }}>
        <Typography variant="overline" color="primary" fontWeight={800} letterSpacing={1}>EMG · ATTENDANCE</Typography>
        <Typography variant="h3" fontWeight={800}>صباح الخير 👋</Typography>
        <Typography color="text.secondary">سجّل حضورك وانصرافك اليومي في خطوات بسيطة.</Typography>
      </Box>
      <Card sx={{ borderRadius: 4, color: 'primary.contrastText', background: (theme) => `linear-gradient(125deg, ${theme.palette.primary.dark}, ${theme.palette.primary.main})`, overflow: 'hidden' }}>
        <CardContent sx={{ p: { xs: 2.5, sm: 3 } }}>
          <Typography variant="body2" sx={{ opacity: 0.8 }}>{new Date().toLocaleDateString('ar-EG', { weekday: 'long', day: 'numeric', month: 'long' })}</Typography>
          <Typography variant="h2" fontWeight={800} sx={{ mt: 1 }}>{new Date().toLocaleTimeString('ar-EG-u-nu-latn', { hour: '2-digit', minute: '2-digit' })}</Typography>
          <Typography variant="body2" sx={{ opacity: 0.8, mt: 0.5 }}>التوقيت المحلي لجهازك</Typography>
        </CardContent>
      </Card>
      {error && <Alert severity="warning" onClose={() => setError('')}>{error}</Alert>}
      <MainCard content={false}>
        <Box sx={{ p: { xs: 2.5, sm: 3 } }}>
          <Stack direction="row" alignItems="center" spacing={1}>
            <Avatar sx={{ bgcolor: checkOut ? 'info.lighter' : checkIn ? 'success.lighter' : 'primary.lighter', color: 'primary.main' }}>
              {checkOut ? <IconLogout /> : checkIn ? <IconMapPinCheck /> : <IconCurrentLocation />}
            </Avatar>
            <Box sx={{ flex: 1 }}>
              <Typography fontWeight={800}>{checkOut ? 'اكتمل يوم العمل' : checkIn ? 'تم تسجيل حضورك' : 'جاهز لتسجيل الحضور؟'}</Typography>
              <Typography variant="caption" color="text.secondary">{checkOut ? 'تم حفظ وقت وموقع الانصراف.' : checkIn ? 'يمكنك تسجيل الانصراف عند انتهاء يومك.' : 'سيتم طلب موقعك عند الضغط فقط.'}</Typography>
            </Box>
            <Chip size="small" color={checkOut ? 'info' : checkIn ? 'success' : 'warning'} label={checkOut ? 'مكتمل' : checkIn ? 'حاضر' : 'غير مسجل'} />
          </Stack>
          <Divider sx={{ my: 2 }} />
          {!checkIn ? (
            <Button fullWidth size="large" variant="contained" disabled={Boolean(locating)} startIcon={locating === 'in' ? <CircularProgress size={18} color="inherit" /> : <IconLogin />} onClick={() => captureLocation('in')} sx={{ py: 1.5, borderRadius: 2.5, fontWeight: 800 }}>
              {locating === 'in' ? 'جارٍ تحديد الموقع…' : 'تسجيل الحضور'}
            </Button>
          ) : !checkOut ? (
            <Button fullWidth size="large" variant="contained" color="success" disabled={Boolean(locating)} startIcon={locating === 'out' ? <CircularProgress size={18} color="inherit" /> : <IconLogout />} onClick={() => captureLocation('out')} sx={{ py: 1.5, borderRadius: 2.5, fontWeight: 800 }}>
              {locating === 'out' ? 'جارٍ تحديد الموقع…' : 'تسجيل الانصراف'}
            </Button>
          ) : <Alert severity="success">تم تسجيل الحضور والانصراف لهذا اليوم.</Alert>}
          {(checkIn || checkOut) && (
            <Stack spacing={1.25} sx={{ mt: 2 }}>
              {checkIn && <LocationSummary title="الحضور" data={checkIn} />}
              {checkOut && <LocationSummary title="الانصراف" data={checkOut} />}
            </Stack>
          )}
          <Typography variant="caption" color="text.secondary" display="block" sx={{ mt: 2 }}>يتم التقاط الموقع عند طلب التسجيل فقط، ولا يوجد تتبع مستمر.</Typography>
        </Box>
      </MainCard>
      <Alert severity="info">نسخة واجهة أولية: الموقع يُلتقط محليًا للمعاينة فقط، ولا يُحفظ كسجل رسمي قبل ربط API.</Alert>
    </Stack>
  );
}

function LocationSummary({ title, data }: { title: string; data: { time: string; latitude: number; longitude: number; accuracy: number } }) {
  return (
    <Stack direction="row" alignItems="center" spacing={1}>
      <IconMapPin size={18} />
      <Box sx={{ flex: 1 }}>
        <Typography variant="body2" fontWeight={700}>{title} · {data.time}</Typography>
        <Typography variant="caption" color="text.secondary" dir="ltr">{data.latitude.toFixed(5)}, {data.longitude.toFixed(5)} · دقة ±{Math.round(data.accuracy)}م</Typography>
      </Box>
    </Stack>
  );
}
