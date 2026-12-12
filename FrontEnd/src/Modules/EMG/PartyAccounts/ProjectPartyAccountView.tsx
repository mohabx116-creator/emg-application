import { ReactNode, useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link as RouterLink, useNavigate, useSearchParams } from 'react-router-dom';
import {
  Alert,
  Box,
  Breadcrumbs,
  Button,
  Card,
  CardContent,
  Chip,
  Dialog,
  DialogActions,
  DialogContent,
  DialogTitle,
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
import { IconArrowRight, IconCash, IconDownload, IconRefresh, IconTrash } from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import ConfirmDialog from 'ui-component/emg/ConfirmDialog';
import AttachmentGallery from 'ui-component/emg/AttachmentGallery';
import useAuth from 'hooks/useAuth';
import { hasPermission } from '../roleAccess';
import { invalidateEmgFinancialCaches } from 'hooks/useEmgData';
import {
  deleteEmgTransaction,
  downloadEmgProjectPartyAccountXlsx,
  getEmgProjectPartyAccount,
  type EmgPartyKind,
  type EmgPartyTransactionRow,
  type EmgProjectPartyAccount
} from 'api/emg';
import PartyAccountSummaries from './PartyAccountSummaries';
import UnifiedPartySettlementDialog from './UnifiedPartySettlementDialog';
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
  const { user } = useAuth();
  const canCancel = hasPermission(user, 'transactions.cancel');
  const canPay = hasPermission(user, 'suppliers.payments-create');
  const [settleOpen, setSettleOpen] = useState(false);
  const [selectedRow, setSelectedRow] = useState<EmgPartyTransactionRow | null>(null);
  const [pendingCancelRow, setPendingCancelRow] = useState<{ entityType: string; entityId: number } | null>(null);
  const [cancelling, setCancelling] = useState(false);
  const [searchParams, setSearchParams] = useSearchParams();
  const theme = useTheme();
  const downMD = useMediaQuery(theme.breakpoints.down('md'));
  const focusSourceType = searchParams.get('sourceEntityType')?.trim().toLowerCase() || '';
  const focusSourceId = Number(searchParams.get('sourceEntityId') || 0) || null;
  const focusInvoiceId = Number(searchParams.get('invoiceId') || 0) || null;
  const focusSupplyId = Number(searchParams.get('supplyId') || 0) || null;
  const focusCurrency = searchParams.get('currency')?.trim().toUpperCase() || '';
  const hasFocusedTarget = Boolean((focusSourceType && focusSourceId) || focusInvoiceId || focusSupplyId);
  const [focusOnly, setFocusOnly] = useState(false);
  const highlightedRowRef = useRef<HTMLDivElement | HTMLTableRowElement | null>(null);
  const isSupplier = kind === 'supplier';
  const listPath = isSupplier ? '/emg/parties?tab=suppliers' : '/emg/parties?tab=contractors';
  const listLabel = isSupplier ? 'الموردون' : 'المقاولون';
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
    setCurrency(focusCurrency);
    setCategory('');
    setPage(0);
    setFocusOnly(false);
    setInternalTab('ledger');
  }, [kind, partyId, projectId, onAccountLoaded]);

  const isRowFocused = useCallback(
    (row: EmgProjectPartyAccount['items'][number]) => {
      if (!hasFocusedTarget) return false;
      const t = (row.sourceType || '').toLowerCase();
      if (focusInvoiceId && (t === 'supplier-invoice' || t === 'invoice') && row.sourceId === focusInvoiceId) return true;
      if (focusSupplyId && (t === 'supplier-supply' || t === 'supply') && row.sourceId === focusSupplyId) return true;
      if (focusSourceType && focusSourceId && t === focusSourceType && row.sourceId === focusSourceId) return true;
      return false;
    },
    [hasFocusedTarget, focusInvoiceId, focusSupplyId, focusSourceType, focusSourceId]
  );

  const displayedItems = useMemo(() => {
    const items = account && account.partyId === partyId && account.projectId === projectId ? account.items : [];
    if (!focusOnly || !hasFocusedTarget) return items;
    const matched = items.filter(isRowFocused);
    return matched.length > 0 ? matched : items;
  }, [account, partyId, projectId, focusOnly, hasFocusedTarget, isRowFocused]);

  useEffect(() => {
    if (!hasFocusedTarget || loading || !highlightedRowRef.current) return;
    highlightedRowRef.current.scrollIntoView({ behavior: 'smooth', block: 'center' });
  }, [hasFocusedTarget, loading, displayedItems.length]);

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
          {canPay && validAccount && validAccount.current.some((c) => c.outstandingLiability > 0) && (
            <Button
              variant="contained"
              color="success"
              size="small"
              startIcon={<IconCash size={17} />}
              onClick={() => setSettleOpen(true)}
              sx={{ borderRadius: 2, fontWeight: 800 }}
            >
              دفع المستحقات
            </Button>
          )}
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
          {validAccount.availableProjectLiquidity && validAccount.availableProjectLiquidity.length > 0 && (
            <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap sx={{ mt: 1.25 }}>
              {validAccount.availableProjectLiquidity.map((liq) => (
                <Chip
                  key={liq.currency}
                  size="small"
                  color={liq.availableLiquidity > 0 ? 'success' : 'error'}
                  variant="outlined"
                  label={`المتاح للصرف بالمشروع (${liq.currency}): ${formatPartyMoney(liq.availableLiquidity, liq.currency)}`}
                  sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}
                />
              ))}
            </Stack>
          )}
          {validAccount.sectionBreakdown && validAccount.sectionBreakdown.length > 0 && (
            <MainCard title="توزيع الأعمال حسب القسم" sx={{ borderRadius: 3, mt: 2 }}>
              <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                {validAccount.sectionBreakdown.map((sec) => (
                  <Chip
                    key={`${sec.section}-${sec.currency}`}
                    variant="outlined"
                    color="primary"
                    label={`${sec.section}: ${formatPartyMoney(sec.totalWorks, sec.currency)} (${sec.count})`}
                    sx={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}
                  />
                ))}
              </Stack>
            </MainCard>
          )}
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
                <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ mb: 1.5 }}>
                  {[
                    { value: '', label: 'الكل' },
                    { value: 'obligations', label: 'الأعمال' },
                    { value: 'payments', label: 'المدفوعات' }
                  ].map((pill) => (
                    <Chip
                      key={pill.value || 'all'}
                      label={pill.label}
                      clickable
                      color={category === pill.value ? 'primary' : 'default'}
                      variant={category === pill.value ? 'filled' : 'outlined'}
                      onClick={() => {
                        setCategory(pill.value);
                        setPage(0);
                      }}
                      sx={{ fontWeight: 800 }}
                    />
                  ))}
                </Stack>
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
                  {hasFocusedTarget && (
                    <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
                      <Chip
                        size="small"
                        color="primary"
                        label={`تم تحديد الحركة: ${PARTY_SOURCE_TYPE_LABELS[focusSourceType] || focusSourceType || (focusInvoiceId ? 'فاتورة' : 'توريدة')} #${focusInvoiceId || focusSupplyId || focusSourceId}`}
                        sx={{ fontWeight: 700 }}
                      />
                      <Button size="small" variant={focusOnly ? 'contained' : 'outlined'} onClick={() => setFocusOnly((v) => !v)}>
                        {focusOnly ? 'عرض كل الحركات' : 'عرض الحركة المحددة فقط'}
                      </Button>
                      <Button
                        size="small"
                        variant="text"
                        onClick={() => {
                          setFocusOnly(false);
                          const next = new URLSearchParams(searchParams);
                          next.delete('sourceEntityType');
                          next.delete('sourceEntityId');
                          next.delete('invoiceId');
                          next.delete('supplyId');
                          setSearchParams(next, { replace: true });
                        }}
                      >
                        إلغاء التمييز
                      </Button>
                    </Stack>
                  )}
                </Stack>
              </Box>

              {loading ? (
                <Stack spacing={1.25} sx={{ p: 2 }}>
                  {[0, 1, 2, 3].map((i) => (
                    <Skeleton key={i} variant="rounded" height={50} />
                  ))}
                </Stack>
              ) : !validAccount || displayedItems.length === 0 ? (
                <Typography color="text.secondary" sx={{ py: 4, textAlign: 'center' }}>
                  لا توجد حركات مطابقة لنطاق التاريخ أو التصفية المحددة.
                </Typography>
              ) : downMD ? (
                <Stack spacing={1.25} sx={{ p: 1.5 }}>
                  {displayedItems.map((row, idx) => {
                    const displayOnly = DISPLAY_ONLY_CATEGORIES.has(row.category);
                    const focused = isRowFocused(row);
                    return (
                      <Card
                        key={`${row.sourceType}-${row.sourceId}-${idx}`}
                        ref={focused ? (el) => { highlightedRowRef.current = el; } : undefined}
                        variant="outlined"
                        sx={{
                          borderRadius: 2,
                          ...(focused
                            ? { borderColor: 'primary.main', borderWidth: 2, bgcolor: 'action.selected' }
                            : {})
                        }}
                      >
                        <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
                          <Stack spacing={0.75}>
                            <Stack direction="row" justifyContent="space-between" alignItems="center" gap={1}>
                              <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                                {PARTY_SOURCE_TYPE_LABELS[row.sourceType] || row.sourceType} #{row.sourceId}
                              </Typography>
                              <Stack direction="row" spacing={0.5} alignItems="center">
                                {focused && <Chip size="small" color="primary" label="الحركة المحددة" />}
                                <Chip size="small" label={row.status} variant="outlined" />
                              </Stack>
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
                            {row.status !== 'ملغى' &&
                              canCancel &&
                              ['supplier-invoice', 'supplier-supply', 'contractor-statement', 'site-movement', 'finishing', 'excavation', 'concrete', 'steel', 'supplier-reservation-delivery'].includes(
                                row.sourceType
                              ) && (
                                <Stack direction="row" spacing={0.75} flexWrap="wrap" useFlexGap sx={{ pt: 0.75 }}>
                                  <Button
                                    size="small"
                                    color="error"
                                    variant="outlined"
                                    startIcon={<IconTrash size={14} />}
                                    onClick={(e) => {
                                      e.stopPropagation();
                                      setPendingCancelRow({ entityType: row.sourceType, entityId: row.sourceId });
                                    }}
                                  >
                                    حذف العملية
                                  </Button>
                                </Stack>
                              )}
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
                        <TableCell sx={{ fontWeight: 800 }}>القسم / الفئة</TableCell>
                        <TableCell sx={{ fontWeight: 800 }}>الوصف والمرجع</TableCell>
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
                        <TableCell align="center" sx={{ fontWeight: 800 }}>
                          الإجراءات
                        </TableCell>
                      </TableRow>
                    </TableHead>
                    <TableBody>
                      {displayedItems.map((row, idx) => {
                        const displayOnly = DISPLAY_ONLY_CATEGORIES.has(row.category);
                        const focused = isRowFocused(row);
                        return (
                          <TableRow
                            key={`${row.sourceType}-${row.sourceId}-${idx}`}
                            ref={focused ? (el) => { highlightedRowRef.current = el; } : undefined}
                            hover
                            selected={focused}
                            onClick={() => setSelectedRow(row)}
                            sx={{
                              cursor: 'pointer',
                              ...(focused ? { outline: '2px solid', outlineColor: 'primary.main', bgcolor: 'action.selected' } : {})
                            }}
                          >
                            <TableCell sx={{ whiteSpace: 'nowrap', fontVariantNumeric: 'tabular-nums' }}>
                              {row.effectiveDate || '—'}
                              {focused && (
                                <Chip size="small" color="primary" label="الحركة المحددة" sx={{ display: 'block', mt: 0.5, height: 20, fontSize: '0.68rem' }} />
                              )}
                            </TableCell>
                            <TableCell>
                              <Stack direction="row" spacing={0.5} alignItems="center" flexWrap="wrap" useFlexGap>
                                <Chip size="small" variant="outlined" color={row.obligationEffect > 0 ? 'primary' : 'default'} label={row.section || PARTY_CATEGORY_LABELS[row.category] || row.category} />
                                {displayOnly && <Chip size="small" label="للعرض فقط" color="default" sx={{ height: 20, fontSize: '0.68rem' }} />}
                              </Stack>
                            </TableCell>
                            <TableCell>
                              <Typography variant="body2" sx={{ fontWeight: 700 }}>
                                {row.description || PARTY_SOURCE_TYPE_LABELS[row.sourceType] || row.sourceType}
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
                            <TableCell align="center" sx={{ whiteSpace: 'nowrap' }}>
                              {row.status !== 'ملغى' &&
                              canCancel &&
                              ['supplier-invoice', 'supplier-supply', 'contractor-statement', 'site-movement', 'finishing', 'excavation', 'concrete', 'steel', 'supplier-reservation-delivery'].includes(
                                row.sourceType
                              ) ? (
                                <Button
                                  size="small"
                                  color="error"
                                  startIcon={<IconTrash size={14} />}
                                  onClick={(e) => {
                                    e.stopPropagation();
                                    setPendingCancelRow({ entityType: row.sourceType, entityId: row.sourceId });
                                  }}
                                >
                                  إلغاء
                                </Button>
                              ) : (
                                '—'
                              )}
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

      {validAccount && (
        <UnifiedPartySettlementDialog
          open={settleOpen}
          kind={kind}
          partyId={partyId}
          partyName={validAccount.partyName}
          projectId={projectId}
          projectName={validAccount.projectName}
          balances={validAccount.current}
          projectLiquidity={validAccount.availableProjectLiquidity ?? []}
          onClose={() => setSettleOpen(false)}
          onSettled={() => void load()}
        />
      )}

      <Dialog open={Boolean(selectedRow)} onClose={() => setSelectedRow(null)} fullWidth maxWidth="sm">
        {selectedRow && (
          <>
            <DialogTitle sx={{ fontWeight: 850 }}>
              {selectedRow.description || PARTY_SOURCE_TYPE_LABELS[selectedRow.sourceType] || selectedRow.sourceType}
            </DialogTitle>
            <DialogContent dividers>
              <Stack spacing={1.5}>
                <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap>
                  <Chip size="small" color="primary" label={selectedRow.section || PARTY_CATEGORY_LABELS[selectedRow.category] || selectedRow.category} />
                  <Chip size="small" variant="outlined" label={selectedRow.status} />
                  {selectedRow.effectiveDate && <Chip size="small" variant="outlined" label={selectedRow.effectiveDate} />}
                </Stack>
                <Typography variant="h4" sx={{ fontWeight: 850, fontVariantNumeric: 'tabular-nums' }}>
                  {formatPartyMoney(selectedRow.amount, selectedRow.currency)}
                </Typography>
                {selectedRow.reference && (
                  <Typography variant="body2" color="text.secondary">
                    المرجع: {selectedRow.reference}
                  </Typography>
                )}
                {['site-movement', 'excavation', 'concrete', 'steel', 'finishing', 'supplier-supply', 'supplier-payment', 'contractor-payment', 'supplier-invoice'].includes(selectedRow.sourceType) && (
                  <Box sx={{ mt: 1 }}>
                    <AttachmentGallery entityType={selectedRow.sourceType} entityId={selectedRow.sourceId} />
                  </Box>
                )}
              </Stack>
            </DialogContent>
            <DialogActions>
              {selectedRow.sourceType === 'site-movement' && (
                <Button component={RouterLink} to={`/emg/site-movements/${selectedRow.sourceId}`} variant="outlined">
                  فتح الحركة الأصلية
                </Button>
              )}
              <Button onClick={() => setSelectedRow(null)}>إغلاق</Button>
            </DialogActions>
          </>
        )}
      </Dialog>

      <ConfirmDialog
        open={Boolean(pendingCancelRow)}
        title="حذف العملية"
        message="سيتم حذف العملية ماليًا وعكس جميع آثارها المحاسبية والمدفوعات الأولية المرتبطة بها تلقائيًا مع الاحتفاظ بسجل التدقيق الداخلي."
        confirmLabel="حذف العملية"
        requireReason
        loading={cancelling}
        impactTarget={pendingCancelRow}
        onCancel={() => !cancelling && setPendingCancelRow(null)}
        onConfirm={async (reason, stateVersion) => {
          const target = pendingCancelRow;
          if (!target || !reason?.trim()) return;
          setCancelling(true);
          try {
            await deleteEmgTransaction(target.entityType, target.entityId, reason.trim(), stateVersion);
            setPendingCancelRow(null);
            await invalidateEmgFinancialCaches().catch(() => undefined);
            await load();
          } catch (err) {
            setError(getPartyErrorMessage(err, 'تعذر إلغاء الحركة.'));
          } finally {
            setCancelling(false);
          }
        }}
      />
    </Box>
  );
}
