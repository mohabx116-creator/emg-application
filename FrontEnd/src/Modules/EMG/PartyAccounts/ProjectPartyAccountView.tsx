import { ReactNode, useCallback, useEffect, useRef, useState } from 'react';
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

export type ProjectPartyExtraTab = {
  id: string;
  label: string;
  content: ReactNode;
};

type Props = {
  kind: EmgPartyKind;
  partyId: number;
  projectId: number;
  refreshKey?: number;
  activeTab?: string;
  onActiveTabChange?: (tabId: string) => void;
  extraTabs?: ProjectPartyExtraTab[];
  headerActions?: ReactNode;
  onAccountLoaded?: (account: EmgProjectPartyAccount | null) => void;
};

const SUPPLIER_CATEGORY_OPTIONS = [
  { value: '', label: 'كل الفئات' },
  { value: 'obligations', label: 'التوريدات والالتزامات' },
  { value: 'payments', label: 'المدفوعات' },
  { value: 'reservations', label: 'تمويل الحجوزات' },
  { value: 'reservation-deliveries', label: 'استلامات الحجوزات' },
  { value: 'invoices', label: 'الفواتير (للعرض فقط)' },
  { value: 'refund', label: 'الاستردادات' },
  { value: 'credit', label: 'الرصيد الدائن' },
  { value: 'credit-consumption', label: 'تطبيق الرصيد' },
  { value: 'corrections', label: 'التصحيحات' },
  { value: 'cancellations', label: 'الإلغاءات' },
  { value: 'historical', label: 'التاريخي' }
];

