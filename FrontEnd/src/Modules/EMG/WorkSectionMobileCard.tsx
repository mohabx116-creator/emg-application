import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Card from '@mui/material/Card';
import CardContent from '@mui/material/CardContent';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { IconCalendar, IconEdit, IconEye, IconPaperclip, IconTrash, IconTruckDelivery } from '@tabler/icons-react';
import { WorkStatusChip } from './WorkSectionShell';

export type WorkSectionMobileCardProps = {
  dateLabel: string;
  description: string;
  subtitle?: string;
  badgeLabel?: string;
  counterparty?: string;
  quantityText: string;
  unitPriceText: string;
  totalAmountText: string;
  paymentInfo?: string;
  attachmentCount?: number;
  status: string;
  onOpenAttachments: () => void;
  onDetails?: () => void;
  onEdit?: () => void;
  onDelete?: () => void;
};

export default function WorkSectionMobileCard({
  dateLabel,
  description,
  subtitle,
  badgeLabel,
  counterparty,
  quantityText,
  unitPriceText,
  totalAmountText,
  paymentInfo,
  attachmentCount,
  status,
  onOpenAttachments,
  onDetails,
  onEdit,
  onDelete
}: WorkSectionMobileCardProps) {
  return (
    <Card
      variant="outlined"
      sx={{
        borderRadius: 2.5,
        overflow: 'hidden',
        borderColor: 'divider',
        bgcolor: 'background.paper'
      }}
    >
      <CardContent sx={{ p: 1.5, '&:last-child': { pb: 1.5 } }}>
        <Stack spacing={1}>
          {/* Header: Description + Total Amount */}
          <Stack direction="row" justifyContent="space-between" alignItems="flex-start" spacing={1}>
            <Box sx={{ minWidth: 0, flex: 1 }}>
              <Typography
                variant="subtitle1"
                sx={{ fontWeight: 800, lineHeight: 1.35, overflowWrap: 'anywhere', wordBreak: 'break-word' }}
              >
                {description}
              </Typography>
              {subtitle && (
                <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.25, overflowWrap: 'anywhere' }}>
                  {subtitle}
                </Typography>
              )}
            </Box>
            <Typography
              variant="subtitle1"
              color="primary.main"
              sx={{ fontWeight: 900, fontVariantNumeric: 'tabular-nums', whiteSpace: 'nowrap', flexShrink: 0 }}
            >
              {totalAmountText}
            </Typography>
          </Stack>

          {/* Meta row: Date, Badge, Counterparty */}
          <Stack direction="row" alignItems="center" flexWrap="wrap" gap={0.75}>
            <Stack direction="row" alignItems="center" spacing={0.4} sx={{ color: 'text.secondary' }}>
              <IconCalendar size={14} />
              <Typography variant="caption" sx={{ fontVariantNumeric: 'tabular-nums' }}>
                {dateLabel}
              </Typography>
            </Stack>
            {badgeLabel && <Chip size="small" variant="outlined" label={badgeLabel} sx={{ height: 22, fontWeight: 700 }} />}
            {counterparty && (
              <Stack direction="row" alignItems="center" spacing={0.4} sx={{ color: 'text.secondary', minWidth: 0 }}>
                <IconTruckDelivery size={14} />
                <Typography variant="caption" sx={{ overflowWrap: 'anywhere' }}>
                  {counterparty}
                </Typography>
              </Stack>
            )}
          </Stack>

          {/* Quantitative & Payment breakdown */}
          <Box
            sx={{
              px: 1.25,
              py: 0.75,
              borderRadius: 1.75,
              bgcolor: (t) => (t.palette.mode === 'dark' ? 'background.default' : 'grey.50'),
              border: '1px solid',
              borderColor: 'divider'
            }}
          >
            <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={0.75}>
              {quantityText === 'مقطوعية' ? (
                <Typography variant="caption" color="text.secondary" sx={{ fontWeight: 600 }}>
                  التقييم: <Box component="span" sx={{ color: 'text.primary', fontWeight: 800 }}>مقطوعية (مبلغ مباشر)</Box>
                </Typography>
              ) : (
                <>
                  <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 600 }}>
                    الكمية: <Box component="span" sx={{ color: 'text.primary', fontWeight: 800 }}>{quantityText}</Box>
                  </Typography>
                  <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums', fontWeight: 600 }}>
                    سعر الوحدة: <Box component="span" sx={{ color: 'text.primary', fontWeight: 800 }}>{unitPriceText}</Box>
                  </Typography>
                </>
              )}
            </Stack>
            {paymentInfo && (
              <Typography variant="caption" color="text.secondary" sx={{ display: 'block', mt: 0.4, fontVariantNumeric: 'tabular-nums' }}>
                {paymentInfo}
              </Typography>
            )}
          </Box>

          <Divider />

          {/* Footer: Status + Attachment & Permitted Actions */}
          <Stack direction="row" justifyContent="space-between" alignItems="center" flexWrap="wrap" gap={0.75}>
            <WorkStatusChip status={status} />
            <Stack direction="row" spacing={0.5} flexWrap="wrap" useFlexGap>
              <Button
                size="small"
                variant="outlined"
                onClick={onOpenAttachments}
                startIcon={<IconPaperclip size={14} />}
                sx={{ minWidth: 0, px: 1 }}
              >
                {typeof attachmentCount === 'number' && attachmentCount > 0 ? `المرفقات (${attachmentCount})` : 'المرفقات'}
              </Button>
              {onDetails && (
                <Button size="small" variant="text" onClick={onDetails} startIcon={<IconEye size={14} />} sx={{ minWidth: 0, px: 1 }}>
                  التفاصيل
                </Button>
              )}
              {onEdit && (
                <Button size="small" variant="text" onClick={onEdit} startIcon={<IconEdit size={14} />} sx={{ minWidth: 0, px: 1 }}>
                  تعديل
                </Button>
              )}
              {onDelete && (
                <Button size="small" color="error" onClick={onDelete} startIcon={<IconTrash size={14} />} sx={{ minWidth: 0, px: 1 }}>
                  إلغاء
                </Button>
              )}
            </Stack>
          </Stack>
        </Stack>
      </CardContent>
    </Card>
  );
}
