import {recordPhotoUses} from './record-photo-inputs.js';
import {applyCrop, beginCrop} from './crop.js';
import {photoUrl} from './image-source.js';
export {photoUrl} from './image-source.js';
import type {LibraryAsset, PhotoCommand, PhotoItem, PhotoPage, PhotoReport, PhotoUse, UploadedPhoto} from './photo-model.js';

type ImageMap = PhotoReport['images'];
type AssetImport = {images: ImageMap; imageNames: Record<string, string>};
type PhotoAttachment = {entry: PhotoItem; command: PhotoCommand};
type PhotoSource = PhotoAttachment & {key: string};
type PhotoBitmap = ImageBitmap | HTMLCanvasElement;
type PhotoReadOptions = {print?: boolean; budget?: number; png?: boolean; mayHaveAlpha?: boolean};
type ClipState = {matrix: DOMMatrix; paths: DOMPoint[][]};

export const samplePhotos: Readonly<Record<string, string>> = {
  wind: 'Wind turbines',
  solar: 'Solar farm',
  crops: 'Greenhouse crops',
  greenhouse: 'Greenhouse interior'
};
const quantize = (value: number) => Number(value.toFixed(6));
const clamp = (value: number) => Math.max(0, Math.min(1, value));
export const maxPhotoCharacters = 2_000_000;
const maxProjectPhotoCharacters = 7_000_000, maxProjectPhotos = 12;

const maxPngDimension = 1600;
const maxPngPixels = 1_500_000;
export const maxPhotoInputPixels = 14_000_000;

export function photoName(value: unknown) {
  return typeof value === 'string'
    ? [...value.normalize('NFC').replace(/[\u0000-\u001F\u007F-\u009F]/gu, '').trim()].slice(0, 120).join('')
    : '';
}

export function validImageNames(names: unknown, images: ImageMap) {
  return names == null || (typeof names === 'object' && !Array.isArray(names)
    && Object.entries(names).every(([key, name]) => Object.hasOwn(images, key) && photoName(name) !== '' && photoName(name) === name));
}

export function withinImageBudget(images: ImageMap) {
  const values = Object.values(images);
  return values.length <= maxProjectPhotos && values.every(data => typeof data === 'string' && data.length <= maxPhotoCharacters)
    && values.reduce((sum, data) => sum + data.length, 0) <= maxProjectPhotoCharacters;
}

export function availablePhotoCharacters(images: ImageMap, replacing?: string) {
  const otherImages = Object.entries(images).filter(([key]) => key !== replacing);
  if (otherImages.length >= maxProjectPhotos) return 0;
  return Math.max(0, Math.min(maxPhotoCharacters,
    maxProjectPhotoCharacters - otherImages.reduce((sum, [, data]) => sum + data.length, 0)));
}

export function importPhotoAssets(target: AssetImport, source: {images?: ImageMap; imageNames?: Record<string, string>},
  items: PhotoItem[], recordKeys: Iterable<string> = []) {
  const keys = new Map<string, string>();
  function importKey(id: string) {
    if (!source.images || !Object.hasOwn(source.images, id)) return id;
    const imported = keys.get(id);
    if (imported !== undefined) return imported;
    const data = source.images[id];
    if (typeof data !== 'string') throw Error('An imported image is invalid.');
    const hasImage = Object.hasOwn(target.images, id);
    const next = hasImage && target.images[id] !== data ? 'upload-' + crypto.randomUUID() : id;
    keys.set(id, next);
    if (!Object.hasOwn(target.images, next)) target.images[next] = data;
    if (!Object.hasOwn(target.imageNames, next) && source.imageNames?.[id])
      target.imageNames[next] = source.imageNames[id];
    return next;
  }
  for (const item of items) for (const command of item.commands)
    if (command.op === 'image' && command.text) command.text = importKey(command.text);
  for (const key of recordKeys) importKey(key);
  if (!withinImageBudget(target.images)) throw Error('The project image budget is full.');
  return keys;
}

