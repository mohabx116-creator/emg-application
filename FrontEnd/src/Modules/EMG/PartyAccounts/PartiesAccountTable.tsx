import { ReactNode, useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import {
  Alert,
  Avatar,
  Box,
  Button,
  Card,
  CardContent,
  Chip,
  FormControl,
  Grid,
  InputAdornment,
  InputLabel,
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
  Tooltip,
  Typography,
  useMediaQuery,
  useTheme
} from '@mui/material';
import { IconInfoCircle, IconRefresh, IconSearch } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import {
  getEmgPartyAccounts,
  type EmgPartyAccountPage,
  type EmgPartyCurrencySummary,
  type EmgPartyKind
} from 'api/emg';
import { useEmgProjectsCache } from 'hooks/useEmgData';
import PartyAccountSummaries from './PartyAccountSummaries';
import {
  CURRENCY_LABELS,
  CURRENCY_OPTIONS,
  formatPartyMoney,
  getAccountStatusMeta,
  getPartyErrorMessage
} from './partyAccountFormat';

type Props = {
  kind: EmgPartyKind;
  title: string;
  subtitle: string;
  headerActions?: ReactNode;
  refreshTrigger?: number;
  emptyExtra?: ReactNode;
};

function renderMultiCurrencyStack(
  balances: EmgPartyCurrencySummary[],
  selector: (b: EmgPartyCurrencySummary) => number,
  colorResolver?: (val: number) => string | undefined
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
            sx={{
              fontWeight: 700,
              fontVariantNumeric: 'tabular-nums',
              color: colorResolver ? colorResolver(val) : undefined
            }}
          >
            {formatPartyMoney(val, b.currency)}
          </Typography>
        );
      })}
    </Stack>
  );
}

