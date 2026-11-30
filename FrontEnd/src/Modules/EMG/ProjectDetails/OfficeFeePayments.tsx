import { useEffect, useState } from 'react';
import { Alert, Button, MenuItem, Stack, TextField, Typography } from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import axios from 'utils/axios';
import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';

type Fee = { id: number; amount: number; currency: string; paymentDate: string; fundingSource: string; reference: string; notes?: string; status: string };
const empty = () => ({ amount: '', currency: 'EGP', paymentDate: new Date().toLocaleDateString('en-CA'), fundingSource: 'مكتب', reference: '', notes: '' });

export default function OfficeFeePayments({ projectId, arabic, onChange }: { projectId: number; arabic: boolean; onChange: () => void }) {
  const { user } = useAuth();
  const label = (ar: string, en: string) => arabic ? ar : en;
  const path = `/api/final-accounts/projects/${projectId}/office-fee-payments`;
  const [open, setOpen] = useState(false);
  const [rows, setRows] = useState<Fee[]>([]);
  const [editing, setEditing] = useState<number | null>(null);
  const [form, setForm] = useState(empty);
  const [error, setError] = useState(false);
  const [busy, setBusy] = useState(false);
  const [revision, refresh] = useState(0);
  useEffect(() => {
    if (!open) return;
    const abort = new AbortController();
    axios.get<Fee[]>(path, { signal: abort.signal }).then(r => setRows(r.data)).catch(() => { if (!abort.signal.aborted) setError(true); });
    return () => abort.abort();
  }, [open, path, revision]);
  const reset = () => { setEditing(null); setForm(empty()); };
  async function mutate(operation: () => Promise<unknown>) {
    setBusy(true); setError(false);
    try { await operation(); reset(); refresh(v => v + 1); onChange(); }
    catch { setError(true); } finally { setBusy(false); }
  }
  return <MainCard sx={{ my: 2 }}>
    <Button aria-expanded={open} onClick={() => setOpen(!open)}>{label('سداد أتعاب المكتب', 'Office fee payments')}</Button>
    {open && <Stack spacing={2}>
      {error && <Alert severity="error">{label('تعذرت العملية. تحقق من المرجع والصلاحية.', 'Request failed. Check the reference and permission.')}</Alert>}
      {(editing !== null || hasPermission(user, 'final-accounts.office-fees.pay')) && <Stack component="form" spacing={1} onSubmit={event => {
        event.preventDefault();
        const payload = { ...form, amount: Number(form.amount) };
        void mutate(() => editing === null ? axios.post(path, payload) : axios.put(path + '/' + editing, payload));
      }}>
        <TextField required type="number" label={label('المبلغ', 'Amount')} inputProps={{ min: 0.01, step: 0.01 }} value={form.amount} onChange={e => setForm({ ...form, amount: e.target.value })}/>
        <TextField select disabled={editing !== null} label={label('العملة', 'Currency')} value={form.currency} onChange={e => setForm({ ...form, currency: e.target.value })}>{['EGP','USD','EUR'].map(c => <MenuItem key={c} value={c}>{c}</MenuItem>)}</TextField>
        <TextField select label={label('مصدر الدفع', 'Payment source')} value={form.fundingSource} onChange={e => setForm({ ...form, fundingSource: e.target.value })}>
          <MenuItem value="مكتب">{label('عهدة المكتب', 'Office custody')}</MenuItem><MenuItem value="مالك مباشر">{label('مالك مباشر', 'Direct owner')}</MenuItem>
        </TextField>
        <TextField required type="date" label={label('تاريخ السداد', 'Payment date')} InputLabelProps={{ shrink: true }} value={form.paymentDate} onChange={e => setForm({ ...form, paymentDate: e.target.value })}/>
        <TextField required label={label('مرجع السداد', 'Payment reference')} value={form.reference} inputProps={{ maxLength: 150 }} onChange={e => setForm({ ...form, reference: e.target.value })}/>
        <Button disabled={busy} variant="contained" type="submit">{label('حفظ السداد', 'Save payment')}</Button>
        {editing !== null && <Button onClick={reset}>{label('تراجع', 'Discard edit')}</Button>}
      </Stack>}
      {rows.map(row => <Stack key={row.id} direction={{ xs: 'column', sm: 'row' }} spacing={1}>
        <Typography>{row.reference} · {row.amount} {row.currency} · {row.paymentDate.slice(0,10)} · {row.fundingSource} · {row.status}</Typography>
        {row.status !== 'ملغى' && hasPermission(user, 'transactions.correct') && <Button disabled={busy} onClick={() => {
          setEditing(row.id); setForm({ amount: String(row.amount), currency: row.currency, paymentDate: row.paymentDate.slice(0,10), fundingSource: row.fundingSource, reference: row.reference, notes: row.notes ?? '' });
        }}>{label('تصحيح', 'Correct')}</Button>}
        {row.status !== 'ملغى' && hasPermission(user, 'transactions.cancel') && <Button disabled={busy} color="error" onClick={() => {
          if (window.confirm(label('إلغاء هذه الدفعة؟', 'Cancel this payment?'))) void mutate(() => axios.delete(path + '/' + row.id));
        }}>{label('إلغاء السداد', 'Cancel payment')}</Button>}
      </Stack>)}
    </Stack>}
  </MainCard>;
}
