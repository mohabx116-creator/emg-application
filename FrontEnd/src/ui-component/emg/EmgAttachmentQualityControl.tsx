import { Box, Button, Checkbox, FormControlLabel, Stack, Typography } from '@mui/material';
import type { EmgImageCompressionResult } from 'utils/emgImageCompression';

export type EmgPreparedAttachment = EmgImageCompressionResult & { sourceName: string };

export function formatAttachmentBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export default function EmgAttachmentQualityControl({
  preserveOriginal,
  onChange,
  attachment,
  attachments,
  preparing = false,
  onClear,
  disabled = false
}: {
  preserveOriginal: boolean;
  onChange: (value: boolean) => void;
  attachment?: EmgPreparedAttachment | null;
  attachments?: EmgPreparedAttachment[];
  preparing?: boolean;
  onClear?: () => void;
  disabled?: boolean;
}) {
  const preparedList = (attachments && attachments.length > 0 ? attachments : attachment ? [attachment] : []).filter(
    (item): item is EmgPreparedAttachment => Boolean(item && item.file.type.startsWith('image/'))
  );
  const hasAnyAttachment = Boolean(attachment || (attachments && attachments.length > 0));

  return (
    <Stack spacing={0.5} sx={{ mt: 0.75, width: '100%' }}>
      <Stack direction="row" alignItems="center" justifyContent="space-between" flexWrap="wrap" gap={0.5}>
        <FormControlLabel
          control={<Checkbox size="small" checked={preserveOriginal} onChange={(event) => onChange(event.target.checked)} disabled={disabled} />}
          label="رفع الصور بالجودة الأصلية"
          sx={{ m: 0, '& .MuiFormControlLabel-label': { fontSize: '0.78rem', fontWeight: 700 } }}
        />
        {onClear && hasAnyAttachment && !disabled && (
          <Button size="small" color="inherit" onClick={onClear} sx={{ minWidth: 0, py: 0.25, px: 1, fontSize: '0.75rem' }}>
            إزالة المرفق
          </Button>
        )}
      </Stack>
      <Typography variant="caption" color="text.secondary">
        يتم ضغط الصور تلقائيًا لتسريع الرفع وتوفير مساحة التخزين، مع إمكانية رفع الصورة بالجودة الأصلية عند الحاجة.
      </Typography>
      {preparing && (
        <Typography variant="caption" color="primary.main" sx={{ fontWeight: 700 }}>
          جاري تجهيز المرفق...
        </Typography>
      )}
      {preparedList.map((item, index) => (
        <Typography
          key={`${item.sourceName}-${index}`}
          variant="caption"
          color="text.secondary"
          sx={{ fontVariantNumeric: 'tabular-nums', overflowWrap: 'anywhere', wordBreak: 'break-word' }}
        >
          {item.sourceName}:{' '}
          <Box component="span" dir="ltr" sx={{ unicodeBidi: 'isolate', display: 'inline-block' }}>
            {formatAttachmentBytes(item.originalBytes)} → {formatAttachmentBytes(item.preparedBytes)}
          </Box>
          {item.status === 'compressed' ? ' · مضغوط' : item.status === 'fallback' ? ' · تعذر الضغط، سيتم رفع الأصل' : ' · الأصل'}
        </Typography>
      ))}
    </Stack>
  );
}
