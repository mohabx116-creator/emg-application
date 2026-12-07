import { Alert, Box, Card, CardContent, Chip, Grid, Stack, Tooltip, Typography } from '@mui/material';
import { IconInfoCircle } from '@tabler/icons-react';
import type { EmgPartyCashPosition, EmgPartyCurrencySummary, EmgPartyPeriodBalance } from 'api/emg';
import { formatPartyMoney, formatPartyQty } from './partyAccountFormat';

type Props = {
  summaries: EmgPartyCurrencySummary[];
  cash?: EmgPartyCashPosition[];
  period?: EmgPartyPeriodBalance[];
  completeness?: string;
  showRestricted?: boolean;
  compact?: boolean;
};

export default function PartyAccountSummaries({
  summaries,
  cash,
  period,
  completeness,
  showRestricted = false,
  compact = false
}: Props) {
  const isIncomplete = completeness && completeness !== 'complete';

  return (
    <Stack spacing={2}>
      {isIncomplete && (
        <Alert severity="warning" sx={{ borderRadius: 2 }}>
          <Typography variant="subtitle2" sx={{ fontWeight: 800 }}>
            البيانات التاريخية غير مكتملة
          </Typography>
          <Typography variant="body2">
            بعض الحركات التاريخية أو الملغاة أو المصححة لا تحتوي على أرشفة كاملة لقيمها أو تواريخها الأصلية؛ لذلك تظهر الأرصدة
            الافتتاحية والختامية غير متاحة بدلًا من افتراض الصفر.
          </Typography>
        </Alert>
      )}

      {summaries.length === 0 ? (
        <Card variant="outlined" sx={{ borderRadius: 2.5 }}>
          <CardContent sx={{ py: 2 }}>
            <Typography color="text.secondary" variant="body2">
              لا توجد أرصدة مالية مسجلة ضمن نطاق التصفية الحالي.
            </Typography>
          </CardContent>
        </Card>
      ) : (
        summaries.map((item) => {
          const cashRow = cash?.find((c) => c.currency === item.currency);
          const periodRow = period?.find((p) => p.currency === item.currency);
          const hasRestricted = showRestricted || item.restrictedAdvanceBalance > 0 || item.reservedQuantity > 0;

          return (
            <Card key={item.currency} variant="outlined" sx={{ borderRadius: 3, borderTop: '3px solid', borderTopColor: 'primary.main' }}>
              <CardContent sx={{ p: compact ? 1.75 : 2.25, '&:last-child': { pb: compact ? 1.75 : 2.25 } }}>
                <Stack direction="row" justifyContent="space-between" alignItems="center" sx={{ mb: 1.5 }} flexWrap="wrap" gap={1}>
                  <Stack direction="row" spacing={1} alignItems="center">
                    <Chip size="small" color="primary" label={`العملة: ${item.currency}`} sx={{ fontWeight: 800 }} />
                    <Typography variant="caption" color="text.secondary">
                      الأرصدة مفصولة حسب العملة ولا يتم دمج عملات مختلفة
                    </Typography>
                  </Stack>
                  {item.owedToCompany > 0 && (
                    <Chip
                      size="small"
                      color="info"
                      variant="outlined"
                      label={`لينا: ${formatPartyMoney(item.owedToCompany, item.currency)}`}
                      sx={{ fontWeight: 700, fontVariantNumeric: 'tabular-nums' }}
                    />
                  )}
                </Stack>

                <Grid container spacing={1.5}>
                  <Grid size={{ xs: 6, sm: 4, md: hasRestricted ? 2 : 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, bgcolor: 'action.hover' }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block' }}>
                        إجمالي المستحق
                      </Typography>
                      <Typography variant={compact ? 'h5' : 'h4'} sx={{ fontWeight: 900, mt: 0.25, fontVariantNumeric: 'tabular-nums' }}>
                        {formatPartyMoney(item.obligations, item.currency)}
                      </Typography>
                    </Box>
                  </Grid>

                  <Grid size={{ xs: 6, sm: 4, md: hasRestricted ? 2 : 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, bgcolor: 'action.hover' }}>
                      <Stack direction="row" spacing={0.5} alignItems="center">
                        <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                          إجمالي التسويات
                        </Typography>
                        <Tooltip title="إجمالي التسويات يشمل الدفعات الفعّالة والرصيد الدائن المستخدم واستلامات الحجوزات، ويستبعد المبالغ المستردة والرصيد المحتفظ به؛ وهو مختلف عن المدفوع النقدي الفعلي.">
                          <Box component="span" sx={{ display: 'inline-flex', color: 'text.secondary', cursor: 'help' }}>
                            <IconInfoCircle size={14} />
                          </Box>
                        </Tooltip>
                      </Stack>
                      <Typography
                        variant={compact ? 'h5' : 'h4'}
                        color="success.main"
                        sx={{ fontWeight: 900, mt: 0.25, fontVariantNumeric: 'tabular-nums' }}
                      >
                        {formatPartyMoney(item.effectivePaid, item.currency)}
                      </Typography>
                    </Box>
                  </Grid>

                  <Grid size={{ xs: 6, sm: 4, md: hasRestricted ? 2 : 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, bgcolor: 'action.hover' }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700, display: 'block' }}>
                        الرصيد المتبقي (علينا)
                      </Typography>
                      <Typography
                        variant={compact ? 'h5' : 'h4'}
                        color={item.outstandingLiability > 0 ? 'error.main' : 'primary.main'}
                        sx={{ fontWeight: 900, mt: 0.25, fontVariantNumeric: 'tabular-nums' }}
                      >
                        {formatPartyMoney(item.outstandingLiability, item.currency)}
                      </Typography>
                    </Box>
                  </Grid>

                  <Grid size={{ xs: 6, sm: 4, md: hasRestricted ? 3 : 3 }}>
                    <Box sx={{ p: 1.25, borderRadius: 2, bgcolor: 'action.hover' }}>
                      <Stack direction="row" spacing={0.5} alignItems="center">
                        <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 700 }}>
                          الرصيد الدائن المتاح
                        </Typography>
                        <Tooltip title="رصيد دائن محتفظ به لدى الطرف وقابل للتطبيق على التزامات مؤهلة — منفصل تمامًا عن الرصيد المقيد للحجوزات ولا يُعد تلقائيًا مديونية نقدية.">
                          <Box component="span" sx={{ display: 'inline-flex', color: 'text.secondary', cursor: 'help' }}>
                            <IconInfoCircle size={14} />
                          </Box>
                        </Tooltip>
                      </Stack>
                      <Typography
                        variant={compact ? 'h5' : 'h4'}
                        color={item.availableCredit > 0 ? 'info.main' : 'text.primary'}
                        sx={{ fontWeight: 900, mt: 0.25, fontVariantNumeric: 'tabular-nums' }}
                      >
                        {formatPartyMoney(item.availableCredit, item.currency)}
                      </Typography>
                    </Box>
                  </Grid>

                  {hasRestricted && (
                    <Grid size={{ xs: 12, sm: 8, md: 3 }}>
                      <Box sx={{ p: 1.25, borderRadius: 2, bgcolor: 'warning.lighter', border: '1px solid', borderColor: 'warning.main' }}>
                        <Stack direction="row" spacing={0.5} alignItems="center">
                          <Typography variant="caption" color="warning.dark" sx={{ fontWeight: 800 }}>
                            الرصيد المقيد المتبقي (حجوزات)
                          </Typography>
                          <Tooltip title="رصيد مقيد لتمويل حجوزات الخامات لدى المورد — منفصل عن الرصيد الدائن المتاح ولا يُسدد التزامات عامة أخرى إلا عبر استلامات الحجز المرتبط.">
                            <Box component="span" sx={{ display: 'inline-flex', color: 'warning.dark', cursor: 'help' }}>
                              <IconInfoCircle size={14} />
                            </Box>
                          </Tooltip>
                        </Stack>
                        <Typography
                          variant={compact ? 'h5' : 'h4'}
                          color="warning.dark"
                          sx={{ fontWeight: 900, mt: 0.25, fontVariantNumeric: 'tabular-nums' }}
                        >
                          {formatPartyMoney(item.restrictedAdvanceBalance, item.currency)}
                        </Typography>
                        {item.reservedQuantity > 0 && (
                          <Typography variant="caption" color="warning.dark" sx={{ fontWeight: 700, display: 'block' }}>
                            كمية محجوزة متبقية: {formatPartyQty(item.reservedQuantity)}
                          </Typography>
                        )}
                      </Box>
                    </Grid>
                  )}
                </Grid>

                {cashRow && (
                  <Box sx={{ mt: 1.5, pt: 1.5, borderTop: '1px dashed', borderColor: 'divider' }}>
                    <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 800, display: 'block', mb: 1 }}>
                      الموقف النقدي الفعلي (منفصل عن إجمالي التسويات)
                    </Typography>
                    <Grid container spacing={1.5}>
                      <Grid size={{ xs: 4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          المدفوع النقدي الفعلي
                        </Typography>
                        <Typography variant="subtitle1" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyMoney(cashRow.actualPaid, cashRow.currency)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          المبالغ المستردة
                        </Typography>
                        <Typography variant="subtitle1" color="warning.dark" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyMoney(cashRow.actualRefunded, cashRow.currency)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          صافي المدفوع النقدي
                        </Typography>
                        <Typography variant="subtitle1" color="primary.main" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyMoney(cashRow.netCashPaid, cashRow.currency)}
                        </Typography>
                      </Grid>
                    </Grid>
                  </Box>
                )}

                {periodRow && (
                  <Box sx={{ mt: 1.5, pt: 1.5, borderTop: '1px dashed', borderColor: 'divider' }}>
                    <Stack direction="row" spacing={1} alignItems="center" sx={{ mb: 1 }}>
                      <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 800 }}>
                        كشف الفترة التاريخية
                      </Typography>
                      <Chip
                        size="small"
                        variant="outlined"
                        color={periodRow.completeness === 'complete' ? 'success' : 'warning'}
                        label={periodRow.completeness === 'complete' ? 'تاريخ مكتمل' : 'البيانات التاريخية غير مكتملة'}
                      />
                    </Stack>
                    <Grid container spacing={1.5}>
                      <Grid size={{ xs: 6, sm: 2.4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          الرصيد الافتتاحي
                        </Typography>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {periodRow.openingBalance === null ? 'غير متاح' : formatPartyMoney(periodRow.openingBalance, periodRow.currency)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 2.4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          مستحقات الفترة
                        </Typography>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyMoney(periodRow.periodObligations, periodRow.currency)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 2.4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          تسويات الفترة
                        </Typography>
                        <Typography variant="subtitle2" color="success.main" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyMoney(periodRow.periodSettlements, periodRow.currency)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 6, sm: 2.4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          الحركة النقدية للفترة
                        </Typography>
                        <Typography variant="subtitle2" color="primary.main" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {formatPartyMoney(periodRow.periodCash, periodRow.currency)}
                        </Typography>
                      </Grid>
                      <Grid size={{ xs: 12, sm: 2.4 }}>
                        <Typography variant="caption" color="text.secondary" display="block">
                          الرصيد الختامي
                        </Typography>
                        <Typography variant="subtitle2" sx={{ fontWeight: 800, fontVariantNumeric: 'tabular-nums' }}>
                          {periodRow.closingBalance === null ? 'غير متاح' : formatPartyMoney(periodRow.closingBalance, periodRow.currency)}
                        </Typography>
                      </Grid>
                    </Grid>
                  </Box>
                )}
              </CardContent>
            </Card>
          );
        })
      )}
    </Stack>
  );
}