export function photoCatalog(scene: PhotoReport): LibraryAsset[] {
  const uses = new Map<string, PhotoUse[]>();
  const recordUses = recordPhotoUses(scene);

  function visit(items: PhotoItem[], owner: PhotoPage, location: string, trail: string[] = [], visible = true, parentLocked = false) {
    for (const entry of items) {
      const shown = visible && !entry.hidden;
      for (const command of entry.commands) {
        if (command.op !== 'image' || !command.text) continue;
        const key = command.text;
        const placements = uses.get(key) ?? [];
        placements.push({owner, location, trail, entry, command, shown, parentLocked});
        uses.set(key, placements);
      }
      if (entry.children)
        visit(entry.children, owner, location, [...trail, entry.id], shown, parentLocked || Boolean(entry.locked));
    }
  }

  (scene.pages ?? []).forEach((page, index) => visit(page.items, page, (index + 1) + ' · ' + page.name));
  for (const master of scene.masters ?? []) visit(master.items, master, 'Master · ' + master.name);
  for (const graphic of scene.graphics ?? []) visit(graphic.items, graphic, 'Graphic · ' + graphic.name);

  return [
    ...Object.entries(samplePhotos).map(([key, name]) => ({
      key, name, sample: true, url: photoUrl(scene.images, key), uses: uses.get(key) ?? [], recordUses: recordUses.get(key) ?? []
    })),
    ...Object.keys(scene.images).map((key, index) => ({
      key, name: scene.imageNames?.[key] ?? (photoName(uses.get(key)?.[0]?.entry.name) || 'Imported image ' + (index + 1)),
      sample: false, url: photoUrl(scene.images, key), uses: uses.get(key) ?? [], recordUses: recordUses.get(key) ?? []
    }))
  ];
}

export async function photoDimensions(url: string) {
  const image = new Image();
  image.src = url;
  await image.decode();
  if (!image.naturalWidth || !image.naturalHeight) throw Error('The photo could not be opened.');
  return {width: image.naturalWidth, height: image.naturalHeight};
}

export async function readPhoto(file: File, {print = false, budget = maxPhotoCharacters, png = false}: PhotoReadOptions = {}) {
  if (file.size > 20_000_000) throw Error('Choose a photo under 20 MB.');
  if (print && budget <= 0) throw Error('The project image budget is full. Remove an unused project image to make room.');
  const bitmap = await createImageBitmap(file);
  try {
    return await readPhotoBitmap(bitmap, file.name, {print, budget, png, mayHaveAlpha: png || file.type !== 'image/jpeg'});
  } finally {
    bitmap.close();
  }
}

export async function readPhotoBitmap(bitmap: PhotoBitmap, name: string,
  {print = false, budget = maxPhotoCharacters, png = false, mayHaveAlpha = true}: PhotoReadOptions = {}): Promise<UploadedPhoto> {
  const canvas = document.createElement('canvas');
  try {
    const scale = Math.min(1, (print ? 6000 : 1500) / Math.max(bitmap.width, bitmap.height),
      Math.sqrt(maxPhotoInputPixels / (bitmap.width * bitmap.height)));
    const pngScale = Math.min(scale, maxPngDimension / Math.max(bitmap.width, bitmap.height),
      Math.sqrt(maxPngPixels / (bitmap.width * bitmap.height)));
    if (mayHaveAlpha) drawPhoto(canvas, bitmap, pngScale, true);
    let data;
    if (png || (mayHaveAlpha && hasTransparency(canvas))) {
      data = await encodePngPhoto(canvas, bitmap, pngScale, budget);
    } else if (print) {
      data = await encodePrintPhoto(canvas, bitmap, scale, budget);
    } else {
      drawPhoto(canvas, bitmap, scale);
      data = jpegForExport(canvas.toDataURL('image/jpeg', .9).split(',')[1]);
    }
    return {name: photoName(name) || 'Imported image', width: canvas.width, height: canvas.height, data};
  } finally {
    canvas.width = canvas.height = 0;
  }
}

function drawPhoto(canvas: HTMLCanvasElement, bitmap: PhotoBitmap, scale: number, transparent = false) {
  const pixels = transparent ? Math.floor : Math.round;
  const width = canvas.width = Math.max(1, pixels(bitmap.width * scale));
  const height = canvas.height = Math.max(1, pixels(bitmap.height * scale));
  const context = canvas.getContext('2d', {alpha: transparent, colorSpace: 'srgb'});
  if (!context) throw Error('The browser cannot draw images.');
  if (!transparent) {
    context.fillStyle = '#fff';
    context.fillRect(0, 0, width, height);
  }
  context.drawImage(bitmap, 0, 0, width, height);
}

function hasTransparency(canvas: HTMLCanvasElement) {
  const context = canvas.getContext('2d');
  if (!context) throw Error('The browser cannot read image transparency.');
  for (let y = 0; y < canvas.height; y += 32) {
    const {data} = context.getImageData(0, y, canvas.width, Math.min(32, canvas.height - y));
    for (let index = 3; index < data.length; index += 4)
      if (data[index] !== 255) return true;
  }
  return false;
}