export default function PartiesAccountTable({
  kind,
  title,
  subtitle,
  headerActions,
  refreshTrigger = 0,
  emptyExtra
}: Props) {
  const navigate = useNavigate();
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const { data: projects = [] } = useEmgProjectsCache(true);

  const [searchInput, setSearchInput] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [projectId, setProjectId] = useState<number | ''>('');
  const [currency, setCurrency] = useState('');
  const [sort, setSort] = useState<'name' | 'id'>('name');
  const [direction, setDirection] = useState<'asc' | 'desc'>('asc');
  const [page, setPage] = useState(0); // 0-based for MUI TablePagination
  const [pageSize, setPageSize] = useState(25);

  const [data, setData] = useState<EmgPartyAccountPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState('');

  useEffect(() => {
    const timer = window.setTimeout(() => {
      setDebouncedSearch(searchInput.trim());
      setPage(0);
    }, 250);
    return () => window.clearTimeout(timer);
  }, [searchInput]);

  const load = useCallback(async () => {
    setLoading(true);
    setError('');
    try {
      const result = await getEmgPartyAccounts(kind, {
        search: debouncedSearch || undefined,
        projectId: projectId || undefined,
        currency: currency || undefined,
        page: page + 1,
        pageSize,
        sort,
        direction
      });
      setData(result);
    } catch (err) {
      setError(getPartyErrorMessage(err, kind === 'supplier' ? 'تعذر تحميل حسابات الموردين.' : 'تعذر تحميل حسابات المقاولين.'));
    } finally {
      setLoading(false);
    }
  }, [kind, debouncedSearch, projectId, currency, page, pageSize, sort, direction]);

  useEffect(() => {
    void load();
  }, [load, refreshTrigger]);

  const handleSort = (column: 'name' | 'id') => {
    if (sort === column) {
      setDirection((prev) => (prev === 'asc' ? 'desc' : 'asc'));
    } else {
      setSort(column);
      setDirection('asc');
    }
    setPage(0);
  };

  const openPartyAccount = (partyId: number) => {
    navigate(kind === 'supplier' ? `/emg/suppliers/${partyId}` : `/emg/contractors/${partyId}`);
  };

  const isSupplier = kind === 'supplier';
  const partyNoun = isSupplier ? 'المورد' : 'المقاول';

  return (
    <Box sx={{ pb: 4 }}>
      <Stack
        direction={{ xs: 'column', sm: 'row' }}
        justifyContent="space-between"
        alignItems={{ xs: 'stretch', sm: 'center' }}
        spacing={2}
        sx={{ mb: 2.5 }}
      >
        <Box>
          <Typography variant="h2" sx={{ fontWeight: 850 }}>
            {title}
          </Typography>
          <Typography variant="body2" color="text.secondary" sx={{ mt: 0.35 }}>
            {subtitle}
          </Typography>
        </Box>
        <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
          <Button
            variant="outlined"
            startIcon={<IconRefresh size={16} />}
            onClick={() => void load()}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            تحديث
          </Button>
          {headerActions}
        </Stack>
      </Stack>

      {error && (
        <Alert severity="error" onClose={() => setError('')} sx={{ mb: 2, borderRadius: 2 }}>
          {error}
        </Alert>
      )}

      {data && data.summary.length > 0 && (
        <Box sx={{ mb: 2.5 }}>
          <PartyAccountSummaries summaries={data.summary} showRestricted={isSupplier} compact />
        </Box>
      )}

      <MainCard content={false} sx={{ borderRadius: 3, overflow: 'hidden' }}>
        <Box sx={{ p: 2, borderBottom: 1, borderColor: 'divider', bgcolor: 'action.hover' }}>
          <Stack direction={{ xs: 'column', md: 'row' }} spacing={1.25}>
            <TextField
              size="small"
              placeholder={`ابحث باسم ${partyNoun} أو المشروع...`}
              value={searchInput}
              onChange={(e) => setSearchInput(e.target.value)}
              sx={{ flex: 1, bgcolor: 'background.paper', borderRadius: 1 }}
              InputProps={{
                startAdornment: (
                  <InputAdornment position="start">
                    <IconSearch size={17} />
                  </InputAdornment>
                )
              }}
            />
            <FormControl size="small" sx={{ minWidth: { xs: '100%', md: 200 }, bgcolor: 'background.paper', borderRadius: 1 }}>
              <InputLabel>تصفية حسب المشروع</InputLabel>
              <Select
                value={projectId}
                label="تصفية حسب المشروع"
                onChange={(e) => {
                  setProjectId(e.target.value ? Number(e.target.value) : '');
                  setPage(0);
                }}
              >
                <MenuItem value="">كل المشروعات</MenuItem>
                {projects.map((p) => (
                  <MenuItem key={p.id} value={p.id}>
                    {p.name}
                  </MenuItem>
                ))}
              </Select>
            </FormControl>
            <FormControl size="small" sx={{ minWidth: { xs: '100%', md: 165 }, bgcolor: 'background.paper', borderRadius: 1 }}>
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
          </Stack>
        </Box>

        {loading ? (
          <Stack spacing={1.5} sx={{ p: 2 }}>
            {[0, 1, 2, 3].map((i) => (
              <Skeleton key={i} variant="rounded" height={58} />
            ))}
          </Stack>
        ) : !data || data.items.length === 0 ? (
          <Box sx={{ py: 5, px: 2, textAlign: 'center' }}>
            <Typography color="text.secondary">
              {isSupplier ? 'لا توجد حسابات موردين مطابقة لنطاق التصفية الحالي.' : 'لا توجد حسابات مقاولين مطابقة لنطاق التصفية الحالي.'}
            </Typography>
            {emptyExtra}
          </Box>
        ) : downMD ? (
          <Stack spacing={1.25} sx={{ p: 1.5 }}>
            {data.items.map((row) => {
              const statusMeta = getAccountStatusMeta(row.accountStatus);
              return (
                <Card key={row.partyId} variant="outlined" sx={{ borderRadius: 2.5 }}>
                  <CardContent sx={{ p: 1.75, '&:last-child': { pb: 1.75 } }}>
                    <Stack spacing={1.25}>
                      <Stack direction="row" justifyContent="space-between" alignItems="center" spacing={1}>
                        <Stack direction="row" spacing={1} alignItems="center" minWidth={0}>
                          <Avatar sx={{ width: 32, height: 32, bgcolor: 'primary.light', color: 'primary.dark', fontSize: '0.85rem', fontWeight: 800 }}>
                            {row.name.slice(0, 1)}
                          </Avatar>
                          <Box minWidth={0}>
                            <Typography variant="subtitle1" sx={{ fontWeight: 800 }} noWrap>
                              {row.name}
                            </Typography>
                            <Typography variant="caption" color="text.secondary">
                              {row.authorizedProjectCount} مشروع مرتبط
                            </Typography>
                          </Box>
                        </Stack>
                        <Chip size="small" label={statusMeta.label} color={statusMeta.color} variant="outlined" />
                      </Stack>

                      {row.balances.map((b) => (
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
                                إجمالي التسويات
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
                                  الرصيد المقيد (حجوزات)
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
                        variant="outlined"
                        size="small"
                        onClick={() => openPartyAccount(row.partyId)}
                        sx={{ borderRadius: 2, fontWeight: 700 }}
                      >
                        فتح الحساب
                      </Button>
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
                  <TableCell sx={{ fontWeight: 800 }}>
                    <TableSortLabel active={sort === 'name'} direction={sort === 'name' ? direction : 'asc'} onClick={() => handleSort('name')}>
                      اسم {partyNoun}
                    </TableSortLabel>
                  </TableCell>
                  <TableCell align="center" sx={{ fontWeight: 800 }}>
                    المشروعات
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    إجمالي المستحق
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    <Stack direction="row" spacing={0.5} justifyContent="flex-end" alignItems="center">
                      <span>إجمالي التسويات</span>
                      <Tooltip title="يشمل الدفعات الفعّالة والرصيد الدائن المستخدم واستلامات الحجوزات، ويستبعد المبالغ المستردة — مختلف عن المدفوع النقدي الفعلي.">
                        <Box component="span" sx={{ display: 'inline-flex', color: 'text.secondary', cursor: 'help' }}>
                          <IconInfoCircle size={14} />
                        </Box>
                      </Tooltip>
                    </Stack>
                  </TableCell>
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الرصيد المتبقي
                  </TableCell>
                  {isSupplier && (
                    <TableCell align="right" sx={{ fontWeight: 800 }}>
                      الرصيد المقيد
                    </TableCell>
                  )}
                  <TableCell align="right" sx={{ fontWeight: 800 }}>
                    الرصيد الدائن المتاح
                  </TableCell>
                  <TableCell align="center" sx={{ fontWeight: 800 }}>
                    الحساب
                  </TableCell>
                </TableRow>
              </TableHead>
              <TableBody>
                {data.items.map((row) => {
                  const statusMeta = getAccountStatusMeta(row.accountStatus);
                  return (
                    <TableRow
                      key={row.partyId}
                      hover
                      sx={{ cursor: 'pointer' }}
                      onClick={() => openPartyAccount(row.partyId)}
                    >
                      <TableCell>
                        <Stack direction="row" spacing={1.25} alignItems="center">
                          <Avatar sx={{ width: 32, height: 32, bgcolor: 'primary.light', color: 'primary.dark', fontSize: '0.85rem', fontWeight: 800 }}>
                            {row.name.slice(0, 1)}
                          </Avatar>
                          <Box>
                            <Typography variant="body2" sx={{ fontWeight: 800 }}>
                              {row.name}
                            </Typography>
                            <Chip size="small" label={statusMeta.label} color={statusMeta.color} variant="outlined" sx={{ height: 20, fontSize: '0.7rem', mt: 0.25 }} />
                          </Box>
                        </Stack>
                      </TableCell>
                      <TableCell align="center">
                        <Chip size="small" variant="outlined" label={`${row.authorizedProjectCount} مشروع`} sx={{ fontWeight: 700 }} />
                      </TableCell>
                      <TableCell align="right">{renderMultiCurrencyStack(row.balances, (b) => b.obligations)}</TableCell>
                      <TableCell align="right">
                        {renderMultiCurrencyStack(row.balances, (b) => b.effectivePaid, () => 'success.main')}
                      </TableCell>
                      <TableCell align="right">
                        {renderMultiCurrencyStack(row.balances, (b) => b.outstandingLiability, (v) => (v > 0 ? 'error.main' : 'primary.main'))}
                      </TableCell>
                      {isSupplier && (
                        <TableCell align="right">
                          {renderMultiCurrencyStack(row.balances, (b) => b.restrictedAdvanceBalance, (v) => (v > 0 ? 'warning.dark' : 'text.secondary'))}
                        </TableCell>
                      )}
                      <TableCell align="right">
                        {renderMultiCurrencyStack(row.balances, (b) => b.availableCredit, (v) => (v > 0 ? 'info.main' : 'text.secondary'))}
                      </TableCell>
                      <TableCell align="center" onClick={(e) => e.stopPropagation()}>
                        <Button
                          size="small"
                          variant="outlined"
                          onClick={() => openPartyAccount(row.partyId)}
                          sx={{ borderRadius: 2, fontWeight: 700 }}
                        >
                          فتح الحساب
                        </Button>
                      </TableCell>
                    </TableRow>
                  );
                })}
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
            labelRowsPerPage="صفوف في الصفحة:"
            labelDisplayedRows={({ from, to, count }) => `${from}–${to} من ${count}`}
          />
        )}
      </MainCard>
    </Box>
  );
}
