import { useCallback, useEffect, useRef, useState } from 'react';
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
  Grid,
  InputAdornment,
  InputLabel,
  Link,
  MenuItem,
  Select,
  Skeleton,
  Stack,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TablePagination,
  TableRow,
  TableSortLabel,
  TextField,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconArrowRight, IconBuilding, IconRefresh, IconSearch } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  getEmgPartyAccount,
  type EmgPartyCurrencySummary,
  type EmgPartyKind,
  type EmgPartyProjectPage
} from 'api/emg';
import PartyAccountSummaries from './PartyAccountSummaries';
import { CURRENCY_LABELS, CURRENCY_OPTIONS, formatPartyMoney, getPartyErrorMessage } from './partyAccountFormat';

type Props = {
  kind: EmgPartyKind;
  partyId: number;
};

function renderCurrencyColumn(
  balances: EmgPartyCurrencySummary[],
  selector: (b: EmgPartyCurrencySummary) => number,
  colorResolver?: (v: number) => string | undefined
) {
  if (!balances.length) return <Typography variant="body2" color="text.secondary">—</Typography>;
  return (
    <Stack spacing={0.25} alignItems="flex-end">
      {balances.map((b) => {
        const val = selector(b);
        return (
          <Typography
            key={b.currency}
            variant="body2"
            sx={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums', color: colorResolver ? colorResolver(val) : undefined }}
          >
            {formatPartyMoney(val, b.currency)}
          </Typography>
        );
      })}
    </Stack>
  );
}

export default function PartyProjectsTable({ kind, partyId }: Props) {
  const navigate = useNavigate();
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const isSupplier = kind === 'supplier';
  const listPath = isSupplier ? '/emg/suppliers' : '/emg/contractor-statements';
  const listLabel = isSupplier ? 'الموردون' : 'حسابات المقاولين';
  const partyLabel = isSupplier ? 'المورد' : 'المقاول';

  const [searchInput, setSearchInput] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [currency, setCurrency] = useState('');
  const [sort, setSort] = useState<'name' | 'id'>('name');
  const [direction, setDirection] = useState<'asc' | 'desc'>('asc');
  const [page, setPage] = useState(0);
  const [pageSize, setPageSize] = useState(25);

  const [data, setData] = useState<EmgPartyProjectPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');
  const requestSeq = useRef(0);

  useEffect(() => {
    requestSeq.current += 1;
    setData(null);
    setError('');
    setSearchInput('');
    setDebouncedSearch('');
    setCurrency('');
    setPage(0);
  }, [kind, partyId]);

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim());
      setPage(0);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const load = useCallback(async () => {
    const seq = ++requestSeq.current;
    if (!Number.isInteger(partyId) || partyId <= 0) {
      setData(null);
      setError('معرف الحساب غير صالح.');
      setLoading(false);
      return;
    }
    setLoading(true);
    setError('');
    try {
      const result = await getEmgPartyAccount(kind, partyId, {
        search: debouncedSearch || undefined,
        currency: currency || undefined,
        page: page + 1,
        pageSize,
        sort,
        direction
      });
      if (seq !== requestSeq.current) return;
      setData(result);
    } catch (err) {
      if (seq !== requestSeq.current) return;
      setData(null);
      setError(getPartyErrorMessage(err, `تعذر تحميل حساب ${partyLabel}.`));
    } finally {
      if (seq === requestSeq.current) setLoading(false);
    }
  }, [kind, partyId, debouncedSearch, currency, page, pageSize, sort, direction, partyLabel]);

  useEffect(() => {
    void load();
  }, [load]);

  const handleSort = (column: 'name' | 'id') => {
    if (sort === column) setDirection((prev) => (prev === 'asc' ? 'desc' : 'asc'));
    else {
      setSort(column);
      setDirection('asc');
    }
    setPage(0);
  };

  const openProjectAccount = (projectId: number) => {
    navigate(isSupplier ? `/emg/suppliers/${partyId}/projects/${projectId}` : `/emg/contractors/${partyId}/projects/${projectId}`);
  };

  return (
    <Box sx={{ pb: 4 }}>
      <Breadcrumbs sx={{ mb: 1.5 }}>
        <Link component={RouterLink} to={listPath} underline="hover" color="inherit" sx={{ fontWeight: 700 }}>
          {listLabel}
        </Link>
        <Typography color="text.primary" sx={{ fontWeight: 800 }}>
          {data?.name || `${partyLabel} #${partyId}`}
        </Typography>
      </Breadcrumbs>

      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        justifyContent="space-between"
        alignItems={{ xs: 'stretch', sm: 'center' }}
        spacing={1.5}
        sx={{ mb: 2.5 }}
      >
        <Stack direction="row" spacing={1.5} alignItems="center">
          <Button
            variant="outlined"
            startIcon={<IconArrowRight size={17} />}
            onClick={() => navigate(listPath)}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            العودة للقائمة
          </Button>
          <Box>
            <Typography variant="h2" sx={{ fontWeight: 850 }}>
              {data?.name || `حساب ${partyLabel}`}
            </Typography>
            <Typography variant="body2" color="text.secondary">
              ملخص الحساب المجمع والمشروعات المرتبطة — اختر مشروعًا لفتح الحساب التفصيلي والعمليات المالية
            </Typography>
          </Box>
        </Stack>
        <Button
          variant="outlined"
          startIcon={<IconRefresh size={16} />}
          onClick={() => void load()}
          sx={{ borderRadius: 2, fontWeight: 700 }}
        >
          تحديث
        </Button>
      </Stack>

      {error && (
        <Alert
          severity="error"
          sx={{ mb: 2, borderRadius: 2 }}
          action={
            <Button color="inherit" size="small" onClick={() => navigate(listPath)}>
              العودة إلى {listLabel}
            </Button>
          }
        >
          {error}
        </Alert>
      )}

      {data && (
        <Box sx={{ mb: 2.5 }}>
          <PartyAccountSummaries summaries={data.summary} showRestricted={isSupplier} />
        </Box>
      )}

      <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden' }}>
        <Box sx={{ p: 2, borderBottom: 1, borderColor: 'divider', bgcolor: 'action.hover' }}>
          <Stack direction={{ xs: 'column', sm: 'row' }} spacing={1.25} alignItems={{ xs: 'stretch', sm: 'center' }}>
            <Box sx={{ flex: 1 }}>
              <TextField
                fullWidth
                size="small"
                placeholder="ابحث باسم المشروع..."
                value={searchInput}
                onChange={(e) => setSearchInput(e.target.value)}
                sx={{ bgcolor: 'background.paper', borderRadius: 1 }}
                InputProps={{
                  startAdornment: (
                    <InputAdornment position="start">
                      <IconSearch size={17} />
                    </InputAdornment>
                  )
                }}
              />
            </Box>
            <FormControl size="small" sx={{ minWidth: { xs: '100%', sm: 170 }, bgcolor: 'background.paper', borderRadius: 1 }}>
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
            {data && (
              <Chip
                icon={<IconBuilding size={15} />}
                label={`إجمالي المشروعات: ${data.totalItems}`}
                variant="outlined"
                color="primary"
                sx={{ fontWeight: 700 }}
              />
            )}
          </Stack>
        </Box>

        {loading ? (
          <Stack spacing={1.5} sx={{ p: 2 }}>
            {[0, 1, 2, 3].map((i) => (
              <Skeleton key={i} variant="rounded" height={56} />
            ))}
          </Stack>
        ) : !data || data.items.length === 0 ? (
          <Typography color="text.secondary" sx={{ py: 5, textAlign: 'center' }}>
            لا توجد مشروعات مرتبطة مطابقة لخيارات البحث الحالية.
          </Typography>
        ) : downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {data.items.map((proj) => (
              <Card key={proj.projectId} variant="outlined" sx={{ borderRadius: 2.5 }}>
                <CardContent sx={{ p: 1.75, '&:last-child': { pb: 1.75 } }}>
                  <Stack spacing={1.25}>
                    <Stack direction="row" spacing={1} alignItems="center">
                      <IconBuilding size={18} />
                      <Typography variant="subtitle1" sx={{ fontWeight: 800 }}>
                        {proj.name}
                      </Typography>
                    </Stack>
                    {proj.balances.map((b) => (
                      <Box key={b.currency} sx={{ p: 1, borderRadius: 1.5, bgcolor: 'action.hover' }}>
                        <Typography variant="caption" sx={{ fontWeight: 800, color: 'primary.main', display: 'block', mb: 0.5 }}>
                          {b.currency}
                        </Typography>
                        <Grid container spacing={1}>
                          <Grid size={4}>
                            <Typography variant="caption" color="text.secondary" display="block">
                              المستحق
                            </Typography>
                            <Typography variant="body2" fontWeight={800} sx={{ fontVariantNumeric: 'tabular-nums' }}>
                              {formatPartyMoney(b.obligations, b.currency)}
                            </Typography>
                          </Grid>
                          <Grid size={4}>
                            <Typography variant="caption" color="text.secondary" display="block">
                              التسويات
                            </Typography>
                            <Typography variant="body2" fontWeight={800} color="success.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                              {formatPartyMoney(b.effectivePaid, b.currency)}
                            </Typography>
                          </Grid>
                          <Grid size={4}>
                            <Typography variant="caption" color="text.secondary" display="block">
                              المتبقي
                            </Typography>
                            <Typography
                              variant="body2"
                              fontWeight={800}
                              color={b.outstandingLiability > 0 ? 'error.main' : 'primary.main'}
                              sx={{ fontVariantNumeric: 'tabular-nums' }}
                            >
                              {formatPartyMoney(b.outstandingLiability, b.currency)}
                            </Typography>
                          </Grid>
                          {isSupplier && b.restrictedAdvanceBalance > 0 && (
                            <Grid size={6}>
                              <Typography variant="caption" color="warning.dark" display="block">
                                الرصيد المقيد
                              </Typography>
                              <Typography variant="body2" fontWeight={800} color="warning.dark" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                {formatPartyMoney(b.restrictedAdvanceBalance, b.currency)}
                              </Typography>
                            </Grid>
                          )}
                          {b.availableCredit > 0 && (
                            <Grid size={6}>
                              <Typography variant="caption" color="info.main" display="block">
                                الرصيد الدائن المتاح
                              </Typography>
                              <Typography variant="body2" fontWeight={800} color="info.main" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                                {formatPartyMoney(b.availableCredit, b.currency)}
                              </Typography>
                            </Grid>
                          )}
                        </Grid>
                      </Box>
                    ))}
                    <Button
                      fullWidth
                      variant="contained"
                      size="small"
                      onClick={() => openProjectAccount(proj.projectId)}
                      sx={{ borderRadius: 2, fontWeight: 700 }}
                    >
                      فتح حساب المشروع
                    </Button>
                  </Stack>
                </CardContent>
              </Card>
            ))}
          </Stack>
        ) : (
          <TableContainer sx={{ overflowX: 'auto' }}>
            <Table size="small">
              <TableHead>
                <TableRow>
                  <TableCell sx={{ fontWeight: 800 }}>
                    <TableSortLabel active={sort === 'name'} direction={sort === 'name' ? direction : 'asc'} onClick={() => handleSort('name')}>
                      المشروع
                    </TableSortLabel>
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    إجمالي المستحق
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    إجمالي التسويات
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الرصيد المتبقي
                  </TableCell>
                  {isSupplier && (
                    <TableCell align="right" sx={{ fontWeight: 800 }}>
                      الرصيد المقيد (حجوزات)
                    </TableCell>
                  )}
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الرصيد الدائن المتاح
                  </TableCell>
                  <TableCell align="center" sx={{ fontWeight: 800 }}>
                    الإجراء
                  </TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {data.items.map((proj) => (
                  <TableRow
                    key={proj.projectId}
                    hover
                    sx={{ cursor: 'pointer' }}
                    onClick={() => openProjectAccount(proj.projectId)}
                  >
                    <TableCell>
                      <Stack direction="row" spacing={1} alignItems="center">
                        <IconBuilding size={17} />
                        <Typography variant="body2" sx={{ fontWeight: 800 }}>
                          {proj.name}
                        </Typography>
                      </Stack>
                    </TableCell>
                    <TableCell align="right">{renderCurrencyColumn(proj.balances, (b) => b.obligations)}</TableCell>
                    <TableCell align="right">
                      {renderCurrencyColumn(proj.balances, (b) => b.effectivePaid, () => 'success.main')}
                    </TableCell>
                    <TableCell align="right">
                      {renderCurrencyColumn(proj.balances, (b) => b.outstandingLiability, (v) => (v > 0 ? 'error.main' : 'primary.main'))}
                    </TableCell>
                    {isSupplier && (
                      <TableCell align="right">
                        {renderCurrencyColumn(proj.balances, (b) => b.restrictedAdvanceBalance, (v) => (v > 0 ? 'warning.dark' : 'text.secondary'))}
                      </TableCell>
                    )}
                    <TableCell align="right">
                      {renderCurrencyColumn(proj.balances, (b) => b.availableCredit, (v) => (v > 0 ? 'info.main' : 'text.secondary'))}
                    </TableCell>
                    <TableCell align="center" onClick={(e) => e.stopPropagation()}>
                      <Button
                        size="small"
                        variant="contained"
                        onClick={() => openProjectAccount(proj.projectId)}
                        sx={{ borderRadius: 2, fontWeight: 700 }}
                      >
                        فتح حساب المشروع
                      </Button>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </TableContainer>
        )}

        {data && (
          <TablePagination
            component="div"
            count={data.totalItems}
            page={page}
            onPageChange={(_, nextPage) => setPage(nextPage)}
            rowsPerPage={pageSize}
            onRowsPerPageChange={(e) => {
              setPageSize(Number(e.target.value));
              setPage(0);
            }}
            rowsPerPageOptions={[10, 25, 50, 100]}
            labelRowsPerPage="مشروعات في الصفحة:"
            labelDisplayedRows={({ from, to, count }) => `${from}–${to} من ${count}`}
          />
        )}
      </MainCard>
    </Box>
  );
}
