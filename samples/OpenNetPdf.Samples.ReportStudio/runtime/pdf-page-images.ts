import type {PDFPageProxy, PageViewport} from 'pdfjs-dist';
import type {PdfJs} from './proof-model.js';
import type {Rect} from './scene-model.js';

type PhotoWork = {signal: AbortSignal; isCurrent: () => boolean};
type PhotoVisitor = (photo: HTMLCanvasElement, bounds: Rect, page: PageViewport) => void | Promise<void>;

const maxPhotosPerPage = 12;
const maxRasterSide = 2400;

function imageBounds(canvas: HTMLCanvasElement, context: CanvasRenderingContext2D) {
  const {width, height} = canvas;
  const pixels = context.getImageData(0, 0, width, height).data;
  let left = width, right = 0, top = height, bottom = 0;
  for (let y = 0; y < height; y++) {
    for (let x = 0, offset = y * width * 4 + 3; x < width; x++, offset += 4) {
      if (!pixels[offset]) continue;
      left = Math.min(left, x);
      right = Math.max(right, x + 1);
      top = Math.min(top, y);
      bottom = y + 1;
    }
  }
  return right > left ? {left, top, width: right - left, height: bottom - top} : null;
}

function firstArgument(args: unknown): unknown {
  return Array.isArray(args) ? args[0] : undefined;
}

export async function visitPdfPhotos(pdfjs: Pick<PdfJs, 'OPS' | 'AnnotationMode'>, page: PDFPageProxy,
  visit: PhotoVisitor, {signal, isCurrent}: PhotoWork) {
  const {OPS, AnnotationMode} = pdfjs;
  const options = {intent: 'display', annotationMode: AnnotationMode.DISABLE};
  const {fnArray, argsArray} = await page.getOperatorList(options);
  if (!isCurrent()) return 0;
  const photos = [];
  const supported = new Set<number>([OPS.paintImageXObject, OPS.paintInlineImageXObject]);
  const grouped = new Set<number>([OPS.paintInlineImageXObjectGroup, OPS.paintImageXObjectRepeat]);
  let skipped = 0;
  for (const [index, operation] of fnArray.entries()) {
    if (supported.has(operation)) photos.push(index);
    else if (grouped.has(operation)) skipped++;
  }
  if (photos.length > maxPhotosPerPage) throw Error('This page has more photos than can be imported at once.');
  if (!photos.length) return skipped;
  if (fnArray.some((operation, index) => {
    if (operation !== OPS.setTextRenderingMode) return false;
    const mode = firstArgument(argsArray[index]);
    return typeof mode === 'number' && mode >= 4;
  }))
    throw Error('This page uses text as a clipping mask. Folio cannot recover its photos independently.');

  // Keep graphics-state, transform, clipping, transparency and optional-content operations.
  const context = new Set<number>([
    OPS.dependency, OPS.save, OPS.restore, OPS.transform, OPS.setGState,
    OPS.clip, OPS.eoClip, OPS.endPath, OPS.moveTo, OPS.lineTo, OPS.curveTo, OPS.curveTo2,
    OPS.curveTo3, OPS.closePath, OPS.rectangle,
    OPS.beginMarkedContent, OPS.beginMarkedContentProps, OPS.endMarkedContent,
    OPS.paintFormXObjectBegin, OPS.paintFormXObjectEnd, OPS.beginGroup, OPS.endGroup
  ]);
  const base = page.getViewport({scale: 1});
  const factor = Math.min(3, maxRasterSide / Math.max(base.width, base.height));
  const viewport = page.getViewport({scale: factor});
  const canvas = document.createElement('canvas');
  // PDF.js requests an opaque context by default. Create the alpha context first.
  const imageContext = canvas.getContext('2d', {alpha: true, willReadFrequently: true});
  const crop = document.createElement('canvas');
  try {
    const cropContext = crop.getContext('2d');
    if (!imageContext || !cropContext) throw Error('Canvas rendering is unavailable for PDF photo import.');
    for (const index of photos) {
      if (!isCurrent()) return skipped;
      canvas.width = Math.ceil(viewport.width);
      canvas.height = Math.ceil(viewport.height);
      const task = page.render({...options, canvas, viewport, background: '#00000000',
        operationsFilter: (at, list) => {
          const op = list.fnArray[at];
          return context.has(op) || (op === OPS.constructPath && firstArgument(list.argsArray[at]) === OPS.endPath)
            || (at === index && supported.has(op));
        }
      });
      const cancel = () => task.cancel();
      signal.addEventListener('abort', cancel, {once: true});
      try { await task.promise; }
      finally { signal.removeEventListener('abort', cancel); }
      if (!isCurrent()) return skipped;
      const box = imageBounds(canvas, imageContext);
      if (!box) {
        skipped++;
        continue;
      }
      crop.width = box.width;
      crop.height = box.height;
      cropContext.drawImage(canvas, box.left, box.top, box.width, box.height,
        0, 0, box.width, box.height);
      await visit(crop, {x: box.left / factor, y: box.top / factor,
        width: box.width / factor, height: box.height / factor}, base);
    }
  } finally {
    canvas.width = canvas.height = crop.width = crop.height = 0;
  }
  return skipped;
}
