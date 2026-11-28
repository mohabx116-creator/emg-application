import { Checkbox, FormControlLabel, Stack, Typography } from '@mui/material';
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
  disabled = false
}: {
  preserveOriginal: boolean;
  onChange: (value: boolean) => void;
  attachment?: EmgPreparedAttachment | null;
  disabled?: boolean;
}) {
  return (
    <Stack spacing={0.25} sx={{ mt: 0.75 }}>
      <FormControlLabel
        control={<Checkbox size="small" checked={preserveOriginal} onChange={(event) => onChange(event.target.checked)} disabled={disabled} />}
        label="رفع الصور بالجودة الأصلية"
        sx={{ m: 0, '& .MuiFormControlLabel-label': { fontSize: '0.78rem', fontWeight: 700 } }}
      />
      <Typography variant="caption" color="text.secondary">
        يتم ضغط الصور تلقائيًا لتسريع الرفع وتوفير مساحة التخزين، مع إمكانية رفع الصورة بالجودة الأصلية عند الحاجة.
      </Typography>
      {attachment && attachment.file.type.startsWith('image/') && (
        <Typography variant="caption" color="text.secondary" sx={{ fontVariantNumeric: 'tabular-nums' }}>
          {attachment.sourceName}: {formatAttachmentBytes(attachment.originalBytes)} → {formatAttachmentBytes(attachment.preparedBytes)}
          {attachment.status === 'compressed' ? ' · مضغوط' : attachment.status === 'fallback' ? ' · تعذر الضغط، سيتم رفع الأصل' : ' · الأصل'}
        </Typography>
      )}
    </Stack>
  );
}
