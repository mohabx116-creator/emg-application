import { useState } from 'react';
import { Alert, Button, IconButton, Stack } from '@mui/material';
import { IconX } from '@tabler/icons-react';
import { Link, useLocation } from 'react-router-dom';
import { useTodayAttendanceCache } from 'hooks/useEmgData';
import { getLocalIsoDate } from 'utils/emgFormatting';
import useAuth from 'hooks/useAuth';
import { hasRole } from 'Modules/EMG/roleAccess';

export default function AttendancePrompt() {
  const { pathname } = useLocation();
  const { user } = useAuth();
  const { data: attendance, isLoading } = useTodayAttendanceCache(true);
  const dismissKey = `emg-attendance-prompt-dismissed:${getLocalIsoDate()}`;
  const [dismissed, setDismissed] = useState(() => {
    try {
      return window.sessionStorage.getItem(dismissKey) === '1';
    } catch {
      return false;
    }
  });

  const isRelevantPage =
    pathname === '/emg' ||
    pathname === '/emg/dashboard' ||
    pathname === '/emg/projects';

  if (isLoading || attendance !== null || dismissed || !isRelevantPage || hasRole(user, 'admin') || hasRole(user, 'director')) {
    return null;
  }

  const handleDismiss = () => {
    setDismissed(true);
    try {
      window.sessionStorage.setItem(dismissKey, '1');
    } catch {
      // Ignore storage errors
    }
  };

  return (
    <Alert
      severity="info"
      sx={{ mb: 2, borderRadius: 2 }}
      action={
        <Stack direction="row" spacing={0.5} alignItems="center">
          <Button component={Link} to="/emg/attendance" color="inherit" size="small" sx={{ fontWeight: 700, minHeight: 36 }}>
            تسجيل الحضور
          </Button>
          <IconButton size="small" color="inherit" aria-label="إخفاء التذكير" onClick={handleDismiss}>
            <IconX size={16} />
          </IconButton>
        </Stack>
      }
    >
      <Stack direction="row" alignItems="center">
        لم يتم تسجيل حضورك اليوم بعد.
      </Stack>
    </Alert>
  );
}
