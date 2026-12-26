import type {PhotoCommand, PhotoItem, PhotoPage, PhotoReport} from './photo-model.js';
import {templateKeyPattern} from './template-keys.js';

export type TemplatePhotoView = {
  pages?: PhotoPage[]; masters?: PhotoPage[]; graphics?: PhotoPage[];
  images?: PhotoReport['images'];
};
type TemplatePhotoReport = PhotoReport & TemplatePhotoView & {templateImageAssets?: string[]};
type TemplatePhotoFrame = {entry: PhotoItem; command: PhotoCommand; scope: string};
export type ImageKeys = Readonly<Record<string, string>>;
export type UploadedImage = {jpeg: string} | {png: string};
export type ImageValue = {asset: string} | UploadedImage | null;
export type ImageValues = Readonly<Record<string, ImageValue>>;

import {isPngPhoto} from './image-source.js';
import {maxPhotoCharacters, maxPhotoInputPixels, photoCatalog, photoDimensions, photoUrl, readPhoto, replacePhotoUses, samplePhotos,
  withinImageBudget} from './photo-assets.js';

const base64 = /^[a-zA-Z0-9+/]+={0,2}$/;
const formats = {jpeg: 'image/jpeg', png: 'image/png'} as const;

export function validImageSlot(key: unknown): key is string {
  return typeof key === 'string' && templateKeyPattern.test(key);
}

export function templatePhotoFrames(report: TemplatePhotoView) {
  const list: TemplatePhotoFrame[] = [];
  function visit(items: PhotoItem[], scope: string) {
    for (const entry of items) {
      if (entry.kind === 'image') {
        const commands = entry.commands.filter(command => command.op === 'image');
        if (commands.length === 1) list.push({entry, command: commands[0], scope});
      }
      if (entry.children) visit(entry.children, scope);
    }
  }
  report.pages?.forEach((page, index) => visit(page.items, (index + 1) + ' · ' + page.name));
  for (const [kind, owners] of [['Master', report.masters], ['Graphic', report.graphics]] as const)
    for (const owner of owners ?? []) visit(owner.items, kind + ' · ' + owner.name);
  return list;
}

export function photoSlotKeys(report: TemplatePhotoView, draft?: ImageKeys) {
  const keys = new Set<string>();
  for (const {entry} of templatePhotoFrames(report)) {
    const key = draft && Object.hasOwn(draft, entry.id) ? draft[entry.id] : entry.templateImage;
    if (key === undefined || key === '') continue;
    if (!validImageSlot(key)) throw Error('Image keys must start with a letter and use letters, numbers, or underscores.');
    keys.add(key);
  }
  return [...keys];
}

export function setPhotoSlots(report: TemplatePhotoView, draft: ImageKeys) {
  photoSlotKeys(report, draft);
  for (const {entry} of templatePhotoFrames(report)) {
    if (!Object.hasOwn(draft, entry.id)) continue;
    if (draft[entry.id]) entry.templateImage = draft[entry.id];
    else delete entry.templateImage;
  }
}

export function imageInputSchema() {
  return {anyOf: [
    {type: 'null', description: 'Keep this frame’s image from the template.'},
    {type: 'object', additionalProperties: false, required: ['asset'],
      properties: {asset: {type: 'string', description: 'Image key in the template library or a Folio sample image.'}}},
    ...Object.entries(formats).map(([key, mime]) => ({type: 'object', additionalProperties: false, required: [key],
      properties: {[key]: {type: 'string', contentEncoding: 'base64', contentMediaType: mime, maxLength: maxPhotoCharacters}}}))
  ]};
}

export function validatePhotoInput(report: TemplatePhotoView, values: Readonly<Record<string, unknown>>): asserts values is ImageValues {
  for (const [key, value] of Object.entries(values)) {
    if (value === null) continue;
    if (value && typeof value === 'object' && Object.keys(value).length === 1) {
      if ('asset' in value && typeof value.asset === 'string' &&
          (Object.hasOwn(samplePhotos, value.asset) || Object.hasOwn(report.images ?? {}, value.asset))) continue;
      const [[format, data]] = Object.entries(value);
      if (Object.hasOwn(formats, format) && typeof data === 'string' && data.length > 0 && data.length <= maxPhotoCharacters &&
          data.length % 4 === 0 && base64.test(data)) continue;
    }
    throw Error('Image “' + key + '” needs a library asset key, base64 JPEG or PNG within the image budget, or null.');
  }
}

