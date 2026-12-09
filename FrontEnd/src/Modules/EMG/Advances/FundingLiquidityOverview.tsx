import { useState } from 'react';
import { Link } from 'react-router-dom';
import {
  Alert,
  Box,
  Button,
  Chip,
  Collapse,
  Divider,
  Grid,
  Stack,
  Typography,
  useTheme
} from '@mui/material';
import {
  IconAlertTriangle,
  IconBuildingBank,
  IconCash,
  IconChevronDown,
  IconChevronUp,
  IconClipboardList,
  IconFileInvoice,
  IconReceipt,
  IconTruckDelivery,
  IconUserCheck,
  IconWallet
} from '@tabler/icons-react';
import MainCard from 'ui-component/cards/MainCard';
import { EmgAdvanceCurrencyTotal, EmgAdvanceLiquidityDetail } from 'api/emg';
import { formatEmgMoney } from 'utils/emgFormatting';

type Props = {
  totals: EmgAdvanceCurrencyTotal[];
  warnings?: string[];
  projectId?: number | null;
  custodianNames?: Record<string, string>;
  compact?: boolean;
};

type MetricItem = {
  label: string;
  value: number | null | undefined;
  highlight?: 'primary' | 'secondary' | 'success' | 'warning' | 'error';
  hint?: string;
};

function currencyUnit(currency: string) {
  return currency === 'EGP' ? 'ج.م' : currency;
}

function formatCanonicalValue(value: number | null | undefined, currency: string) {
  if (value === null || value === undefined || !Number.isFinite(value)) return 'غير محدد';
  return formatEmgMoney(value, currencyUnit(currency));
}

function MetricTile({ item, currency }: { item: MetricItem; currency: string }) {
  const isUnknown = item.value === null || item.value === undefined || !Number.isFinite(item.value);
  const valueColor = isUnknown
    ? 'text.secondary'
    : item.highlight === 'error'
      ? 'error.main'
      : item.highlight === 'success'
        ? 'success.main'
        : item.highlight === 'warning'
          ? 'warning.dark'
          : item.highlight === 'secondary'
            ? 'secondary.main'
            : item.highlight === 'primary'
              ? 'primary.main'
              : 'text.primary';

  return (
    <Box
      sx={{
        p: 1.35,
        borderRadius: 2,
        border: '1px solid',
        borderColor: 'divider',
        bgcolor: 'background.default',
        height: '100%',
        minWidth: 0,
        display: 'flex',
        flexDirection: 'column',
        justifyContent: 'space-between',
        gap: 0.5
      }}
    >
      <Typography
        variant="caption"
        color="text.secondary"
        sx={{ fontWeight: 700, lineHeight: 1.35, overflowWrap: 'anywhere' }}
      >
        {item.label}
      </Typography>
      <Typography
        variant="subtitle1"
        sx={{
          fontWeight: 850,
          color: valueColor,
          fontVariantNumeric: 'tabular-nums',
          lineHeight: 1.3,
          overflowWrap: 'anywhere'
        }}
      >
        {formatCanonicalValue(item.value, currency)}
      </Typography>
      {item.hint && (
        <Typography variant="caption" color="text.secondary" sx={{ fontSize: '0.7rem', lineHeight: 1.3 }}>
          {item.hint}
        </Typography>
      )}
    </Box>
  );
}

function SectionBlock({
  title,
  icon,
  accent,
  note,
  metrics,
  currency,
  children
}: {
  title: string;
  icon: React.ReactNode;
  accent: string;
  note?: string;
  metrics: MetricItem[];
  currency: string;
  children?: React.ReactNode;
}) {
  return (
    <Box
      sx={{
        p: { xs: 1.5, sm: 2 },
        borderRadius: 2.5,
        border: '1px solid',
        borderColor: 'divider',
        borderTop: `3px solid ${accent}`,
        bgcolor: 'background.paper',
        minWidth: 0
      }}
    >
      <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: note ? 0.75 : 1.5 }}>
        <Box
          sx={{
            width: 30,
            height: 30,
            borderRadius: 1.5,
            display: 'grid',
            placeItems: 'center',
            bgcolor: `${accent}1a`,
            color: accent,
            flexShrink: 0
          }}
        >
          {icon}
        </Box>
        <Typography variant="subtitle1" sx={{ fontWeight: 850, lineHeight: 1.25 }}>
          {title}
        </Typography>
      </Stack>
      {note && (
        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mb: 1.25, lineHeight: 1.4 }}>
          {note}
        </Typography>
      )}
      <Grid container spacing={1.25}>
        {metrics.map((item) => (
          <Grid key={item.label} size={{ xs: 12, sm: 6, md: 4 }}>
            <MetricTile item={item} currency={currency} />
          </Grid>
        ))}
      </Grid>
      {children}
    </Box>
  );
}

