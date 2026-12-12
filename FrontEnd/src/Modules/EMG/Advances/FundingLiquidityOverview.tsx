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
  IconTruckDelivery,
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
  hideCompactSummary?: boolean;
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
  compact,
  hideCompactSummary
}: {
  total: EmgAdvanceCurrencyTotal;
  projectId?: number | null;
  compact?: boolean;
  hideCompactSummary?: boolean;
}) {
  const theme = useTheme();
  const [expanded, setExpanded] = useState(!compact);
  const liq: EmgAdvanceLiquidityDetail | null | undefined = total.liquidity;
  if (!liq) return null;

  const cur = total.currency;
  const availableLiquidity = liq.officeCash;

  const fundingAndLiquidityMetrics: MetricItem[] = [
    { label: 'إجمالي الدفعات', value: liq.officeReceipts, highlight: 'secondary' },
    { label: 'إجمالي المصروف من الدفعات', value: liq.actualOutgoingPayments },
    { label: 'المبالغ المستردة للمشروع', value: liq.actualRefundsToOffice },
    { label: 'صافي المصروف من الدفعات', value: liq.netActualCustodyExpenditure },
    {
      label: 'المتاح للصرف',
      value: availableLiquidity,
      highlight: availableLiquidity < 0 ? 'error' : 'success',
      hint: 'الرصيد المتاح حاليًا في حساب دفعات المشروع'
    },
    {
      label: 'الدفع المباشر من المالك',
      value: liq.directOwnerSettlements,
      hint: 'مدفوعات دفعها المالك مباشرة (لا تدخل في سيولة المكتب)'
    }
  ];

  const obligationsMetrics: MetricItem[] = [
    { label: 'إجمالي الأعمال', value: liq.recognizedWorks, highlight: 'primary' },
    { label: 'التسويات المالية الفعلية', value: liq.effectiveSettlements },
    { label: 'المتبقي للموردين', value: liq.outstandingSupplierObligations, highlight: (liq.outstandingSupplierObligations ?? 0) > 0 ? 'warning' : undefined },
    { label: 'المتبقي للمقاولين', value: liq.outstandingContractorObligations, highlight: (liq.outstandingContractorObligations ?? 0) > 0 ? 'warning' : undefined },
    { label: 'أرصدة دائنة غير مقيدة', value: liq.unrestrictedPartyCredit, hint: 'رصيد دائن متاح لدى الموردين/المقاولين' },
    { label: 'الرصيد المقيد لحجوزات المواد', value: liq.restrictedMaterialReservationBalance, hint: 'مقيد لحجوزات الخامات وغير مخصوم مرتين من السيولة' }
  ];

  const ownerFeesMetrics: MetricItem[] = [
    {
      label: 'رصيد حساب المالك',
      value: liq.clientAccountingBalance,
      highlight: liq.clientAccountingBalance == null ? undefined : liq.clientAccountingBalance < 0 ? 'error' : 'success',
      hint: 'رصيد محاسبي للمقارنة بين الدفعات والأعمال'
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
      {compact && !expanded && !hideCompactSummary && (
        <Grid container spacing={1.25} sx={{ mb: 1.5 }}>
          {[
            { label: 'إجمالي الدفعات', value: liq.officeReceipts, highlight: 'secondary' as const },
            { label: 'إجمالي المصروف من الدفعات', value: liq.netActualCustodyExpenditure, highlight: 'primary' as const },
            { label: 'المتاح للصرف', value: availableLiquidity, highlight: (availableLiquidity < 0 ? 'error' : 'success') as 'error' | 'success' },
            { label: 'الدفع المباشر من المالك', value: liq.directOwnerSettlements }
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
            title="التمويل والسيولة المتاحة"
            icon={<IconWallet size={18} />}
            accent={theme.palette.success.main}
            note="تُجمع دفعات المالك في رصيد واحد للمشروع لكل عملة، ويتم الصرف مباشرة من السيولة المتاحة دون توزيع يدوي على دفعات محددة."
            metrics={fundingAndLiquidityMetrics}
            currency={cur}
          />

          <SectionBlock
            title="الأعمال والالتزامات"
            icon={<IconFileInvoice size={18} />}
            accent={theme.palette.warning.main}
            note="الرصيد المقيد لحجوزات المواد مستقل عن الأرصدة الدائنة غير المقيدة ولا يُخصم مرتين من السيولة."
            metrics={obligationsMetrics}
            currency={cur}
          />

          <SectionBlock
            title="حساب المالك وأتعاب المكتب"
            icon={<IconBuildingBank size={18} />}
            accent={theme.palette.info.main}
            note="رصيد حساب المالك رصيد محاسبي للمقارنة بين الدفعات والأعمال."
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
                  الدفعات والسيولة
                </Button>
                <Button component={Link} to={`/emg/projects/${projectId}/movements`} size="small" variant="outlined" startIcon={<IconClipboardList size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
                  حركات الموقع اليومية
                </Button>
                <Button component={Link} to={`/emg/projects/${projectId}`} size="small" variant="outlined" startIcon={<IconWallet size={15} />} sx={{ borderRadius: 2, fontWeight: 700 }}>
                  تفاصيل المشروع وأتعاب المكتب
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

export default function FundingLiquidityOverview({ totals, warnings = [], projectId, compact = false, hideCompactSummary = false }: Props) {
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
          compact={compact}
          hideCompactSummary={hideCompactSummary}
        />
      ))}
    </Box>
  );
}
