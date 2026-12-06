import { FormEvent, useEffect, useState } from 'react';
import {
  Alert,
  Button,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
  MenuItem,
  Stack,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import axios from 'utils/axios';
import { cancelEmgTransaction, correctEmgTransaction, executeEmgWorkflow, previewEmgTransaction } from 'api/emg';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';
import { getLocalIsoDate } from 'utils/emgFormatting';

type Transfer = {
  id: number;
  fromCustodianId: number | null;
  toCustodianId: number | null;
  reference: string;
  amount: number;
  currency: string;
  transferDate?: string;
  shortfallEvidence?: string | null;
  status: string;
  createdByUserId: number;
};

function extractError(err: any, fallback: string): string {
  const checks = err?.response?.data?.checks;
  if (Array.isArray(checks) && checks.length > 0) return checks.join(' — ');
  return err?.response?.data?.message || err?.message || fallback;
}

export default function CustodyTransfers({ projectId, arabic, changed }: { projectId: number; arabic: boolean; changed: () => void }) {
  const { user } = useAuth();
  const theme = useTheme();
  const downSM = useMediaQuery(theme.breakpoints.down('sm'));
  const t = (ar: string, en: string) => (arabic ? ar : en);
  const path = `/api/projects/${projectId}/custody/transfers`;

  const [open, show] = useState(false);
  const [members, setMembers] = useState<{ id: number; displayName: string }[]>([]);
  const [rows, setRows] = useState<Transfer[]>([]);
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [currency, setCurrency] = useState('EGP');
  const [amount, setAmount] = useState('');
  const [transferDate, setTransferDate] = useState(getLocalIsoDate());
  const [reference, setReference] = useState('');
  const [evidence, setEvidence] = useState('');
  const [returnHint, setReturnHint] = useState('');
  const [revision, refresh] = useState(0);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState('');
  const [feedback, setFeedback] = useState('');

  // Correction dialog state
  const [correctTarget, setCorrectTarget] = useState<Transfer | null>(null);
  const [correctForm, setCorrectForm] = useState({ amount: '', transferDate: '', reference: '', shortfallEvidence: '', reason: '' });

  // Cancellation dialog state
  const [cancelTarget, setCancelTarget] = useState<Transfer | null>(null);
  const [cancelReason, setCancelReason] = useState('');

  const grant = (action: string, unit = currency) => hasPermission(user, 'custody.' + action + (unit === 'EGP' ? '' : '.' + unit.toLowerCase()));
  const canCorrect = hasPermission(user, 'transactions.correct');
  const canCancel = hasPermission(user, 'transactions.cancel');
  const actor = Number(user?.id);

  useEffect(() => {
    if (!open) return;
    let active = true;
    Promise.all([axios.get<Transfer[]>(path), axios.get<typeof members>(path + '/custodians')])
      .then(([history, eligible]) => {
        if (active) {
          setRows(history.data);
          setMembers(eligible.data);
        }
      })
      .catch((err) => {
        if (active) setError(extractError(err, t('تعذر تحميل تحويلات العهدة.', 'Failed to load custody transfers.')));
      });
    return () => {
      active = false;
    };
  }, [path, projectId, open, revision]);

  async function save(action: () => Promise<unknown>, successMsg: string): Promise<boolean> {
    setBusy(true);
    setError('');
    setFeedback('');
    try {
      await action();
      setFeedback(successMsg);
      refresh((v) => v + 1);
      await invalidateEmgFinancialCaches().catch(() => undefined);
      changed();
      return true;
    } catch (err: any) {
      setError(extractError(err, t('تعذرت العملية. راجع الصلاحية والمرجع والرصيد.', 'Check permission, reference and balance.')));
      return false;
    } finally {
      setBusy(false);
    }
  }

  const office = t('المكتب', 'Office');
  const party = (id: number | null) => (id === null ? office : members.find((m) => m.id === id)?.displayName ?? '#' + id);

  const selectParty = (sending: boolean) => (
    <TextField
      select
      label={sending ? t('من عهدة', 'From custody') : t('إلى عهدة', 'To custody')}
      value={sending ? from : to}
      onChange={(e) => (sending ? setFrom : setTo)(e.target.value)}
    >
      <MenuItem value="">{office}</MenuItem>
      {members.map((m) => (
        <MenuItem value={String(m.id)} key={m.id}>
          {m.displayName}
        </MenuItem>
      ))}
    </TextField>
  );

  const startReverseReturn = (row: Transfer) => {
    setFrom(row.toCustodianId === null ? '' : String(row.toCustodianId));
    setTo(row.fromCustodianId === null ? '' : String(row.fromCustodianId));
    setCurrency(row.currency);
    setAmount(String(row.amount));
    setTransferDate(getLocalIsoDate());
    setReference(`إرجاع-${row.reference}`.slice(0, 150));
    setEvidence('');
    setReturnHint(
      t(
        `تم تجهيز تحويل إرجاع عهدة في الاتجاه العكسي (${party(row.toCustodianId)} ← ${party(row.fromCustodianId)}) دون حذف التحويل الأصلي. راجع المبلغ والمرجع ثم اضغط ترحيل.`,
        `Prepared reverse-direction custody return (${party(row.toCustodianId)} -> ${party(row.fromCustodianId)}) without deleting the original transfer.`
      )
    );
    setError('');
    setFeedback('');
  };

  const openCorrect = (row: Transfer) => {
    setCorrectTarget(row);
    setCorrectForm({
      amount: String(row.amount),
      transferDate: row.transferDate ? row.transferDate.slice(0, 10) : getLocalIsoDate(),
      reference: row.reference,
      shortfallEvidence: row.shortfallEvidence ?? '',
      reason: ''
    });
    setError('');
  };

  const submitCorrect = async (event: FormEvent) => {
    event.preventDefault();
    if (!correctTarget || !correctForm.reason.trim() || busy) return;
    const values = {
      Amount: Number(correctForm.amount),
      TransferDate: correctForm.transferDate,
      Reference: correctForm.reference.trim(),
      ShortfallEvidence: correctForm.shortfallEvidence.trim() || null
    };
    const ok = await save(async () => {
      const preview = await previewEmgTransaction('custody-transfer', correctTarget.id, values);
      if (preview.requiresResolution && preview.blockingDependencies.length > 0) {
        throw new Error(preview.blockingDependencies.join(' — '));
      }
      await correctEmgTransaction('custody-transfer', correctTarget.id, values, correctForm.reason.trim(), preview.stateVersion);
    }, t('تم تصحيح التحويل المسجل وتحديث أرصدة العهدة.', 'Custody transfer corrected and balances updated.'));
    if (ok) setCorrectTarget(null);
  };

  const submitCancel = async (event: FormEvent) => {
    event.preventDefault();
    if (!cancelTarget || !cancelReason.trim() || busy) return;
    const ok = await save(
      () => cancelEmgTransaction('custody-transfer', cancelTarget.id, cancelReason.trim()),
      t('تم إلغاء التحويل المسجل بالخطأ مع الاحتفاظ بسجل التدقيق وتحديث أرصدة العهدة.', 'Erroneous custody transfer cancelled and audit record retained.')
    );
    if (ok) {
      setCancelTarget(null);
      setCancelReason('');
    }
  };

  return (
    <MainCard sx={{ my: 2 }}>
      <Button aria-expanded={open} onClick={() => show(!open)}>
        {t('تحويلات العهدة', 'Custody transfers')}
      </Button>
      {open && (
        <Stack spacing={2} sx={{ mt: 1.5 }}>
          {error && <Alert severity="error">{error}</Alert>}
          {feedback && <Alert severity="success">{feedback}</Alert>}
          {returnHint && (
            <Alert severity="info" onClose={() => setReturnHint('')}>
              {returnHint}
            </Alert>
          )}
          <Stack
            component="form"
            spacing={1.25}
            onSubmit={async (event) => {
              event.preventDefault();
              const ok = await save(
                () =>
                  axios.post(path, {
                    fromCustodianId: from ? Number(from) : null,
                    toCustodianId: to ? Number(to) : null,
                    amount: Number(amount),
                    currency,
                    transferDate,
                    reference: reference.trim(),
                    shortfallEvidence: evidence.trim() || null
                  }),
                returnHint
                  ? t('تم تسجيل إرجاع العهدة بنجاح وتحديث الأرصدة.', 'Custody return posted and balances updated.')
                  : t('تم ترحيل تحويل العهدة بنجاح وتحديث الأرصدة.', 'Custody transfer posted and balances updated.')
              );
              if (ok) {
                setAmount('');
                setReference('');
                setEvidence('');
                setReturnHint('');
              }
            }}
          >
            {selectParty(true)}
            {selectParty(false)}
            <TextField select label={t('العملة', 'Currency')} value={currency} onChange={(e) => setCurrency(e.target.value)}>
              {['EGP', 'USD', 'EUR'].map((c) => (
                <MenuItem key={c} value={c}>
                  {c}
                </MenuItem>
              ))}
            </TextField>
            <TextField
              required
              type="number"
              name="amount"
              inputProps={{ min: 0.01, step: 0.01 }}
              label={t('مبلغ التحويل', 'Transfer amount')}
              value={amount}
              onChange={(e) => setAmount(e.target.value)}
            />
            <TextField
              required
              type="date"
              name="date"
              InputLabelProps={{ shrink: true }}
              label={t('تاريخ التحويل', 'Transfer date')}
              value={transferDate}
              onChange={(e) => setTransferDate(e.target.value)}
            />
            <TextField
              required
              name="ref"
              label={t('مرجع التحويل', 'Transfer reference')}
              inputProps={{ maxLength: 150 }}
              value={reference}
              onChange={(e) => setReference(e.target.value)}
            />
            <TextField
              name="evidence"
              label={t('مستند تمويل العجز (اختياري)', 'Shortfall evidence')}
              inputProps={{ maxLength: 2000 }}
              value={evidence}
              onChange={(e) => setEvidence(e.target.value)}
            />
            <Button
              type="submit"
              variant="contained"
              disabled={
                busy ||
                from === to ||
                !amount ||
                !reference.trim() ||
                !(grant('transfer-project') || (grant('transfer-own') && Number(from) === actor))
              }
            >
              {returnHint ? t('تأكيد إرجاع العهدة', 'Post custody return') : t('ترحيل التحويل مباشرة', 'Post transfer directly')}
            </Button>
          </Stack>

          {rows.map((row) => {
            const isPosted = row.status === 'مرحّل' || row.status === 'معتمد';
            const canReturnReverse =
              isPosted &&
              (grant('transfer-project', row.currency) ||
                (grant('transfer-own', row.currency) && row.toCustodianId === actor));
            return (
              <Stack
                key={row.id}
                spacing={1}
                sx={{ p: 1.5, border: '1px solid', borderColor: 'divider', borderRadius: 1.5 }}
              >
                <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1}>
                  <Typography fontWeight={600}>
                    {row.reference} · {party(row.fromCustodianId)} → {party(row.toCustodianId)} · {row.amount} {row.currency}
                  </Typography>
                  <Chip
                    size="small"
                    label={row.status}
                    color={isPosted ? 'success' : row.status === 'ملغى' ? 'default' : 'warning'}
                    variant="outlined"
                  />
                </Stack>
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                  {[
                    ['approve', 'اعتماد', 'Approve'],
                    ['reject', 'رفض', 'Reject']
                  ]
                    .filter(([code]) => grant(code, row.currency) && row.status === 'للمراجعة' && (code !== 'approve' || row.createdByUserId !== actor))
                    .map(([code, action, en]) => (
                      <Button
                        key={code}
                        size="small"
                        variant="outlined"
                        disabled={busy}
                        onClick={() =>
                          void save(
                            () => executeEmgWorkflow('custody-transfer', row.id, action, row.reference),
                            t(`تم تنفيذ إجراء ${action} بنجاح.`, `${en} completed.`)
                          )
                        }
                      >
                        {t(action, en)}
                      </Button>
                    ))}
                  {isPosted && canCorrect && (
                    <Button size="small" variant="outlined" disabled={busy} onClick={() => openCorrect(row)}>
                      {t('تصحيح تحويل مسجل', 'Correct transfer')}
                    </Button>
                  )}
                  {isPosted && canCancel && (
                    <Button
                      size="small"
                      variant="outlined"
                      color="error"
                      disabled={busy}
                      onClick={() => {
                        setCancelTarget(row);
                        setCancelReason('');
                        setError('');
                      }}
                    >
                      {t('إلغاء تحويل اتسجل بالغلط', 'Cancel erroneous transfer')}
                    </Button>
                  )}
                  {canReturnReverse && (
                    <Button size="small" variant="outlined" color="info" disabled={busy} onClick={() => startReverseReturn(row)}>
                      {t('إرجاع عهدة بالفعل', 'Return custody')}
                    </Button>
                  )}
                </Stack>
              </Stack>
            );
          })}
        </Stack>
      )}

      <Dialog open={Boolean(correctTarget)} onClose={() => !busy && setCorrectTarget(null)} fullWidth maxWidth="sm" fullScreen={downSM}>
        <DialogTitle>{t('تصحيح تحويل مسجل', 'Correct posted transfer')}</DialogTitle>
        <Stack component="form" onSubmit={submitCorrect}>
          <DialogContent dividers>
            <Stack spacing={1.5}>
              <Alert severity="info">
                {t(
                  'يُعدّل هذا الإجراء بيانات التحويل المسجل مع الاحتفاظ بسجل التدقيق. إذا أرجعت العهدة فعليًا فاستخدم خيار «إرجاع عهدة بالفعل».',
                  'Corrects the recorded transfer while keeping the audit trail.'
                )}
              </Alert>
              <TextField
                required
                fullWidth
                type="number"
                inputProps={{ min: 0.01, step: 0.01 }}
                label={t('مبلغ التحويل', 'Transfer amount')}
                value={correctForm.amount}
                onChange={(e) => setCorrectForm((prev) => ({ ...prev, amount: e.target.value }))}
              />
              <TextField
                required
                fullWidth
                type="date"
                InputLabelProps={{ shrink: true }}
                label={t('تاريخ التحويل', 'Transfer date')}
                value={correctForm.transferDate}
                onChange={(e) => setCorrectForm((prev) => ({ ...prev, transferDate: e.target.value }))}
              />
              <TextField
                required
                fullWidth
                label={t('مرجع التحويل', 'Reference')}
                inputProps={{ maxLength: 150 }}
                value={correctForm.reference}
                onChange={(e) => setCorrectForm((prev) => ({ ...prev, reference: e.target.value }))}
              />
              <TextField
                fullWidth
                label={t('مستند تمويل العجز (اختياري)', 'Shortfall evidence')}
                inputProps={{ maxLength: 2000 }}
                value={correctForm.shortfallEvidence}
                onChange={(e) => setCorrectForm((prev) => ({ ...prev, shortfallEvidence: e.target.value }))}
              />
              <TextField
                required
                fullWidth
                multiline
                minRows={2}
                label={t('سبب التصحيح', 'Correction reason')}
                value={correctForm.reason}
                onChange={(e) => setCorrectForm((prev) => ({ ...prev, reason: e.target.value }))}
              />
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setCorrectTarget(null)} disabled={busy}>
              {t('تراجع', 'Cancel')}
            </Button>
            <Button type="submit" variant="contained" disabled={busy || !correctForm.reason.trim() || !correctForm.reference.trim()}>
              {t('حفظ التصحيح', 'Save correction')}
            </Button>
          </DialogActions>
        </Stack>
      </Dialog>

      <Dialog open={Boolean(cancelTarget)} onClose={() => !busy && setCancelTarget(null)} fullWidth maxWidth="sm" fullScreen={downSM}>
        <DialogTitle>{t('إلغاء تحويل اتسجل بالغلط', 'Cancel erroneous custody transfer')}</DialogTitle>
        <Stack component="form" onSubmit={submitCancel}>
          <DialogContent dividers>
            <Stack spacing={1.5}>
              <Alert severity="warning">
                {t(
                  'استخدم هذا الإجراء فقط إذا كان التحويل قد سُجل بالخطأ ولم يحدث فعليًا. سيتم الاحتفاظ بالسجل وإلغاء أثره المالي (يرفض النظام الإلغاء إذا كان المستلم قد صرف من العهدة).',
                  'Use only if the transfer was recorded by mistake. The system blocks cancellation if the recipient already spent the funds.'
                )}
              </Alert>
              <TextField
                autoFocus
                required
                fullWidth
                multiline
                minRows={2}
                label={t('سبب الإلغاء', 'Cancellation reason')}
                value={cancelReason}
                onChange={(e) => setCancelReason(e.target.value)}
              />
            </Stack>
          </DialogContent>
          <DialogActions>
            <Button onClick={() => setCancelTarget(null)} disabled={busy}>
              {t('تراجع', 'Back')}
            </Button>
            <Button type="submit" color="error" variant="contained" disabled={busy || !cancelReason.trim()}>
              {t('تأكيد الإلغاء', 'Confirm cancellation')}
            </Button>
          </DialogActions>
        </Stack>
      </Dialog>
    </MainCard>
  );
}
