import type {PDFPageProxy} from 'pdfjs-dist';
import {fontForText} from './fonts.js';
import {availablePhotoCharacters, readPhotoBitmap, withinImageBudget} from './photo-assets.js';
import {visitPdfPhotos} from './pdf-page-images.js';
import type {PdfSourceVectors} from './pdf-page-vectors.js';
import {fitPdfPage, type PdfSourceText} from './pdf-text-placement.js';
import type {PdfJs} from './proof-model.js';
import {validText} from './report-text.js';
import type {SceneLayer, Size} from './scene-model.js';
import {cmd, newItem, parseColor} from './scene.js';
import {measureRun} from './text-layout.js';
import type {VectorShape} from './vector-model.js';
import {transformPoints, validStroke, vectorCommands} from './vectors.js';

type PdfArtwork = {group: SceneLayer; message: string};
type Library = {images: Record<string, string>; imageNames: Record<string, string>};
type PhotoWork = {signal: AbortSignal; isCurrent: () => boolean};

const round = (value: number) => Number(value.toFixed(6));

export function recoverPdfText(owner: Size, source: PdfSourceText, pageNumber: number): PdfArtwork {
  const {x, y, scale} = fitPdfPage(owner, source);
  const items: SceneLayer[] = [];
  let skipped = source.skipped;
  for (const run of source.runs) {
    const family = run.family.toLowerCase();
    const preferred = family.includes('mono') ? 3 : family.includes('serif') && !family.includes('sans') ? 2 : 0;
    const font = validText(run.text, 2000) ? fontForText(preferred, run.text) : null;
    const size = round(run.size * scale);
    if (font == null || size < 1 || size > 500) {
      skipped++;
      continue;
    }
    const extent = measureRun(font, run.text, size);
    const scaleX = round(run.width * scale / extent);
    const left = round(x + run.x * scale), baseline = round(y + run.y * scale);
    if (!(scaleX >= .01 && scaleX <= 100) || Math.abs(left) > 10_000 || Math.abs(baseline) > 10_000) {
      skipped++;
      continue;
    }
    const entry = newItem('text', run.text.trim().slice(0, 80), [
      cmd('rgb', parseColor('#192940')), cmd('text', [font, 0, owner.height, size, extent], run.text)
    ]);
    items.push({...entry, x: left, y: baseline, rotation: round(run.angle), scaleX});
  }
  if (!items.length) throw Error('Folio could not place this page’s text with the available project fonts and text transforms.');
  const group = {...newItem('group', 'PDF text · Page ' + pageNumber, []), children: items};
  const message = 'Imported ' + items.length + (items.length === 1 ? ' text run' : ' text runs')
    + (skipped ? ' · ' + skipped + ' unsupported' : '');
  return {group, message};
}

export async function recoverPdfPhotos(owner: Size, library: Library, pdfjs: PdfJs,
  source: PDFPageProxy, pageNumber: number, work: PhotoWork): Promise<(PdfArtwork & Library) | null> {
  if (!work.isCurrent()) return null;
  const items: SceneLayer[] = [], images = {...library.images};
  const added: Library = {images: {}, imageNames: {}};
  const skipped = await visitPdfPhotos(pdfjs, source, async (bitmap, bounds, viewport) => {
    const budget = availablePhotoCharacters(images);
    if (budget <= 0) throw Error('The project image budget is full. Remove an unused project image to make room.');
    const name = 'PDF photo ' + (items.length + 1) + ' · Page ' + pageNumber;
    const photo = await readPhotoBitmap(bitmap, name, {print: true, budget});
    if (!work.isCurrent()) return;
    const key = 'upload-' + crypto.randomUUID();
    const {x, y, scale} = fitPdfPage(owner, viewport);
    const left = x + bounds.x * scale, top = y + bounds.y * scale;
    const width = bounds.width * scale, height = bounds.height * scale;
    items.push(newItem('image', name, [cmd('image',
      [round(left), round(owner.height - top - height), round(width), round(height)], key)]));
    images[key] = added.images[key] = photo.data;
    added.imageNames[key] = photo.name;
  }, work);
  if (!work.isCurrent()) return null;
  if (!items.length) throw Error(skipped ? 'This page uses grouped images that Folio cannot recover individually.'
    : 'This page has no visible photos Folio can import.');
  const group = {...newItem('group', 'PDF photos · Page ' + pageNumber, []), children: items};
  const message = 'Imported ' + items.length + (items.length === 1 ? ' photo' : ' photos')
    + (skipped ? ' · ' + skipped + ' unavailable' : '');
  return {group, message, ...added};
}

export function mergePdfPhotoLibrary(current: Library, imported: Library): Library {
  const images = {...current.images, ...imported.images};
  if (!withinImageBudget(images)) throw Error('The project image budget is full. Remove an unused project image to make room.');
  return {images, imageNames: {...current.imageNames, ...imported.imageNames}};
}

export function recoverPdfVectors(owner: Size, source: PdfSourceVectors, pageNumber: number): PdfArtwork {
  const {x, y, scale} = fitPdfPage(owner, source);
  const matrix = new DOMMatrix().translate(x, y).scale(scale);
  const items: SceneLayer[] = [];
  let skipped = source.skipped;
  for (const shape of source.vectors) {
    const {color, opacity} = shape;
    const stroke = shape.stroke ? {...shape.stroke, width: round(shape.stroke.width * scale)} : undefined;
    if (color === null || (stroke && !validStroke(stroke))
      || opacity === undefined || !Number.isFinite(opacity) || opacity < 0 || opacity > 1) {
      skipped++;
      continue;
    }
    const vector: VectorShape = {...shape, color, stroke, points: transformPoints(shape.points, matrix)};
    items.push({...newItem('vector', 'PDF shape ' + (items.length + 1), vectorCommands(vector, owner.height)), vector});
  }
  if (!items.length) throw Error(skipped ? 'This page has no supported solid fills or strokes to import.'
    : 'This page has no vector shapes to import.');
  const group = {...newItem('group', 'PDF shapes · Page ' + pageNumber, []), children: items};
  const message = 'Imported ' + items.length + (items.length === 1 ? ' shape' : ' shapes')
    + (skipped ? ' · ' + skipped + ' unsupported' : '');
  return {group, message};
}