function canvasImage(canvas: HTMLCanvasElement, mime: string, quality?: number) {
  return new Promise<Blob>((resolve, reject) => canvas.toBlob(blob => {
    if (!blob || blob.type !== mime) reject(Error('The browser could not encode the image.'));
    else resolve(blob);
  }, mime, quality));
}

async function encodePngPhoto(canvas: HTMLCanvasElement, bitmap: PhotoBitmap, scale: number, budget: number) {
  const maxBytes = 3 * Math.floor(Math.min(maxPhotoCharacters, budget) / 4);
  for (let attempt = 0; attempt < 6; attempt++) {
    const blob = await canvasImage(canvas, 'image/png');
    if (blob.size <= maxBytes) return photoBase64(blob);
    if (canvas.width === 1 && canvas.height === 1) break;
    scale *= Math.max(.3, Math.min(.9, .93 * Math.sqrt(maxBytes / blob.size)));
    drawPhoto(canvas, bitmap, scale, true);
  }
  throw Error('The transparent image cannot fit in the remaining project image budget.');
}

async function encodePrintPhoto(canvas: HTMLCanvasElement, bitmap: PhotoBitmap, scale: number, budget: number) {
  const maxBytes = 3 * Math.floor(Math.min(maxPhotoCharacters, budget) / 4);
  let smallest = Infinity;
  for (let size = 0; size < 6; size++) {
    drawPhoto(canvas, bitmap, scale);
    for (const quality of [.9, .82, .75]) {
      const blob = await canvasImage(canvas, 'image/jpeg', quality);
      if (blob.size <= maxBytes) return jpegForExport(await photoBase64(blob));
      smallest = blob.size;
    }
    if (canvas.width === 1 && canvas.height === 1) break;
    scale *= Math.max(.45, Math.min(.95, .94 * Math.sqrt(maxBytes / smallest)));
  }
  throw Error('The photo cannot fit in the remaining project image budget. Remove an unused image to make room.');
}

function photoBase64(blob: Blob) {
  return new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1]);
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(blob);
  });
}

function jpegForExport(base64: string) {
  // Canvas output is already sRGB. OpenNetPDF's baseline JPEG writer does not need the redundant ICC marker.
  const bytes = atob(base64);
  const segments = [bytes.slice(0, 2)];
  for (let offset = 2; offset + 4 <= bytes.length;) {
    if (bytes.charCodeAt(offset) !== 255) break;
    const marker = bytes.charCodeAt(offset + 1);
    if (marker === 218) return btoa(segments.join('') + bytes.slice(offset));
    const size = (bytes.charCodeAt(offset + 2) << 8) | bytes.charCodeAt(offset + 3);
    const end = offset + 2 + size;
    if (size < 2 || end > bytes.length) break;
    const icc = marker === 226 && bytes.startsWith('ICC_PROFILE\0', offset + 4);
    if (marker !== 225 && !icc) segments.push(bytes.slice(offset, end));
    offset = end;
  }
  throw Error('The browser could not encode a baseline JPEG.');
}

function clipsFor(item: PhotoItem, images: Set<PhotoCommand>) {
  const clips = new Map<PhotoCommand, number[]>();
  const stack: ClipState[] = [];
  let state: ClipState = {matrix: new DOMMatrix(), paths: []};
  let path: DOMPoint[] = [];

  function addPoints(values: number[]) {
    for (let index = 0; index < values.length; index += 2)
      path.push(new DOMPoint(values[index], values[index + 1]).matrixTransform(state.matrix));
  }

  for (const command of item.commands) {
    switch (command.op) {
      case 'push': stack.push(state); break;
      case 'pop': state = stack.pop() ?? state; break;
      case 'matrix': state = {...state, matrix: state.matrix.multiply(new DOMMatrix(command.values))}; break;
      case 'move':
      case 'line':
      case 'curve': addPoints(command.values); break;
      case 'clip':
        if (path.length) state = {...state, paths: [...state.paths, path]};
        path = [];
        break;
      case 'fill':
      case 'stroke':
      case 'end':
      case 'gradient-fill':
      case 'gradient-alpha-fill': path = []; break;
      case 'image':
        if (images.has(command) && state.paths.length) {
          const inverse = state.matrix.inverse();
          let left = -Infinity, bottom = -Infinity, right = Infinity, top = Infinity;
          for (const polygon of state.paths) {
            let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
            for (const point of polygon) {
              const {x, y} = point.matrixTransform(inverse);
              minX = Math.min(minX, x); minY = Math.min(minY, y);
              maxX = Math.max(maxX, x); maxY = Math.max(maxY, y);
            }
            left = Math.max(left, minX); bottom = Math.max(bottom, minY);
            right = Math.min(right, maxX); top = Math.min(top, maxY);
          }
          if (right > left && top > bottom && [left, bottom, right, top].every(Number.isFinite))
            clips.set(command, [left, bottom, right, top]);
        }
        break;
    }
  }
  return clips;
}