function CurrencyLiquidityPanel({
  total,
  projectId,
  custodianNames,
  compact
}: {
  total: EmgAdvanceCurrencyTotal;
  projectId?: number | null;
  custodianNames?: Record<string, string>;
  compact?: boolean;
}) {
  const theme = useTheme();
  const [expanded, setExpanded] = useState(!compact);
  const liq: EmgAdvanceLiquidityDetail | null | undefined = total.liquidity;
  if (!liq) return null;

  const engineerEntries = Object.entries(liq.engineerCustodyPositions ?? {});
  const cur = total.currency;

  const fundingMetrics: MetricItem[] = [
    { label: 'إجمالي تمويل المالك', value: liq.recognizedOwnerFunding, highlight: 'secondary' },
    { label: 'الدفعات المستلمة بالمكتب', value: liq.officeReceipts },
    { label: 'الدفعات المستلمة بعهدة المهندسين', value: liq.engineerReceipts },
    { label: 'الدفعات المباشرة من المالك', value: liq.directOwnerSettlements },
    { label: 'الدفعات غير محددة المستلم', value: liq.unattributedReceipts, highlight: liq.unattributedReceipts > 0 ? 'warning' : undefined }
  ];

  const allocationMetrics: MetricItem[] = [
    { label: 'إجمالي التخصيصات الفعالة', value: liq.activeAllocations, highlight: 'primary' },
    {
      label: 'التمويل المتاح للتخصيص',
      value: liq.unallocatedReceiptCapacity,
      highlight: 'primary',
      hint: 'سعة إيصالات غير مخصصة (ليست نقدية فعلية)'
    }
  ];

  const custodyMetrics: MetricItem[] = [
    { label: 'الرصيد النقدي الفعلي بالمكتب', value: liq.officeCash, highlight: liq.officeCash < 0 ? 'error' : 'success' },
    { label: 'أرصدة عهد المهندسين', value: liq.engineerCash, highlight: liq.engineerCash < 0 ? 'error' : 'primary' },
    { label: 'إجمالي العهدة النقدية المؤكدة', value: liq.combinedConfirmedCustody, highlight: liq.combinedConfirmedCustody < 0 ? 'error' : 'success' },
    { label: 'المدفوعات النقدية الفعلية', value: liq.actualOutgoingPayments },
    { label: 'المبالغ المستردة', value: liq.totalActualCustodyRefunds },
    { label: 'صافي المصروفات النقدية', value: liq.netActualCustodyExpenditure }
  ];

  const obligationsMetrics: MetricItem[] = [
    { label: 'إجمالي الأعمال', value: liq.recognizedWorks, highlight: 'primary' },
    { label: 'التسويات المالية الفعلية', value: liq.effectiveSettlements },
    { label: 'الالتزامات المتبقية للموردين', value: liq.outstandingSupplierObligations, highlight: (liq.outstandingSupplierObligations ?? 0) > 0 ? 'warning' : undefined },
    { label: 'الالتزامات المتبقية للمقاولين', value: liq.outstandingContractorObligations, highlight: (liq.outstandingContractorObligations ?? 0) > 0 ? 'warning' : undefined },
    { label: 'الأرصدة الدائنة غير المقيدة', value: liq.unrestrictedPartyCredit, hint: 'رصيد دائن متاح لدى الموردين/المقاولين' },
    { label: 'الرصيد المقيد لحجوزات المواد', value: liq.restrictedMaterialReservationBalance, hint: 'مقيد لحجوزات الخامات وغير مخصوم مرتين من النقدية' }
  ];

  const ownerFeesMetrics: MetricItem[] = [
    {
      label: 'رصيد حساب المالك',
      value: liq.clientAccountingBalance,
      highlight: liq.clientAccountingBalance == null ? undefined : liq.clientAccountingBalance < 0 ? 'error' : 'success',
      hint: 'رصيد محاسبي وليس نقدية فعلية'
    },
    { label: 'أتعاب المكتب المستحقة', value: liq.officeFeeEntitlement },
    { label: 'أتعاب المكتب المدفوعة', value: liq.officeFeePayments, highlight: 'success' }
  ];

  return (
    <MainCard
      sx={{ borderRadius: 3, mb: 2.5 }}
      title={
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="h4" sx={{ fontWeight: 850 }}>
            ملخص التمويل والسيولة
          </Typography>
          <Chip size="small" label={cur} color={cur === 'USD' ? 'secondary' : 'primary'} sx={{ fontWeight: 800 }} />
          {liq.historicalFundingUnknown && (
            <Chip size="small" icon={<IconAlertTriangle size={14} />} label="بيانات تاريخية غير مكتملة" color="warning" variant="outlined" sx={{ fontWeight: 700 }} />
          )}
        </Stack>
      }
      secondary={
        compact ? (
          <Button
            size="small"
            variant="outlined"
            onClick={() => setExpanded((prev) => !prev)}
            endIcon={expanded ? <IconChevronUp size={16} /> : <IconChevronDown size={16} />}
            sx={{ borderRadius: 2, fontWeight: 700 }}
          >
            {expanded ? 'إخفاء التفاصيل' : 'عرض تفاصيل السيولة'}
          </Button>
        ) : undefined
      }
    >
      {compact && !expanded && (
        <Grid container spacing={1.25} sx={{ mb: 1.5 }}>
          {[
            { label: 'إجمالي تمويل المالك', value: liq.recognizedOwnerFunding, highlight: 'secondary' as const },
            { label: 'إجمالي العهدة النقدية المؤكدة', value: liq.combinedConfirmedCustody, highlight: (liq.combinedConfirmedCustody < 0 ? 'error' : 'success') as 'error' | 'success' },
            { label: 'إجمالي التخصيصات الفعالة', value: liq.activeAllocations, highlight: 'primary' as const },
            { label: 'التمويل المتاح للتخصيص', value: liq.unallocatedReceiptCapacity, highlight: 'primary' as const }
          ].map((item) => (
            <Grid key={item.label} size={{ xs: 12, sm: 6, md: 3 }}>
              <MetricTile item={item} currency={cur} />
            </Grid>
          ))}
        </Grid>
      )}

      <Collapse in={expanded} unmountOnExit={compact}>
        <Stack spacing={2}>
          {liq.warnings.map((w) => (
            <Alert key={w} severity="warning" sx={{ borderRadius: 2 }}>
              {w}
            </Alert>
          ))}

          <SectionBlock
            title="التمويل"
            icon={<IconCash size={18} />}
            accent={theme.palette.secondary.main}
            metrics={fundingMetrics}
            currency={cur}
          />

          <SectionBlock
            title="التخصيصات التمويلية"
            icon={<IconReceipt size={18} />}
            accent={theme.palette.primary.main}
            note="التخصيص التمويلي ينسب التمويل لبنود المشروع أو مستهدفاته ولا يُعد دفعة جديدة أو حركة نقدية إضافية."
            metrics={allocationMetrics}
            currency={cur}
          />

          <SectionBlock
            title="العهدة والسيولة"
            icon={<IconWallet size={18} />}
            accent={theme.palette.success.main}
            note="الأرصدة النقدية الفعلية محسوبة من حركات العهدة المؤكدة على الخادم."
            metrics={custodyMetrics}
            currency={cur}
          >
            {engineerEntries.length > 0 && (
              <Box sx={{ mt: 1.5 }}>
                <Divider sx={{ mb: 1.25 }} />
                <Stack direction="row" spacing={0.75} alignItems="center" sx={{ mb: 1 }}>
                  <IconUserCheck size={16} />
                  <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
                    تفصيل أرصدة عهد المهندسين ({engineerEntries.length})
                  </Typography>
                </Stack>
                <Grid container spacing={1}>
                  {engineerEntries.map(([custodianId, balance]) => (
                    <Grid key={custodianId} size={{ xs: 12, sm: 6, md: 4 }}>
                      <Box
                        sx={{
                          px: 1.35,
                          py: 1,
                          borderRadius: 2,
                          border: '1px solid',
                          borderColor: 'divider',
                          bgcolor: 'background.default',
                          display: 'flex',
                          justifyContent: 'space-between',
                          alignItems: 'center',
                          gap: 1
                        }}
                      >
                        <Typography variant="body2" sx={{ fontWeight: 700, minWidth: 0 }} noWrap>
                          {custodianNames?.[custodianId] || `مهندس #${custodianId}`}
                        </Typography>
                        <Typography
                          variant="body2"
                          sx={{
                            fontWeight: 850,
                            fontVariantNumeric: 'tabular-nums',
                            color: balance < 0 ? 'error.main' : 'primary.main',
                            whiteSpace: 'nowrap'
                          }}
                        >
                          {formatCanonicalValue(balance, cur)}
                        </Typography>
                      </Box>
                    </Grid>
                  ))}
                </Grid>
              </Box>
            )}
          </SectionBlock>

          <SectionBlock
            title="الالتزامات والتسويات"
            icon={<IconFileInvoice size={18} />}
            accent={theme.palette.warning.main}
            note="التسويات المالية الفعلية منفصلة عن التدفق النقدي الفعلي؛ والرصيد المقيد لحجوزات المواد مستقل عن الأرصدة الدائنة غير المقيدة."
            metrics={obligationsMetrics}
            currency={cur}
          />

          <SectionBlock
            title="حساب المالك وأتعاب المكتب"
            icon={<IconBuildingBank size={18} />}
            accent={theme.palette.info.main}
            note="رصيد حساب المالك رصيد محاسبي للمقارنة بين التمويل والأعمال وليس نقدية فعلية بالمكتب."
            metrics={ownerFeesMetrics}
            currency={cur}
          />

          <Divider />
          <Stack direction="row" spacing={1} flexWrap="wrap" useFlexGap alignItems="center">
            <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 800 }}>
              روابط الحركات المرتبطة:
            </Typography>
            {projectId ? (
              <>
                <Button component={Link} to={`/emg/projects/${projectId}/advances`} size="small" variant="outlined" startIcon={<IconCash size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
                  الدفعات والتخصيصات
                </Button>
                <Button component={Link} to={`/emg/projects/${projectId}/movements`} size="small" variant="outlined" startIcon={<IconClipboardList size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
                  حركات الموقع اليومية
                </Button>
                <Button component={Link} to={`/emg/projects/${projectId}`} size="small" variant="outlined" startIcon={<IconWallet size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
                  العهد وأتعاب المكتب
                </Button>
                <Button component={Link} to={`/emg/reports/${projectId}`} size="small" variant="outlined" startIcon={<IconFileInvoice size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
                  كشف الحساب النهائي
                </Button>
              </>
            ) : null}
            <Button component={Link} to="/emg/suppliers" size="small" variant="outlined" color="secondary" startIcon={<IconTruckDelivery size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
              حسابات الموردين وحجوزات المواد
            </Button>
            <Button component={Link} to="/emg/contractor-statements" size="small" variant="outlined" color="secondary" startIcon={<IconFileInvoice size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
              كشوف المقاولين
            </Button>
          </Stack>
        </Stack>
      </Collapse>
    </MainCard>
  );
}

export default function FundingLiquidityOverview({ totals, warnings = [], projectId, custodianNames, compact = false }: Props) {
  const liquidityTotals = totals.filter((t) => Boolean(t.liquidity));
  const extraWarnings = warnings.filter(
    (w) => !liquidityTotals.some((t) => t.liquidity?.warnings?.includes(w))
  );

  if (liquidityTotals.length === 0 && extraWarnings.length === 0) return null;

  return (
    <Box sx={{ mt: compact ? 2 : 0 }}>
      {extraWarnings.map((w) => (
        <Alert key={w} severity="warning" sx={{ mb: 1.5, borderRadius: 2 }}>
          {w}
        </Alert>
      ))}
      {liquidityTotals.map((total) => (
        <CurrencyLiquidityPanel
          key={total.currency}
          total={total}
          projectId={projectId}
          custodianNames={custodianNames}
          compact={compact}
        />
      ))}
    </Box>
  );
}
