import { useEffect, useState } from 'react';
import { MenuItem, TextField } from '@mui/material';
import axios from 'utils/axios';

export default function PayingCustodian({ projectId, value, change }: { projectId: number; value: number | null; change: (id: number | null) => void }) {
  const [members, setMembers] = useState<{ id: number; displayName: string }[]>([]);
  const [error, setError] = useState(false);
  useEffect(() => {
    const ctrl = new AbortController();
    change(null); setMembers([]); setError(false);
    if (projectId) axios.get<typeof members>(`/api/projects/${projectId}/custody/transfers/paying-custodians`, { signal: ctrl.signal })
      .then(r => setMembers(r.data)).catch(() => { if (!ctrl.signal.aborted) setError(true); });
    return () => ctrl.abort();
  }, [projectId, change]);
  return <TextField select required fullWidth label="أمين العهدة الدافع" value={value ?? ''} error={error} helperText={error ? 'تعذر تحميل أمناء العهدة' : undefined}
    onChange={e => change(Number(e.target.value))}>{members.map(m => <MenuItem value={m.id} key={m.id}>{m.displayName}</MenuItem>)}</TextField>;
}
