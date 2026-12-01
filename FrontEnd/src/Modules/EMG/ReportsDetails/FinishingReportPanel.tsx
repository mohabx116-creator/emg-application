import { useEffect, useState } from 'react';
import {
  Alert,
  Box,
  Button,
  Chip,
  CircularProgress,
  Grid,
  Skeleton,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  TextField,
  Typography
} from '@mui/material';
import { IconDownload, IconRefresh } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import { downloadEmgFinishingWorkbook, EmgFinishingReport, getEmgFinishingReport } from 'api/emg';
import FinancialSummary from '../FinancialSummary';

const numFmt = new Intl.NumberFormat('en-US', { maximumFractionDigits: 2 });
const fmtQty = (value: number | null | undefined) => (value == null || !Number.isFinite(value) ? 'غير محدد' : numFmt.format(value));
const fmtMoney = (value: number | null | undefined, currency = 'EGP') =>
  value == null || !Number.isFinite(value) ? 'غير محدد' : `${numFmt.format(value)} ${currency === 'EGP' ? 'ج.م' : currency}`;

type Props = {
  projectId: number;
  canExport: boolean;
};

export default function FinishingReportPanel({ projectId, canExport }: Props) {
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [data, setData] = useState<EmgFinishingReport | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [exporting, setExporting] = useState(false);

  const load = (f = from, t = to) => {
    if (f && t && f > t) {
      setError('تاريخ بداية الفترة يجب أن يكون قبل أو مساوياً لتاريخ النهاية.');
      return;
    }
    setLoading(true);
    setError(null);
    getEmgFinishingReport(projectId, f || undefined, t || undefined)
      .then((res) => setData(res))
      .catch((err: any) => setError(err?.response?.data?.message || 'تعذر تحميل تقرير التشطيبات للفترة المحددة.'))
      .finally(() => setLoading(false));
  };

  useEffect(() => {
    load('', '');
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [projectId]);

  const handleExport = async () => {
    if (from && to && from > to) {
      setError('تاريخ بداية الفترة يجب أن يكون قبل أو مساوياً لتاريخ النهاية.');
      return;
    }
    setExporting(true);
    setError(null);
    try {
      await downloadEmgFinishingWorkbook(projectId, from || undefined, to || undefined);
    } catch {
      setError('تعذر تصدير ملف Excel لتقرير التشطيبات.');
    } finally {
      setExporting(false);
    }
  };

  const fa = data?.finalAccount;

  return (
    <Stack spacing={2.5}>
      <MainCard
        title="تقرير التشطيبات والكميات الدورية"
        sx={{ borderRadius: 3 }}
        secondary={
          canExport ? (
            <Button
              size="small"
              variant="contained"
              color="secondary"
              disabled={exporting || loading}
              onClick={handleExport}
              startIcon={exporting ? <CircularProgress size={14} color="inherit" /> : <IconDownload size={16} />}
              sx={{ borderRadius: 2, fontWeight: 700 }}
            >
              {exporting ? 'جاري التصدير...' : 'تصدير Excel التشطيبات'}
            </Button>
          ) : undefined
        }
      >
        <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.5} alignItems={{ xs: 'stretch', sm: 'center' }} sx={{ mb: 2 }}>
          <TextField
            size="small"
            type="date"
            label="من تاريخ"
            value={from}
            onChange={(e) => setFrom(e.target.value)}
            InputLabelProps={{ shrink: true }}
          />
          <TextField
            size="small"
            type="date"
            label="إلى تاريخ"
            value={to}
            onChange={(e) => setTo(e.target.value)}
            InputLabelProps={{ shrink: true }}
          />
          <Button
            variant="outlined"
            size="small"
            startIcon={<IconRefresh size={16} />}
            onClick={() => load(from, to)}
            disabled={loading}
            sx={{ minHeight: 40, borderRadius: 2, fontWeight: 700 }}
          >
            تحديث الفترة
          </Button>
          {(from || to) && (
            <Button
              size="small"
              color="inherit"
              onClick={() => {
                setFrom('');
                setTo('');
                load('', '');
              }}
            >
              كل الفترات
            </Button>
          )}
        </Stack>

        {error && (
          <Alert severity="error" sx={{ mb: 2, borderRadius: 2 }}>
            {error}
          </Alert>
        )}

        {loading && !data ? (
          <Stack spacing={1.5}>
            <Skeleton variant="rounded" height={110} sx={{ borderRadius: 2.5 }} />
            <Skeleton variant="rounded" height={220} sx={{ borderRadius: 2.5 }} />
          </Stack>
        ) : data && fa ? (
          <Stack spacing={2.5}>
            <FinancialSummary
              totalWorks={fa.totalWorks ?? fa.totalExpenses}
              totalPayments={fa.historicalFundingUnknown && !fa.totalPayments ? null : fa.totalPayments}
              cashBalance={fa.historicalFundingUnknown ? null : fa.cashBalance}
              cashBalanceStatus={fa.cashBalanceStatus}
            />

            <Grid container spacing={1.5}>
              <Grid size={{ xs: 6, sm: 3 }}>
                <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider' }}>
                  <Typography variant="caption" color="text.secondary" fontWeight={700}>
                    أتعاب المكتب ({fa.officeSharePercentage}%)
                  </Typography>
                  <Typography variant="h4" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums', mt: 0.5 }}>
                    {fmtMoney(fa.officeShareAmount)}
                  </Typography>
                </Box>
              </Grid>
              <Grid size={{ xs: 6, sm: 3 }}>
                <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider' }}>
                  <Typography variant="caption" color="text.secondary" fontWeight={700}>
                    أتعاب مسددة / متبقي
                  </Typography>
                  <Typography variant="h4" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums', mt: 0.5 }}>
                    {fmtMoney(fa.officePaid)} / {fmtMoney(fa.officeNetDue)}
                  </Typography>
                </Box>
              </Grid>
              <Grid size={{ xs: 6, sm: 3 }}>
                <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider' }}>
                  <Typography variant="caption" color="text.secondary" fontWeight={700}>
                    مستحقات الموردين
                  </Typography>
                  <Typography variant="h4" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums', mt: 0.5 }}>
                    {fmtMoney(fa.supplierOutstanding)}
                  </Typography>
                </Box>
              </Grid>
              <Grid size={{ xs: 6, sm: 3 }}>
                <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider' }}>
                  <Typography variant="caption" color="text.secondary" fontWeight={700}>
                    حالة التمويل / العهدة
                  </Typography>
                  <Typography variant="subtitle1" fontWeight={800} sx={{ mt: 0.5 }}>
                    {fa.historicalFundingUnknown ? 'غير محدد' : fa.balanceStatus || 'محسوب'}
                  </Typography>
                </Box>
              </Grid>
            </Grid>

            {/* Section-level summary */}
            {(fa.sections?.length ?? 0) > 0 && (
              <Box>
                <Typography variant="h4" sx={{ fontWeight: 800, mb: 1 }}>
                  ملخص أقسام التشطيب
                </Typography>
                <TableContainer sx={{ overflowX: 'auto', border: '1px solid', borderColor: 'divider', borderRadius: 2 }}>
                  <Table size="small">
                    <TableHead>
                      <TableRow>
                        <TableCell sx={{ fontWeight: 800 }}>القسم</TableCell>
                        <TableCell align="right" sx={{ fontWeight: 800 }}>إجمالي الأعمال</TableCell>
                        <TableCell align="right" sx={{ fontWeight: 800 }}>التمويل الموزع</TableCell>
                        <TableCell align="right" sx={{ fontWeight: 800 }}>رصيد القسم</TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {fa.sections!.map((sec) => (
                        <TableRow key={`${sec.category}-${sec.currency}`} hover>
                          <TableCell sx={{ fontWeight: 700 }}>{sec.category}</TableCell>
                          <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                            {fmtMoney(sec.works, sec.currency)}
                          </TableCell>
                          <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                            {sec.fundingUnknown ? 'غير محدد' : fmtMoney(sec.allocatedFunding, sec.currency)}
                          </TableCell>
                          <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap', fontWeight: 700 }}>
                            {sec.fundingUnknown ? 'غير محدد' : fmtMoney(sec.fundingLessWorks, sec.currency)}
                          </TableCell>
                        </TableRow>
                      ))}
                    </TableBody>
                  </Table>
                </TableContainer>
              </Box>
            )}

            {/* Period quantities table (Previous / Current / Cumulative / Returns) */}
            <Box>
              <Typography variant="h4" sx={{ fontWeight: 800, mb: 1 }}>
                كميات وأعمال الفترة ({data.items.length} بند)
              </Typography>
              <TableContainer sx={{ maxHeight: 520, overflowX: 'auto', border: '1px solid', borderColor: 'divider', borderRadius: 2 }}>
                <Table stickyHeader size="small">
                  <TableHead>
                    <TableRow>
                      <TableCell sx={{ fontWeight: 800 }}>القسم</TableCell>
                      <TableCell sx={{ fontWeight: 800 }}>البند</TableCell>
                      <TableCell sx={{ fontWeight: 800 }}>الطرف</TableCell>
                      <TableCell sx={{ fontWeight: 800 }}>الوحدة</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800 }}>السعر</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800 }}>سابق</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800 }}>الفترة الحالية</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800 }}>التراكمي</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800 }}>غير مؤرخ</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800 }}>القيمة المعترف بها</TableCell>
                    </TableRow>
                  </TableHead>
                  <TableBody>
                    {data.items.length === 0 ? (
                      <TableRow>
                        <TableCell colSpan={10} align="center" sx={{ py: 4 }}>
                          <Typography color="text.secondary">لا توجد بنود تشطيب مسجلة ضمن هذه الفترة.</Typography>
                        </TableCell>
                      </TableRow>
                    ) : (
                      data.items.map((item, idx) => {
                        const isReturn = (item.currentQuantity ?? 0) < 0 || item.currentValue < 0;
                        return (
                          <TableRow key={`${item.section}-${item.item}-${idx}`} hover>
                            <TableCell sx={{ whiteSpace: 'nowrap', fontWeight: 700 }}>{item.section}</TableCell>
                            <TableCell sx={{ minWidth: 160 }}>
                              <Stack direction="row" spacing={0.75} alignItems="center">
                                <Typography variant="body2" fontWeight={700}>{item.item}</Typography>
                                {isReturn && <Chip size="small" label="مرتجع" color="warning" sx={{ height: 20 }} />}
                              </Stack>
                            </TableCell>
                            <TableCell>{item.party || '—'}</TableCell>
                            <TableCell>{item.unit || '—'}</TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                              {item.rate == null ? 'غير محدد' : fmtMoney(item.rate, item.currency)}
                            </TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>{fmtQty(item.previousQuantity)}</TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 700, color: isReturn ? 'warning.main' : 'primary.main' }}>
                              {fmtQty(item.currentQuantity)}
                            </TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 800 }}>
                              {fmtQty(item.cumulativeQuantity)}
                            </TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums' }}>{fmtQty(item.undatedQuantity)}</TableCell>
                            <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 800, whiteSpace: 'nowrap' }}>
                              {fmtMoney(item.cumulativeValue + item.undatedValue, item.currency)}
                            </TableCell>
                          </TableRow>
                        );
                      })
                    )}
                  </TableBody>
                </Table>
              </TableContainer>
            </Box>
          </Stack>
        ) : null}
      </MainCard>
    </Stack>
  );
}