function jpegPixels(bytes: Uint8Array) {
  if (bytes[0] !== 255 || bytes[1] !== 216) return 0;
  for (let offset = 2; offset + 4 <= bytes.length;) {
    if (bytes[offset++] !== 255) return 0;
    while (bytes[offset] === 255) offset++;
    const marker = bytes[offset++];
    const length = bytes[offset] * 256 + bytes[offset + 1];
    if (!Number.isInteger(length) || length < 2 || offset + length > bytes.length) return 0;
    if (marker === 192 || marker === 193 || marker === 194) {
      if (length < 8) return 0;
      const height = bytes[offset + 3] * 256 + bytes[offset + 4];
      const width = bytes[offset + 5] * 256 + bytes[offset + 6];
      return width * height;
    }
    if (marker === 218 || marker === 217) return 0;
    offset += length;
  }
  return 0;
}

function pngPixels(bytes: Uint8Array) {
  if (bytes.length < 24) return 0;
  const header = new DataView(bytes.buffer, bytes.byteOffset, 24);
  if (header.getUint32(0) !== 0x89504e47 || header.getUint32(4) !== 0x0d0a1a0a
      || header.getUint32(8) !== 13 || header.getUint32(12) !== 0x49484452) return 0;
  return header.getUint32(16) * header.getUint32(20);
}

export async function applyTemplateImages(report: TemplatePhotoReport, values?: ImageValues) {
  if (!values || !Object.values(values).some(value => value !== null)) return;
  validatePhotoInput(report, values);
  const frames = templatePhotoFrames(report);
  const generated = new Set(report.templateImageAssets ?? []);
  const assets = {...report.images}, names = {...report.imageNames};
  const collections = photoCatalog(report);
  const requestedAssets = new Set(Object.values(values).flatMap(value => value && 'asset' in value ? [value.asset] : []));
  for (const asset of collections) if (asset.recordUses.length) requestedAssets.add(asset.key);
  for (const [slot, value] of Object.entries(values)) {
    if (value === null) continue;
    const uses = frames.filter(({entry}) => entry.templateImage === slot);
    if (!uses.length) continue;
    if ('asset' in value) {
      const {width, height} = await photoDimensions(photoUrl(assets, value.asset));
      replacePhotoUses(uses, value.asset, width, height);
      continue;
    }
    const format = 'png' in value ? 'png' : 'jpeg';
    const data = 'png' in value ? value.png : value.jpeg;
    const bytes = Uint8Array.from(atob(data), character => character.charCodeAt(0));
    const png = format === 'png', pixels = png ? pngPixels(bytes) : jpegPixels(bytes);
    if (!pixels || pixels > maxPhotoInputPixels)
      throw Error('Image “' + slot + '” needs a valid ' + format.toUpperCase() + ' of at most 14 megapixels.');
    const photo = await readPhoto(new File([bytes], slot + '.' + format, {type: formats[format]}), {print: true, png});
    const previous = uses[0].command.text;
    const existing = collections.find(asset => asset.key === previous);
    const compatible = previous && generated.has(previous) && !requestedAssets.has(previous) && existing?.uses.every(({entry}) => entry.templateImage === slot);
    const key = compatible ? previous : 'upload-' + crypto.randomUUID();
    assets[key] = photo.data;
    names[key] = photo.name;
    generated.add(key);
    replacePhotoUses(uses, key, photo.width, photo.height);
  }

  const retained = new Set(photoCatalog({...report, images: assets}).filter(asset => asset.uses.length || asset.recordUses.length).map(asset => asset.key));
  for (const key of generated) {
    if (retained.has(key)) continue;
    delete assets[key];
    delete names[key];
    generated.delete(key);
  }
  if (!withinImageBudget(assets)) throw Error('The template images exceed the project image budget.');
  report.images = assets;
  report.imageNames = names;
  report.templateImageAssets = [...generated];
}

export async function readTemplatePhoto(file: File): Promise<UploadedImage> {
  const {data} = await readPhoto(file, {print: true});
  return isPngPhoto(data) ? {png: data} : {jpeg: data};
}