function fitImage(command: PhotoCommand, clip: number[] | undefined, width: number, height: number) {
  const [x, y, oldWidth, oldHeight] = command.values;
  // A clip fully covered by the old photo is its crop aperture. Broader ancestor
  // clips are not the image frame and must never grow a smaller placed image.
  const covers = clip && x <= clip[0] + .002 && y <= clip[1] + .002
    && x + oldWidth >= clip[2] - .002 && y + oldHeight >= clip[3] - .002;
  if (!covers) {
    const scale = Math.min(oldWidth / width, oldHeight / height);
    const w = width * scale, h = height * scale;
    return [x + (oldWidth - w) / 2, y + (oldHeight - h) / 2, w, h].map(quantize);
  }
  const [left, bottom, right, top] = clip;
  const frameW = right - left, frameH = top - bottom;
  const oldExcessX = oldWidth - frameW, oldExcessY = oldHeight - frameH;
  const focusX = oldExcessX > .002 ? clamp((left - x) / oldExcessX) : .5;
  const focusY = oldExcessY > .002 ? clamp((y + oldHeight - top) / oldExcessY) : .5;
  const zoom = Math.max(1, Math.min(oldWidth / frameW, oldHeight / frameH));
  const fit = Math.max(frameW / width, frameH / height) * zoom;
  const w = width * fit, h = height * fit;
  return [left - (w - frameW) * focusX, top - h + (h - frameH) * focusY, w, h].map(quantize);
}

export function replacePhotoUses(uses: PhotoAttachment[], key: string, width: number, height: number) {
  const grouped = new Map<PhotoItem, Set<PhotoCommand>>();
  for (const {entry, command} of uses) {
    const commands = grouped.get(entry) ?? new Set<PhotoCommand>();
    commands.add(command);
    grouped.set(entry, commands);
  }
  for (const [entry, images] of grouped) {
    if (!entry.crop && entry.kind === 'image' && entry.commands.length === 1 && images.has(entry.commands[0])) {
      entry.crop = beginCrop(entry, entry.commands[0]);
      entry.crop.fit = 'contain';
    }
    if (entry.crop && images.size === 1 && entry.commands.filter(command => command.op === 'image').length === 1) {
      entry.crop.aspect = quantize(width / height);
      applyCrop(entry, key);
      continue;
    }
    const clips = clipsFor(entry, images);
    for (const image of images) {
      image.values = fitImage(image, clips.get(image), width, height);
      image.text = key;
    }
  }
}

export function photoSourcePair(entries: PhotoItem[]) {
  if (entries.length !== 2) return null;
  const pair: PhotoSource[] = [];
  for (const entry of entries) {
    if (entry.kind !== 'image' || entry.locked || entry.hidden) return null;
    const images = entry.commands.filter(command => command.op === 'image');
    if (images.length !== 1) return null;
    const [command] = images;
    if (!command.text) return null;
    pair.push({entry, command, key: command.text});
  }
  return pair[0].key === pair[1].key ? null : pair;
}

export async function preparePhotoSwap(pair: PhotoSource[], images: ImageMap) {
  const sources = pair.map(({key}) => photoUrl(images, key));
  const frames = pair.map(({entry, command}) => {
    const copy = {...entry, commands: structuredClone(entry.commands), crop: structuredClone(entry.crop)};
    return {entry: copy, command: copy.commands[entry.commands.indexOf(command)]};
  });
  const sizes = await Promise.all(sources.map(photoDimensions));
  return frames.map((frame, index) => {
    const next = 1 - index;
    replacePhotoUses([frame], pair[next].key, sizes[next].width, sizes[next].height);
    return {commands: frame.entry.commands, crop: frame.entry.crop};
  });
}