const CONTRACTOR_CATEGORY_OPTIONS = [
  { value: '', label: 'كل الفئات' },
  { value: 'obligations', label: 'الأعمال والالتزامات' },
  { value: 'payments', label: 'المدفوعات' },
  { value: 'statements', label: 'الكشوف (للعرض فقط)' },
  { value: 'deductions', label: 'الخصومات' },
  { value: 'contracts', label: 'العقود (للعرض فقط)' },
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
  activeTab: controlledTab,
  onActiveTabChange,
  extraTabs = [],
  headerActions,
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
  const categoryOptions = isSupplier ? SUPPLIER_CATEGORY_OPTIONS : CONTRACTOR_CATEGORY_OPTIONS;

  const [internalTab, setInternalTab] = useState('ledger');
  const activeTab = controlledTab ?? internalTab;
  const setActiveTab = (next: string) => {
    setInternalTab(next);
    onActiveTabChange?.(next);
  };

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
  const requestSeq = useRef(0);

  const dateRangeInvalid = Boolean(from && to && from > to);

  // Immediately clear stale data & reset filters/tab on route identity change
  useEffect(() => {
    requestSeq.current += 1;
    setAccount(null);
    onAccountLoaded?.(null);
    setError('');
    setFrom('');
    setTo('');
    setCurrency('');
    setCategory('');
    setPage(0);
    setInternalTab('ledger');
  }, [kind, partyId, projectId, onAccountLoaded]);

  const load = useCallback(async () => {
    const seq = ++requestSeq.current;
    if (!Number.isInteger(partyId) || partyId <= 0 || !Number.isInteger(projectId) || projectId <= 0) {
      setAccount(null);
      onAccountLoaded?.(null);
      setError('معرف الحساب أو المشروع غير صالح.');
      setLoading(false);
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
      if (seq !== requestSeq.current) return;
      setAccount(result);
      onAccountLoaded?.(result);
    } catch (err) {
      if (seq !== requestSeq.current) return;
      setAccount(null);
      onAccountLoaded?.(null);
      setError(getPartyErrorMessage(err, `تعذر تحميل حساب ${partyLabel} لهذا المشروع.`));
    } finally {
      if (seq === requestSeq.current) setLoading(false);
    }
  }, [kind, partyId, projectId, from, to, currency, category, page, pageSize, direction, dateRangeInvalid, partyLabel, onAccountLoaded]);

  useEffect(() => {
    void load();
  }, [load, refreshKey]);

  const handleExportXlsx = async () => {
    if (exporting || dateRangeInvalid || !account) return;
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

  const validAccount = account && account.partyId === partyId && account.projectId === projectId ? account : null;
  const activeExtraTab = extraTabs.find((t) => t.id === activeTab);

  return (
    <Box>
      <Breadcrumbs sx={{ mb: 1.5 }}>
        <Link component={RouterLink} to={listPath} underline="hover" color="inherit" sx={{ fontWeight: 700 }}>
          {listLabel}
        </Link>
        <Link component={RouterLink} to={partyPath} underline="hover" color="inherit" sx={{ fontWeight: 700 }}>
          {validAccount?.partyName || `${partyLabel} #${partyId}`}
        </Link>
        <Typography color="text.primary" sx={{ fontWeight: 800 }}>
          {validAccount?.projectName || `مشروع #${projectId}`}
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
              {validAccount ? `${validAccount.partyName} — ${validAccount.projectName}` : `حساب ${partyLabel} على المشروع`}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              كشف الحساب التفصيلي المعتمد على مستوى المشروع فقط، مع فصل العملات والموقف النقدي الفعلي
            </Typography>
          </Box>
        </Stack>

        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          {validAccount && headerActions}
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
            disabled={exporting || !validAccount || dateRangeInvalid}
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

      {validAccount && (
        <Box sx={{ mb: 2.5 }}>
          <PartyAccountSummaries
            summaries={validAccount.current}
            cash={validAccount.cash}
            period={validAccount.period}
            completeness={validAccount.completeness}
            showRestricted={isSupplier}
          />
        </Box>
      )}

      {(validAccount || loading) && !error && (
        <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden', mb: 2.5 }}>
          <Tabs
            value={activeExtraTab ? activeExtraTab.id : 'ledger'}
            onChange={(_, val) => setActiveTab(String(val))}
            variant="scrollable"
            scrollButtons="auto"
            sx={{ borderBottom: 1, borderColor: 'divider', px: 1.5 }}
          >
            <Tab value="ledger" label="كشف الحساب والحركات" sx={{ fontWeight: 700 }} />
            {validAccount &&
              extraTabs.map((t) => (
                <Tab key={t.id} value={t.id} label={t.label} sx={{ fontWeight: 700 }} />
              ))}
          </Tabs>

          {activeExtraTab && validAccount ? (
            <Box sx={{ p: { xs: 1.5, sm: 2.5 } }}>{activeExtraTab.content}</Box>
          ) : (
            <Box>
              <Box sx={{ p: 2, borderBottom: 1, borderColor: 'divider', bgcolor: 'action.hover' }}>
                <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.25} alignItems={{ xs: 'stretch', md: 'center' }} flexWrap="wrap" useFlexGap>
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
                  <FormControl size="small" sx={{ minWidth: 150, bgcolor: 'background.paper', borderRadius: 1 }}>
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
                  <FormControl size="small" sx={{ minWidth: 180, bgcolor: 'background.paper', borderRadius: 1 }}>
                    <InputLabel>فئة الحركة</InputLabel>
                    <Select
                      value={category}
                      label="فئة الحركة"
                      onChange={(e) => {
                        setCategory(String(e.target.value));
                        setPage(0);
                      }}
                    >
                      {categoryOptions.map((opt) => (
                        <MenuItem key={opt.value || 'all'} value={opt.value}>
                          {opt.label}
                        </MenuItem>
                      ))}
                    </Select>
                  </FormControl>
                  <FormControl size="small" sx={{ minWidth: 140, bgcolor: 'background.paper', borderRadius: 1 }}>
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

              {loading ? (
                <Stack spacing={1.25} sx={{ p: 2 }}>
                  {[0, 1, 2, 3].map((i) => (
                    <Skeleton key={i} variant="rounded" height={50} />
                  ))}
                </Stack>
              ) : !validAccount || validAccount.items.length === 0 ? (
                <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center' }}>
                  لا توجد حركات مطابقة لنطاق التاريخ أو التصفية المحددة.
                </Typography>
              ) : downMD ? (
                <Stack spacing={1.25} sx={{ p: 1.5 }}>
                  {validAccount.items.map((row, idx) => {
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
                      {validAccount.items.map((row, idx) => {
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

              {validAccount && (
                <TablePagination
                  component="div"
                  count={validAccount.totalItems}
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
            </Box>
          )}
        </MainCard>
      )}
    </Box>
  );
}
