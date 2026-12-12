import { useMemo, useState } from 'react';
import {
  Box,
  Chip,
  Divider,
  Grid,
  Stack,
  Tab,
  Table,
  TableBody,
  TableCell,
  TableContainer,
  TableHead,
  TableRow,
  Tabs,
  Typography
} from '@mui/material';
import MainCard from 'ui-component/cards/MainCard';
import type { EmgFinalAccount } from 'api/emg';
import { formatEmgMoney } from 'utils/emgFormatting';
import { localizeCategory } from '../reportLabels';

function StatBox({
  label,
  value,
  currency,
  tone = 'default',
  hint
}: {
  label: string;
  value: number;
  currency: string;
  tone?: 'primary' | 'secondary' | 'success' | 'warning' | 'error' | 'default';
  hint?: string;
}) {
  const unit = currency === 'EGP' ? 'ج.م' : currency;
  const color =
    tone === 'primary'
      ? 'primary.main'
      : tone === 'secondary'
        ? 'secondary.main'
        : tone === 'success'
          ? 'success.main'
          : tone === 'warning'
            ? 'warning.dark'
            : tone === 'error'
              ? 'error.main'
              : 'text.primary';

  return (
    <Box
      sx={{
        p: 1.75,
        borderRadius: 2.5,
        border: '1px solid',
        borderColor: 'divider',
        bgcolor: 'background.default',
        height: '100%'
      }}
    >
      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block', mb: 0.5 }}>
        {label}
      </Typography>
      <Typography variant="h4" sx={{ fontWeight: 900, color, fontVariantNumeric: 'tabular-nums' }}>
        {formatEmgMoney(value, unit)}
      </Typography>
      {hint && (
        <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.4 }}>
          {hint}
        </Typography>
      )}
    </Box>
  );
}

