/**
 * Prepares photos for upload. Phone cameras produce 5–10 MB per picture, far more than a punch
 * point needs and slow on a site connection, so photos are scaled down in the browser before they
 * are sent. Re-encoding also drops the embedded metadata (GPS position, device), which PPM has no
 * reason to store (docs/privacy.md).
 */

/** Longest edge of an uploaded photo in pixels: enough to read a type plate, around 0.5 MB as JPEG. */
export const MAX_PHOTO_EDGE = 2048;

/** Largest file the server accepts (ItemService.MaxAttachmentBytes). */
export const MAX_ATTACHMENT_BYTES = 20 * 1024 * 1024;

/** What the file picker offers: photos (camera or gallery on a phone) and PDF files. */
export const ATTACHMENT_ACCEPT = 'image/*,application/pdf';

/** Width and height scaled down, keeping the aspect ratio, so that neither exceeds `max`. Never scales up. */
export function fitWithin(width: number, height: number, max: number): { width: number; height: number } {
  const scale = Math.min(1, max / Math.max(width, height, 1));
  return { width: Math.max(1, Math.round(width * scale)), height: Math.max(1, Math.round(height * scale)) };
}

/** File name with a `.jpg` extension, for a photo that was re-encoded as JPEG. */
export function jpegName(name: string): string {
  const base = name.replace(/\.[^./\\]+$/, '');
  return `${base || 'photo'}.jpg`;
}

// Photos that already went through the camera or the drawing editor: right size, JPEG, no metadata.
const ready = new WeakSet<Blob>();

/** Wraps a finished JPEG (from the camera or the editor) as a file that is uploaded as it is. */
export function readyPhoto(blob: Blob, name: string): File {
  const file = new File([blob], jpegName(name), { type: 'image/jpeg' });
  ready.add(file);
  return file;
}

/** A canvas showing the picture upright, scaled to at most {@link MAX_PHOTO_EDGE}. Throws if the browser cannot decode it. */
export async function photoCanvas(source: Blob): Promise<HTMLCanvasElement> {
  const bitmap = await createImageBitmap(source, { imageOrientation: 'from-image' });
  const size = fitWithin(bitmap.width, bitmap.height, MAX_PHOTO_EDGE);
  const canvas = document.createElement('canvas');
  canvas.width = size.width;
  canvas.height = size.height;
  const context = canvas.getContext('2d');
  if (!context) throw new Error('No 2D canvas.');
  // JPEG has no transparency; without this a transparent PNG would turn black.
  context.fillStyle = '#fff';
  context.fillRect(0, 0, size.width, size.height);
  context.drawImage(bitmap, 0, 0, size.width, size.height);
  bitmap.close();
  return canvas;
}

/** The canvas content as a JPEG. */
export function canvasJpeg(canvas: HTMLCanvasElement): Promise<Blob | null> {
  return new Promise((resolve) => canvas.toBlob(resolve, 'image/jpeg', 0.85));
}

/**
 * Returns what to upload for a picked file: photos scaled to {@link MAX_PHOTO_EDGE} as JPEG,
 * anything else (PDF) unchanged. A picture the browser cannot decode is sent as it is and the
 * server decides whether it accepts the type.
 */
export async function prepareAttachment(file: File): Promise<{ blob: Blob; name: string }> {
  if (ready.has(file) || !file.type.startsWith('image/')) return { blob: file, name: file.name };
  try {
    const blob = await canvasJpeg(await photoCanvas(file));
    return blob ? { blob, name: jpegName(file.name) } : { blob: file, name: file.name };
  } catch {
    return { blob: file, name: file.name };
  }
}
