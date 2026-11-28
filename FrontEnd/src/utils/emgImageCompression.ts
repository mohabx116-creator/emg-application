const DEFAULT_MAX_DIMENSION = 2048;
const DEFAULT_QUALITY = 0.85;
const TARGET_MIN_BYTES = 300 * 1024;
const TARGET_MAX_BYTES = 800 * 1024;

const ENCODEABLE_TYPES = new Set(['image/jpeg', 'image/png', 'image/webp']);

export type EmgImageCompressionOptions = {
  maxDimension?: number;
  quality?: number;
  preserveOriginal?: boolean;
};

export type EmgImageCompressionResult = {
  file: File;
  originalBytes: number;
  compressed: boolean;
};

function extensionForType(type: string): string {
  if (type === 'image/png') return '.png';
  if (type === 'image/webp') return '.webp';
  return '.jpg';
}

function fileWithEncodedType(blob: Blob, source: File, type: string): File {
  const extension = extensionForType(type);
  const name = source.name.replace(/\.[^.]+$/, '') || 'attachment';
  return new File([blob], `${name}${extension}`, { type, lastModified: source.lastModified });
}

async function readBitmap(file: File): Promise<ImageBitmap> {
  return createImageBitmap(file, { imageOrientation: 'from-image' });
}

function canvasBlob(canvas: HTMLCanvasElement, type: string, quality: number): Promise<Blob | null> {
  return new Promise((resolve) => canvas.toBlob(resolve, type, quality));
}

/**
 * Compresses supported static raster attachments in memory. Documents and
 * unsupported image formats are returned unchanged. A failed conversion also
 * returns the original so upload validation remains authoritative on the API.
 */
export async function compressEmgImage(
  source: File,
  options: EmgImageCompressionOptions = {}
): Promise<EmgImageCompressionResult> {
  const originalBytes = source.size;
  if (options.preserveOriginal || !ENCODEABLE_TYPES.has(source.type)) {
    return { file: source, originalBytes, compressed: false };
  }

  let bitmap: ImageBitmap | null = null;
  try {
    bitmap = await readBitmap(source);
    const maxDimension = Math.max(1, options.maxDimension ?? DEFAULT_MAX_DIMENSION);
    const scale = Math.min(1, maxDimension / Math.max(bitmap.width, bitmap.height));
    const width = Math.max(1, Math.round(bitmap.width * scale));
    const height = Math.max(1, Math.round(bitmap.height * scale));

    // Small images do not benefit from a re-encode and should never be made larger.
    if (scale === 1 && originalBytes <= TARGET_MAX_BYTES) {
      return { file: source, originalBytes, compressed: false };
    }

    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d', { alpha: source.type === 'image/png' });
    if (!context) return { file: source, originalBytes, compressed: false };
    context.drawImage(bitmap, 0, 0, width, height);

    // PNG is kept PNG to preserve transparency. Quality iteration is only
    // applied to lossy formats, where it helps reach the mobile-friendly range.
    const outputType = source.type;
    const qualities = outputType === 'image/png'
      ? [1]
      : [Math.min(1, Math.max(0.1, options.quality ?? DEFAULT_QUALITY)), 0.75, 0.65, 0.55];

    let best: File | null = null;
    for (const quality of qualities) {
      const blob = await canvasBlob(canvas, outputType, quality);
      if (!blob) continue;
      const candidate = fileWithEncodedType(blob, source, outputType);
      if (candidate.size >= originalBytes) continue;
      best = candidate;
      if (candidate.size <= TARGET_MAX_BYTES || candidate.size < TARGET_MIN_BYTES) break;
    }

    return best
      ? { file: best, originalBytes, compressed: true }
      : { file: source, originalBytes, compressed: false };
  } catch {
    return { file: source, originalBytes, compressed: false };
  } finally {
    bitmap?.close();
  }
}
