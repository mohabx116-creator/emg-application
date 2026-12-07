import { useCallback, useEffect, useState } from 'react';
import { Link as RouterLink, useNavigate } from 'react-router-dom';
import {
  Alert,
  Box,
  Breadcrumbs,
  Button,
  Card,
  CardContent,
  Chip,
  FormControl,
  InputLabel,
  Link,
  MenuItem,
  Select,
  Skeleton,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  Tabs,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconArrowRight, IconDownload, IconRefresh } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  downloadEmgProjectPartyAccountXlsx,
  getEmgProjectPartyAccount,
  type EmgPartyKind,
  type EmgProjectPartyAccount
} from 'api/emg';
import PartyAccountSummaries from './PartyAccountSummaries';
import {
  CURRENCY_LABELS,
  CURRENCY_OPTIONS,
  DISPLAY_ONLY_CATEGORIES,
  formatPartyMoney,
  getPartyErrorMessage,
  PARTY_CATEGORY_LABELS,
  PARTY_SOURCE_TYPE_LABELS
} from './partyAccountFormat';

type Props = {
  kind: EmgPartyKind;
  partyId: number;
  projectId: number;
  refreshKey?: number;
  onAccountLoaded?: (account: EmgProjectPartyAccount | null) => void;
};

const SUPPLIER_CATEGORY_TABS = [
  { value: '', label: 'الكل' },
  { value: 'obligations', label: 'التوريدات والالتزامات' },
  { value: 'payments', label: 'المدفوعات' },
  { value: 'reservations', label: 'تمويل الحجوزات' },
  { value: 'reservation-deliveries', label: 'استلامات الحجوزات' },
  { value: 'invoices', label: 'الفواتير' },
  { value: 'refund', label: 'الاستردادات' },
  { value: 'credit', label: 'الرصيد الدائن' },
  { value: 'credit-consumption', label: 'تطبيق الرصيد' },
  { value: 'corrections', label: 'التصحيحات' },
  { value: 'cancellations', label: 'الإلغاءات' },
  { value: 'historical', label: 'التاريخي' }
];

const CONTRACTOR_CATEGORY_TABS = [
  { value: '', label: 'الكل' },
  { value: 'obligations', label: 'الأعمال والالتزامات' },
  { value: 'payments', label: 'المدفوعات' },
  { value: 'statements', label: 'الكشوف' },
  { value: 'deductions', label: 'الخصومات' },
  { value: 'contracts', label: 'العقود' },
  { value: 'refund', label: 'الاستردادات' },
  { value: 'credit', label: 'الرصيد الدائن' },
  { value: 'credit-consumption', label: 'تطبيق الرصيد' },
  { value: 'corrections', label: 'التصحيحات' },
  { value: 'cancellations', label: 'الإلغاءات' },
  { value: 'historical', label: 'التاريخي' }
];

