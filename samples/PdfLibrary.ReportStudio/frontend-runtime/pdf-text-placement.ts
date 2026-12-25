import type {PageViewport, Util} from 'pdfjs-dist';
import type {TextContent} from 'pdfjs-dist/types/src/display/api.js';
import type {Point, Size} from './scene-model.js';

export type PdfSourceText = Size & {skipped: number; runs: (Point & {text: string; width: number; size: number; angle: number; family: string})[]};

export function fitPdfPage(owner: Size, source: Size) {
  const scale = Math.min(owner.width / source.width, owner.height / source.height);
  const width = source.width * scale, height = source.height * scale;
  return {scale, width, height, x: (owner.width - width) / 2, y: (owner.height - height) / 2};
}

export function sourceTextRuns(content: TextContent, viewport: PageViewport, transform: typeof Util.transform): PdfSourceText {
  const runs = [];
  const widthScale = viewport.scale * viewport.userUnit;
  let skipped = 0, units = 0;
  for (const item of content.items) {
    if (!('str' in item) || !item.str.trim()) continue;
    const style = content.styles[item.fontName];
    const [a, b, c, d, x, y] = transform(viewport.transform, item.transform);
    const size = Math.hypot(c, d), horizontal = Math.hypot(a, b);
    const width = item.width * widthScale;
    const skew = Math.abs(a * c + b * d) > .01 * size * horizontal;
    // PDF.js places normal text in a viewport with a downward Y axis.
    if (item.dir !== 'ltr' || style?.vertical || skew || a * d - b * c >= 0
      || ![x, y, width, size].every(Number.isFinite) || size <= 0 || width <= 0) {
      skipped++;
      continue;
    }
    const text = item.str.normalize('NFC');
    units += text.length;
    if (runs.length === 512 || units > 24_000) throw Error('The page exceeds Folio’s editable text import limit.');
    runs.push({text, x, y, width, size, angle: Math.atan2(b, a) * 180 / Math.PI,
      family: style?.fontFamily ?? ''});
  }
  return {runs, skipped, width: viewport.width, height: viewport.height};
}
