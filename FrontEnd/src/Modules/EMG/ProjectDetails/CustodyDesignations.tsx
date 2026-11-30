import { useEffect, useState } from 'react';
import { Alert, Button, Stack, Typography } from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import axios from 'utils/axios';

type Member = { userId: number; displayName: string; isCustodian: boolean };

export default function CustodyDesignations({ projectId }: { projectId: number }) {
  const [members, setMembers] = useState<Member[]>([]);
  const [open, setOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  useEffect(() => {
    if (!open) return;
    const controller = new AbortController();
    setBusy(true);
    setError('');
    axios.get<Member[]>(`/api/users/projects/${projectId}/custodians`, { signal: controller.signal })
      .then(({ data }) => { if (!controller.signal.aborted) setMembers(data); })
      .catch(() => { if (!controller.signal.aborted) setError('تعذر تحميل قائمة أعضاء المشروع.'); })
      .finally(() => { if (!controller.signal.aborted) setBusy(false); });
    return () => controller.abort();
  }, [open, projectId]);

  async function update(member: Member) {
    setBusy(true);
    setError('');
    try {
      await axios.put(`/api/users/${member.userId}/projects/${projectId}/custodian`, JSON.stringify(!member.isCustodian),
        { headers: { 'Content-Type': 'application/json' } });
      setMembers(current => current.map(m => m.userId === member.userId ? { ...m, isCustodian: !m.isCustodian } : m));
    } catch {
      setError('تعذر تغيير التعيين. تحقق من الصلاحية والعهدة المسجلة للمستخدم.');
    } finally { setBusy(false); }
  }

  return <MainCard sx={{ my: 2 }}>
    <Button aria-expanded={open} disabled={busy} onClick={() => setOpen(!open)}>إدارة أمناء عهدة المشروع</Button>
    {open && <Stack spacing={1}>
      {error && <Alert severity="error">{error}</Alert>}
      {!busy && !error && members.length === 0 && <Typography>لا يوجد أعضاء نشطون مسندون للمشروع.</Typography>}
      {members.map(m => <Stack key={m.userId} direction="row" justifyContent="space-between" alignItems="center">
        <Typography>{m.displayName} (#{m.userId})</Typography>
        <Button disabled={busy} onClick={() => void update(m)}>{m.isCustodian ? 'إلغاء تعيين أمين العهدة' : 'تعيين أمين عهدة'}</Button>
      </Stack>)}
    </Stack>}
  </MainCard>;
}
