import { useEffect, useState } from 'react';
import { Alert, Button, MenuItem, Stack, TextField, Typography } from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import axios from 'utils/axios';
import { executeEmgWorkflow } from 'api/emg';
import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';

type Transfer = { id: number; fromCustodianId: number | null; toCustodianId: number | null; reference: string; amount: number; currency: string; status: string; createdByUserId: number };
export default function CustodyTransfers({ projectId, arabic, changed }: { projectId: number; arabic: boolean; changed: () => void }) {
  const { user } = useAuth();
  const t = (ar: string, en: string) => arabic ? ar : en;
  const path = `/api/projects/${projectId}/custody/transfers`;
  const [open, show] = useState(false);
  const [members, setMembers] = useState<{id: number; displayName: string}[]>([]);
  const [rows, setRows] = useState<Transfer[]>([]);
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [currency, setCurrency] = useState('EGP');
  const [revision, refresh] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState(false);
  const grant = (action: string, unit = currency) => hasPermission(user, 'custody.' + action + (unit === 'EGP' ? '' : '.' + unit.toLowerCase()));
  const actor = Number(user?.id);
  useEffect(() => {
    if (!open) return;
    let active = true;
    Promise.all([axios.get<Transfer[]>(path), axios.get<typeof members>(path + '/custodians')]).then(([history, eligible]) => {
      if (active) { setRows(history.data); setMembers(eligible.data); }
    }).catch(() => { if (active) setError(true); });
    return () => { active = false; };
  }, [path, projectId, open, revision]);
  async function save(action: () => Promise<unknown>) {
    setBusy(true); setError(false);
    try { await action(); refresh(v => v + 1); changed(); } catch { setError(true); } finally { setBusy(false); }
  }
  const office = t('المكتب', 'Office');
  const party = (id: number | null) => id === null ? office : members.find(m => m.id === id)?.displayName ?? '#' + id;
  const selectParty = (sending: boolean) => <TextField select label={sending ? t('من عهدة', 'From custody') : t('إلى عهدة', 'To custody')} value={sending ? from : to} onChange={e => (sending ? setFrom : setTo)(e.target.value)}>
    <MenuItem value="">{office}</MenuItem>
    {members.map(m => <MenuItem value={String(m.id)} key={m.id}>{m.displayName}</MenuItem>)}
  </TextField>;
  return <MainCard sx={{ my: 2 }}><Button aria-expanded={open} onClick={() => show(!open)}>{t('تحويلات العهدة', 'Custody transfers')}</Button>
    {open && <Stack spacing={2}>
      {error && <Alert severity="error">{t('تعذرت العملية. راجع الصلاحية والمرجع والرصيد.', 'Check permission, reference and balance.')}</Alert>}
      <Stack component="form" spacing={1} onSubmit={event => {
        event.preventDefault();
        const data = new FormData(event.currentTarget as HTMLFormElement);
        void save(() => axios.post(path, { fromCustodianId: from ? Number(from) : null, toCustodianId: to ? Number(to) : null, amount: Number(data.get('amount')), currency, transferDate: data.get('date'), reference: data.get('ref'), shortfallEvidence: data.get('evidence') || null }));
      }}>
        {selectParty(true)}{selectParty(false)}
        <TextField select label={t('العملة', 'Currency')} value={currency} onChange={e => setCurrency(e.target.value)}>{['EGP','USD','EUR'].map(c => <MenuItem key={c} value={c}>{c}</MenuItem>)}</TextField>
        <TextField required type="number" name="amount" inputProps={{min:0.01,step:0.01}} label={t('مبلغ التحويل','Transfer amount')}/>
        <TextField required type="date" name="date" InputLabelProps={{shrink:true}} label={t('تاريخ التحويل','Transfer date')}/>
        <TextField required name="ref" label={t('مرجع التحويل','Transfer reference')} inputProps={{maxLength:150}}/>
        <TextField name="evidence" label={t('مستند تمويل العجز','Shortfall evidence')} inputProps={{maxLength:2000}}/>
        <Button type="submit" variant="contained" disabled={busy || from === to || !(grant('transfer-project') || grant('transfer-own') && Number(from) === actor)}>{t('ترحيل التحويل مباشرة','Post transfer directly')}</Button>
      </Stack>
      {rows.map(row => <Stack key={row.id} spacing={1}>
        <Typography>{row.reference} · {party(row.fromCustodianId)} → {party(row.toCustodianId)} · {row.amount} {row.currency} · {row.status}</Typography>
        {[['approve','اعتماد','Approve'],['reject','رفض','Reject'],['cancel','إلغاء','Cancel']].filter(([code]) => grant(code,row.currency) && (row.status === 'للمراجعة' || code === 'cancel' && row.status === 'معتمد') && (code !== 'approve' || row.createdByUserId !== actor)).map(([code,action,en]) =>
          <Button key={code} disabled={busy} onClick={() => void save(() => executeEmgWorkflow('custody-transfer',row.id,action,row.reference))}>{t(action,en)}</Button>)}
      </Stack>)}
    </Stack>}
  </MainCard>;
}