export default function ProjectPartyAccountView({
  kind,
  partyId,
  projectId,
  refreshKey = 0,
  onAccountLoaded
}: Props) {
  const navigate = useNavigate();
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const isSupplier = kind === 'supplier';
  const listPath = isSupplier ? '/emg/suppliers' : '/emg/contractor-statements';
  const listLabel = isSupplier ? 'الموردون' : 'حسابات المقاولين';
  const partyPath = isSupplier ? `/emg/suppliers/${partyId}` : `/emg/contractors/${partyId}`;
  const partyLabel = isSupplier ? 'المورد' : 'المقاول';
  const categoryTabs = isSupplier ? SUPPLIER_CATEGORY_TABS : CONTRACTOR_CATEGORY_TABS;

  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [currency, setCurrency] = useState('');
  const [category, setCategory] = useState('');
  const [direction, setDirection] = useState<'asc' | 'desc'>('desc');
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(25);

  const [account, setAccount] = useState<EmgProjectPartyAccount | null>(null);
  const [loading, setLoading] = useState(true);
  const [exporting, setExporting] = useState(false);
  const [error, setError] = useState('');

  const dateRangeInvalid = Boolean(from && to && from > to);

  const load = useCallback(async () => {
    if (!Number.isInteger(partyId) || partyId <= 0 || !Number.isInteger(projectId) || projectId <= 0) {
      setError('معرف الحساب أو المشروع غير صالح.');
      setLoading(false);
      onAccountLoaded?.(null);
      return;
    }
    if (dateRangeInvalid) {
      setError('تاريخ البداية يجب ألا يتجاوز تاريخ النهاية.');
      return;
    }
    setLoading(true);
    setError('');
    try {
      const result = await getEmgProjectPartyAccount(kind, partyId, projectId, {
        from: from || undefined,
        to: to || undefined,
        currency: currency || undefined,
        category: category || undefined,
        page: page + 1,
        pageSize,
        sort: 'date',
        direction
      });
      setAccount(result);
      onAccountLoaded?.(result);
    } catch (err) {
      setAccount(null);
      onAccountLoaded?.(null);
      setError(getPartyErrorMessage(err, `تعذر تحميل حساب ${partyLabel} لهذا المشروع.`));
    } finally {
      setLoading(false);
    }
  }, [kind, partyId, projectId, from, to, currency, category, page, pageSize, direction, dateRangeInvalid, partyLabel, onAccountLoaded]);

  useEffect(() => {
    void load();
  }, [load, refreshKey]);

  const handleExportXlsx = async () => {
    if (exporting || dateRangeInvalid) return;
    setExporting(true);
    setError('');
    try {
      const blob = await downloadEmgProjectPartyAccountXlsx(kind, partyId, projectId, {
        from: from || undefined,
        to: to || undefined,
        currency: currency || undefined,
        category: category || undefined,
        sort: 'date',
        direction
      });
      const url = URL.createObjectURL(blob);
      const a = document.createElement('a');
      a.href = url;
      a.download = `party-account-${kind}-${partyId}-project-${projectId}.xlsx`;
      document.body.appendChild(a);
      a.click();
      a.remove();
      window.setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (err) {
      setError(getPartyErrorMessage(err, 'تعذر تصدير ملف Excel لحساب المشروع.'));
    } finally {
      setExporting(false);
    }
  };

  return (
    <Box>
      <Breadcrumbs sx={{ mb: 1.5 }}>
        <Link component={RouterLink} to={listPath} underline="hover" color="inherit" sx={{ fontWeight: 700 }}>
          {listLabel}
        </Link>
        <Link component={RouterLink} to={partyPath} underline="hover" color="inherit" sx={{ fontWeight: 700 }}>
          {account?.partyName || `${partyLabel} #${partyId}`}
        </Link>
        <Typography color="text.primary" sx={{ fontWeight: 800 }}>
          {account?.projectName || `مشروع #${projectId}`}
        </Typography>
      </Breadcrumbs>

      <Stack
        direction={{ xs: 'column', md: 'row' }}
        justifyContent="space-between"
        alignItems={{ xs: 'stretch', md: 'center' }}
        spacing={1.5}
        sx={{ mb: 2.5 }}
      >
        <Stack direction="row" spacing={1.5} alignItems="center">
          <Button
            variant="outlined"
            startIcon={<IconArrowRight size={17} />}
            onClick={() => navigate(partyPath)}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            مشروعات {partyLabel}
          </Button>
          <Box>
            <Typography variant="h2" sx={{ fontWeight: 850 }}>
              {account ? `${account.partyName} — ${account.projectName}` : `حساب ${partyLabel} على المشروع`}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              كشف الحساب التفصيلي المعتمد على مستوى المشروع فقط، مع فصل العملات والموقف النقدي الفعلي
            </Typography>
          </Box>
        </Stack>

        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button
            variant="outlined"
            startIcon={<IconRefresh size={16} />}
            onClick={() => void load()}
            disabled={loading}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            تحديث
          </Button>
          <Button
            variant="contained"
            color="success"
            startIcon={<IconDownload size={16} />}
            onClick={() => void handleExportXlsx()}
            disabled={exporting || !account || dateRangeInvalid}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            {exporting ? 'جاري التصدير...' : 'تصدير Excel'}
          </Button>
        </Stack>
      </Stack>

      {error && (
        <Alert
          severity="error"
          sx={{ mb: 2, borderRadius: 2 }}
          action={
            <Button color="inherit" size="small" onClick={() => navigate(partyPath)}>
              العودة
            </Button>
          }
        >
          {error}
        </Alert>
      )}

      {account && (
        <Box sx={{ mb: 2.5 }}>
          <PartyAccountSummaries
            summaries={account.current}
            cash={account.cash}
            period={account.period}
            completeness={account.completeness}
            showRestricted={isSupplier}
          />
        </Box>
      )}

      <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden', mb: 2.5 }}>
        <Box sx={{ p: 2, borderBottom: 1, borderColor: 'divider', bgcolor: 'action.hover' }}>
          <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.25} alignItems={{ xs: 'stretch', md: 'center' }}>
            <TextField
              size="small"
              type="date"
              label="من تاريخ"
              value={from}
              onChange={(e) => {
                setFrom(e.target.value);
                setPage(0);
              }}
              InputLabelProps={{ shrink: true }}
              sx={{ bgcolor: 'background.paper', borderRadius: 1 }}
            />
            <TextField
              size="small"
              type="date"
              label="إلى تاريخ"
              value={to}
              onChange={(e) => {
                setTo(e.target.value);
                setPage(0);
              }}
              InputLabelProps={{ shrink: true }}
              error={dateRangeInvalid}
              helperText={dateRangeInvalid ? 'يجب أن يكون أكبر من أو يساوي تاريخ البداية' : undefined}
              sx={{ bgcolor: 'background.paper', borderRadius: 1 }}
            />
            <FormControl size="small" sx={{ minWidth: 155, bgcolor: 'background.paper', borderRadius: 1 }}>
              <InputLabel>العملة</InputLabel>
              <Select
                value={currency}
                label="العملة"
                onChange={(e) => {
                  setCurrency(String(e.target.value));
                  setPage(0);
                }}
              >
                {CURRENCY_OPTIONS.map((code) => (
                  <MenuItem key={code || 'all'} value={code}>
                    {CURRENCY_LABELS[code]}
                  </MenuItem>
                ))}
              </Select>
            </FormControl>
            <FormControl size="small" sx={{ minWidth: 145, bgcolor: 'background.paper', borderRadius: 1 }}>
              <InputLabel>ترتيب التاريخ</InputLabel>
              <Select
                value={direction}
                label="ترتيب التاريخ"
                onChange={(e) => {
                  setDirection(e.target.value as 'asc' | 'desc');
                  setPage(0);
                }}
              >
                <MenuItem value="desc">الأحدث أولًا</MenuItem>
                <MenuItem value="asc">الأقدم أولًا</MenuItem>
              </Select>
            </FormControl>
            {(from || to || currency || category) && (
              <Button
                size="small"
                variant="text"
                onClick={() => {
                  setFrom('');
                  setTo('');
                  setCurrency('');
                  setCategory('');
                  setPage(0);
                }}
              >
                مسح التصفية
              </Button>
            )}
          </Stack>
        </Box>

        <Tabs
          value={category}
          onChange={(_, val) => {
            setCategory(val);
            setPage(0);
          }}
          variant="scrollable"
          scrollButtons="auto"
          sx={{ borderBottom: 1, borderColor: 'divider', px: 1 }}
        >
          {categoryTabs.map((t) => (
            <Tab key={t.value || 'all'} value={t.value} label={t.label} sx={{ fontWeight: 700 }} />
          ))}
        </Tabs>

        {loading ? (
          <Stack spacing={1.25} sx={{ p: 2 }}>
            {[0, 1, 2, 3].map((i) => (
              <Skeleton key={i} variant="rounded" height={50} />
            ))}
          </Stack>
        ) : !account || account.items.length === 0 ? (
          <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center' }}>
            لا توجد حركات مطابقة لنطاق التاريخ أو التصفية المحددة.
          </Typography>
        ) : downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {account.items.map((row, idx) => {
              const displayOnly = DISPLAY_ONLY_CATEGORIES.has(row.category);
              return (
                <Card key={`${row.sourceType}-${row.sourceId}-${idx}`} variant="outlined" sx={{ borderRadius: 2 }}>
                  <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                    <Stack spacing={0.75}>
                      <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1}>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                          {PARTY_SOURCE_TYPE_LABELS[row.sourceType] || row.sourceType} #{row.sourceId}
                        </Typography>
                        <Chip size="small" label={row.status} variant="outlined" />
                      </Stack>
                      <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                        <Chip size="small" variant="outlined" color="primary" label={PARTY_CATEGORY_LABELS[row.category] || row.category} />
                        {displayOnly && <Chip size="small" label="للعرض فقط" color="default" />}
                        {row.effectiveDate && <Chip size="small" variant="outlined" label={row.effectiveDate} />}
                      </Stack>
                      {row.reference && (
                        <Typography variant="caption" color="text.secondary">
                          المرجع: {row.reference}
                        </Typography>
                      )}
                      <Stack direction="row" justifyContent="space-between" sx={{ pt: 0.5, fontVariantNumeric: 'tabular-nums' }}>
                        <Box>
                          <Typography variant="caption" color="text.secondary" display="block">
                            المبلغ
                          </Typography>
                          <Typography variant="body2" fontWeight={800}>
                            {formatPartyMoney(row.amount, row.currency)}
                          </Typography>
                        </Box>
                        <Box>
                          <Typography variant="caption" color="text.secondary" display="block">
                            أثر المستحق
                          </Typography>
                          <Typography variant="body2" fontWeight={700}>
                            {formatPartyMoney(row.obligationEffect, row.currency)}
                          </Typography>
                        </Box>
                        <Box>
                          <Typography variant="caption" color="text.secondary" display="block">
                            أثر التسوية
                          </Typography>
                          <Typography variant="body2" fontWeight={700} color="success.main">
                            {formatPartyMoney(row.settlementEffect, row.currency)}
                          </Typography>
                        </Box>
                        <Box>
                          <Typography variant="caption" color="text.secondary" display="block">
                            أثر النقد
                          </Typography>
                          <Typography variant="body2" fontWeight={700} color="primary.main">
                            {formatPartyMoney(row.cashEffect, row.currency)}
                          </Typography>
                        </Box>
                      </Stack>
                    </Stack>
                  </CardContent>
                </Card>
              );
            })}
          </Stack>
        ) : (
          <TableContainer sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell sx={{ fontWeight: 800 }}>التاريخ</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>الفئة</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>المصدر والمرجع</TableCell>
                  <TableCell sx={{ fontWeight: 800 }}>الحالة</TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    المبلغ
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    أثر المستحق
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    أثر التسوية
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    أثر النقد
                  </TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {account.items.map((row, idx) => {
                  const displayOnly = DISPLAY_ONLY_CATEGORIES.has(row.category);
                  return (
                    <TableRow key={`${row.sourceType}-${row.sourceId}-${idx}`} hover>
                      <TableCell sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                        {row.effectiveDate || '—'}
                      </TableCell>
                      <TableCell>
                        <Stack direction="row" spacing={0.5} alignItems="center" flexWrap="wrap" useFlexGap>
                          <Chip size="small" variant="outlined" label={PARTY_CATEGORY_LABELS[row.category] || row.category} />
                          {displayOnly && <Chip size="small" label="للعرض فقط" color="default" sx={{ height: 20, fontSize: '0.68rem' }} />}
                        </Stack>
                      </TableCell>
                      <TableCell>
                        <Typography variant="body2" sx={{ fontWeight: 700 }}>
                          {PARTY_SOURCE_TYPE_LABELS[row.sourceType] || row.sourceType} #{row.sourceId}
                        </Typography>
                        {row.reference && (
                          <Typography variant="caption" color="text.secondary" display="block">
                            مرجع: {row.reference}
                          </Typography>
                        )}
                      </TableCell>
                      <TableCell>
                        <Chip
                          size="small"
                          label={row.status}
                          color={row.status === 'ملغى' ? 'default' : row.status === 'مرحّل' || row.status === 'معتمد' || row.status === 'فعّال' ? 'success' : 'warning'}
                          variant="outlined"
                        />
                      </TableCell>
                      <TableCell align="right" sx={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                        {formatPartyMoney(row.amount, row.currency)}
                      </TableCell>
                      <TableCell align="right" sx={{ fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                        {formatPartyMoney(row.obligationEffect, row.currency)}
                      </TableCell>
                      <TableCell align="right" sx={{ color: 'success.main', fontWeight: 700, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                        {formatPartyMoney(row.settlementEffect, row.currency)}
                      </TableCell>
                      <TableCell align="right" sx={{ color: 'primary.main', fontWeight: 700, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap' }}>
                        {formatPartyMoney(row.cashEffect, row.currency)}
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </TableContainer>
        )}

        {account && (
          <TablePagination
            component="div"
            count={account.totalItems}
            page={page}
            onPageChange={(_, nextPage) => setPage(nextPage)}
            rowsPerPage={pageSize}
            onRowsPerPageChange={(e) => {
              setPageSize(Number(e.target.value));
              setPage(0);
            }}
            rowsPerPageOptions={[10, 25, 50, 100]}
            labelRowsPerPage="حركات في الصفحة:"
            labelDisplayedRows={({ from: f, to: t, count }) => `${f}–${t} من ${count}`}
          />
        )}
      </MainCard>
    </Box>
  );
}