export default function CanonicalFinalAccountPanel({ account }: { account: EmgFinalAccount }) {
  const currencies = useMemo(() => account.currencies ?? [], [account.currencies]);
  const [selectedCurrency, setSelectedCurrency] = useState(currencies[0]?.currency ?? 'EGP');

  const activeCurrency = currencies.find((c) => c.currency === selectedCurrency) ?? currencies[0];
  if (!activeCurrency) return null;

  const cur = activeCurrency.currency;
  const unit = cur === 'EGP' ? 'ج.م' : cur;
  const works = activeCurrency.works ?? 0;
  const ownerReceipts = activeCurrency.actualOwnerReceipts ?? 0;
  const directOwner = activeCurrency.directOwnerPayments ?? 0;
  const availableFunding = activeCurrency.availableProjectLiquidity ?? 0;
  const partyLiabilities = activeCurrency.outstandingPartyLiabilities ?? 0;
  const remainingWorksOwner = activeCurrency.remainingOwnerFundingForWorks ?? Number((works - ownerReceipts - directOwner).toFixed(2));
  const officeFee = activeCurrency.officeFee ?? 0;
  const officePaid = activeCurrency.officePayments ?? 0;
  const officeActualPaid = (activeCurrency as any).officeActualPayments ?? officePaid;
  const officeRemaining = (activeCurrency as any).officeOutstandingAfterActual ?? Number((officeFee - officeActualPaid).toFixed(2));
  const finalTotalOwner = activeCurrency.totalRemainingFromOwner ?? Number((remainingWorksOwner + officeRemaining).toFixed(2));

  const sectionsForCurrency = (account.sections ?? []).filter(
    (s) => (s.currency || 'EGP') === cur && (s.works ?? 0) > 0
  );

  return (
    <MainCard
      sx={{ borderRadius: 3, mb: 2.5 }}
      title={
        <Stack direction="row" spacing={1} alignItems="center" flexWrap="wrap" useFlexGap>
          <Typography variant="h3" sx={{ fontWeight: 850 }}>
            كشف الحساب النهائي
          </Typography>
          <Chip size="small" color={cur === 'USD' ? 'secondary' : 'primary'} label={cur} sx={{ fontWeight: 800 }} />
        </Stack>
      }
      secondary={
        currencies.length > 1 ? (
          <Tabs value={cur} onChange={(_, val) => setSelectedCurrency(String(val))} sx={{ minHeight: 36 }}>
            {currencies.map((c) => (
              <Tab key={c.currency} value={c.currency} label={c.currency} sx={{ minHeight: 36, fontWeight: 800 }} />
            ))}
          </Tabs>
        ) : undefined
      }
    >
      <Stack spacing={2.5}>
        {/* 6 Core Canonical Project Financial Cards */}
        <Grid container spacing={1.5}>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <StatBox label="إجمالي الأعمال" value={works} currency={cur} tone="primary" />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <StatBox label="دفعات المشروع" value={ownerReceipts} currency={cur} tone="secondary" />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <StatBox label="مدفوع مباشرة من المالك" value={directOwner} currency={cur} />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <StatBox
              label="المتاح للصرف"
              value={availableFunding}
              currency={cur}
              tone={availableFunding < 0 ? 'error' : 'success'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <StatBox
              label="مستحقات المقاولين والموردين"
              value={partyLiabilities}
              currency={cur}
              tone={partyLiabilities > 0 ? 'warning' : 'success'}
            />
          </Grid>
          <Grid size={{ xs: 12, sm: 6, md: 4 }}>
            <StatBox
              label="المتبقي على المالك للأعمال"
              value={remainingWorksOwner}
              currency={cur}
              tone={remainingWorksOwner > 0 ? 'warning' : remainingWorksOwner < 0 ? 'success' : 'default'}
              hint={remainingWorksOwner > 0 ? 'تمويل متبقي مطلوب من المالك' : remainingWorksOwner < 0 ? 'رصيد تمويل زائد للمالك' : 'متوازن'}
            />
          </Grid>
        </Grid>

        {/* Simple Section Totals Table */}
        {sectionsForCurrency.length > 0 && (
          <Box>
            <Typography variant="subtitle1" sx={{ fontWeight: 800, mb: 1 }}>
              إجماليات الأقسام ({cur})
            </Typography>
            <TableContainer sx={{ border: '1px solid', borderColor: 'divider', borderRadius: 2 }}>
              <Table size="small">
                <TableHead>
                  <TableRow>
                    <TableCell sx={{ fontWeight: 800 }}>القسم</TableCell>
                    <TableCell align="right" sx={{ fontWeight: 800 }}>
                      إجمالي الأعمال
                    </TableCell>
                  </TableRow>
                </TableHead>
                <TableBody>
                  {sectionsForCurrency.map((sec) => (
                    <TableRow key={`${sec.category}-${sec.currency}`}>
                      <TableCell sx={{ fontWeight: 700 }}>{localizeCategory(sec.category)}</TableCell>
                      <TableCell align="right" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                        {formatEmgMoney(sec.works, unit)}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </TableContainer>
          </Box>
        )}

        <Divider />

        {/* Separate Office Fee Section */}
        <Box>
          <Typography variant="subtitle1" sx={{ fontWeight: 800, mb: 1.25 }}>
            حساب أتعاب المكتب (مستقل عن دفعات المشروع)
          </Typography>
          <Grid container spacing={1.5}>
            <Grid size={{ xs: 6, md: 3 }}>
              <Box sx={{ p: 1.5, borderRadius: 2, border: '1px solid', borderColor: 'divider', bgcolor: 'background.default' }}>
                <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                  نسبة المكتب
                </Typography>
                <Typography variant="h4" sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums' }}>
                  {account.officeSharePercentage}%
                </Typography>
              </Box>
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatBox label="إجمالي أتعاب المكتب" value={officeFee} currency={cur} tone="primary" />
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatBox label="المدفوع من الأتعاب" value={officeActualPaid} currency={cur} tone="success" />
            </Grid>
            <Grid size={{ xs: 6, md: 3 }}>
              <StatBox
                label="المتبقي من الأتعاب"
                value={officeRemaining}
                currency={cur}
                tone={officeRemaining > 0 ? 'warning' : 'success'}
              />
            </Grid>
          </Grid>
        </Box>

        {/* Final Amount Required from Owner (clearly distinguishing works + office fee) */}
        <Box
          sx={{
            p: 2,
            borderRadius: 2.5,
            border: '2px solid',
            borderColor: finalTotalOwner > 0 ? 'warning.main' : 'success.main',
            bgcolor: 'action.hover'
          }}
        >
          <Stack direction={{ xs: 'column', sm: 'row' }} justifyContent="space-between" alignItems={{ xs: 'flex-start', sm: 'center' }} spacing={1}>
            <Box>
              <Typography variant="subtitle1" sx={{ fontWeight: 850 }}>
                الإجمالي النهائي المطلوب من المالك ({cur})
              </Typography>
              <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                المتبقي للأعمال ({formatEmgMoney(remainingWorksOwner, unit)}) + المتبقي من أتعاب المكتب ({formatEmgMoney(officeRemaining, unit)})
              </Typography>
            </Box>
            <Typography
              variant="h3"
              sx={{
                fontWeight: 900,
                color: finalTotalOwner > 0 ? 'warning.dark' : 'success.main',
                fontVariantNumeric: 'tabular-nums'
              }}
            >
              {formatEmgMoney(finalTotalOwner, unit)}
            </Typography>
          </Stack>
        </Box>
      </Stack>
    </MainCard>
  );
}
