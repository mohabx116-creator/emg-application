import { useEffect, useState } from 'react';
import { Alert, Button, Dialog, DialogActions, DialogContent, DialogTitle, MenuItem, Stack, TextField, Typography } from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import axios from 'utils/axios';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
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
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);
  const [cancelTarget, setCancelTarget] = useState<Fee | null>(null);
  const [cancelReason, setCancelReason] = useState('');
  const [revision, refresh] = useState(0);
  useEffect(() => {
    if (!open) return;
    const abort = new AbortController();
    axios.get<Fee[]>(path, { signal: abort.signal }).then(r => setRows(r.data)).catch((err: any) => { if (!abort.signal.aborted) setError(err?.response?.data?.message || label('تعذر تحميل سدادات أتعاب المكتب.', 'Failed to load office fee payments.')); });
    return () => abort.abort();
  }, [open, path, revision]);
  const reset = () => { setEditing(null); setForm(empty()); };
  async function mutate(operation: () => Promise<unknown>): Promise<boolean> {
    setBusy(true); setError('');
    try { await operation(); reset(); refresh(v => v + 1); await invalidateEmgFinancialCaches().catch(() => undefined); onChange(); return true; }
    catch (err: any) { setError(err?.response?.data?.message || err?.message || label('تعذرت العملية. تحقق من المرجع والصلاحية.', 'Request failed. Check the reference and permission.')); return false; } finally { setBusy(false); }
  }
  return <MainCard sx={{ my: 2 }}>
    <Button aria-expanded={open} onClick={() => setOpen(!open)}>{label('سداد أتعاب المكتب', 'Office fee payments')}</Button>
    {open && <Stack spacing={2}>
      {error && <Alert severity="error">{error}</Alert>}
      {(editing !== null || hasPermission(user, 'final-accounts.office-fees.pay')) && <Stack component="form" spacing={1} onSubmit={event => {
        event.preventDefault();
        const payload = { ...form, amount: Number(form.amount) };
        void mutate(() => editing === null ? axios.post(path, payload) : axios.put(path + '/' + editing, payload));
      }}>
        <TextField required type="number" label={label('المبلغ', 'Amount')} inputProps={{ min: 0.01, step: 0.01 }} value={form.amount} onChange={e => setForm({ ...form, amount: e.target.value })}/>
        <TextField select disabled={editing !== null} label={label('العملة', 'Currency')} value={form.currency} onChange={e => setForm({ ...form, currency: e.target.value })}>{['EGP','USD','EUR'].map(c => <MenuItem key={c} value={c}>{c}</MenuItem>)}</TextField>
        <TextField select label={label('مصدر الدفع', 'Payment source')} value={form.fundingSource} onChange={e => setForm({ ...form, fundingSource: e.target.value })}>
          <MenuItem value="مكتب">{label('من دفعات المشروع', 'From project funding')}</MenuItem><MenuItem value="مالك مباشر">{label('دفع المالك مباشرة', 'Direct owner payment')}</MenuItem>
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
        {row.status !== 'ملغى' && hasPermission(user, 'transactions.cancel') && <Button disabled={busy} color="error" onClick={() => { setCancelTarget(row); setCancelReason(''); }}>
          {label('إلغاء السداد', 'Cancel payment')}
        </Button>}
      </Stack>)}
    </Stack>}
    <Dialog open={cancelTarget !== null} onClose={() => !busy && setCancelTarget(null)} fullWidth maxWidth="sm">
      <DialogTitle>{label('إلغاء سداد رسوم المكتب', 'Cancel office fee payment')}</DialogTitle>
      <DialogContent>
        <Typography sx={{ mb: 2 }}>{label('سيتم الاحتفاظ بالسجل وإلغاء أثره المالي. اذكر السبب.', 'The record will be retained and its financial effect cancelled. Provide a reason.')}</Typography>
        <TextField autoFocus required fullWidth multiline minRows={2} label={label('سبب الإلغاء', 'Cancellation reason')} value={cancelReason} onChange={event => setCancelReason(event.target.value)} />
      </DialogContent>
      <DialogActions>
        <Button disabled={busy} onClick={() => setCancelTarget(null)}>{label('تراجع', 'Back')}</Button>
        <Button disabled={busy || cancelReason.trim().length === 0} color="error" variant="contained" onClick={() => {
          if (!cancelTarget) return;
          const target = cancelTarget;
          const reason = cancelReason.trim();
          void mutate(() => axios.delete(path + '/' + target.id, { data: { reason } })).then(ok => { if (ok) setCancelTarget(null); });
        }}>{label('تأكيد الإلغاء', 'Confirm cancellation')}</Button>
      </DialogActions>
    </Dialog>
  </MainCard>;
}
