import {recordPhotoFrames} from './record-photo-inputs.js';
import {photoDimensions, photoUrl, replacePhotoUses, samplePhotos} from './photo-assets.js';

import type {PhotoItem, PhotoPage, PhotoReport, PhotoSize} from './photo-model.js';

type Source = {key?: string; issue?: string};
type Dimensions = {url: string; pending: Promise<void>; size?: PhotoSize; issue?: string; refresh?: boolean};

const maxDimensionEntries = 24;
const dimensions = new Map<string, Dimensions>();

export function recordPhotoSource(report: PhotoReport, owner: PhotoPage, item: PhotoItem, previewRow = 0): Source {
  const binding = item.recordPhoto;
  if (!binding) return {};
  const record = owner.repeatRecord ?? (owner.repeatFor && {tableId: owner.repeatFor.tableId, row: previewRow});
  const table = report.tables[binding.tableId];
  const index = table?.columns.findIndex(column => column.id === binding.columnId && !column.calculation) ?? -1;
  if (!table || record?.tableId !== binding.tableId || index < 0)
    return {issue: 'Choose an image key column from this repeating page’s dataset.'};
  const key = table.rows[record.row]?.[index].trim();
  if (!key) return {};
  if (!Object.hasOwn(samplePhotos, key) && !Object.hasOwn(report.images, key))
    return {issue: 'Image key “' + key + '” is missing from the project library.'};
  return {key};
}

function dimensionEntry(images: PhotoReport['images'], key: string): Dimensions {
  const url = photoUrl(images, key);
  let entry = dimensions.get(key);
  if (entry?.url !== url) {
    const next: Dimensions = {url, pending: photoDimensions(url).then(size => {
      next.size = size;
    }, () => {
      next.issue = 'Image “' + key + '” could not be opened.';
    })};
    entry = next;
  }
  dimensions.delete(key);
  dimensions.set(key, entry);
  if (dimensions.size > maxDimensionEntries) {
    const oldest = dimensions.keys().next().value;
    if (oldest !== undefined) dimensions.delete(oldest);
  }
  return entry;
}

function photoArtwork<Item extends PhotoItem>(item: Item, key: string, size: PhotoSize): Item {
  const copy = {...item, commands: structuredClone(item.commands), crop: structuredClone(item.crop)};
  const command = copy.commands.find(command => command.op === 'image');
  if (command) replacePhotoUses([{entry: copy, command}], key, size.width, size.height);
  return copy;
}

export function previewRecordPhoto<Item extends PhotoItem>(report: PhotoReport, owner: PhotoPage, item: Item, row: number, refresh: () => void) {
  if (!item.recordPhoto) return item;
  const {key} = recordPhotoSource(report, owner, item, row);
  if (!key || item.commands.some(command => command.op === 'image' && command.text === key)) return item;
  const entry = dimensionEntry(report.images, key);
  if (!entry.size && !entry.issue && !entry.refresh) {
    entry.refresh = true;
    void entry.pending.then(refresh);
  }
  return entry.size ? photoArtwork(item, key, entry.size) : item;
}

export async function materializeRecordPhotos<T extends PhotoReport>(source: T, signal?: AbortSignal): Promise<T> {
  if (!source.pages.some(owner => [...recordPhotoFrames(owner.items)].length)) return source;
  const report = structuredClone(source);
  for (const owner of report.pages) {
    for (const item of recordPhotoFrames(owner.items, entry => Boolean(entry.hidden))) {
      signal?.throwIfAborted();
      const {key, issue} = recordPhotoSource(report, owner, item);
      if (issue) throw Error(owner.name + ' · ' + item.name + ': ' + issue);
      if (!key) continue;
      const command = item.commands.find(command => command.op === 'image');
      if (!command || command.text === key) continue;
      const entry = dimensionEntry(report.images, key);
      await entry.pending;
      signal?.throwIfAborted();
      if (!entry.size) throw Error(entry.issue);
      replacePhotoUses([{entry: item, command}], key, entry.size.width, entry.size.height);
    }
  }
  return report;
}
