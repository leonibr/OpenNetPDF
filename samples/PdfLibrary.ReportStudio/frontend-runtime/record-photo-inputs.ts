import {validPageId} from './navigation.js';

import type {PhotoItem, PhotoPage, PhotoReport, RecordPhotoBinding} from './photo-model.js';

export function validRecordPhoto(value: unknown): value is RecordPhotoBinding {
  return typeof value === 'object' && value !== null
    && 'tableId' in value && validPageId(value.tableId) && 'columnId' in value && validPageId(value.columnId);
}

type RecordPhotoItem = PhotoItem & {recordPhoto: RecordPhotoBinding};

export function* recordPhotoFrames(items: PhotoItem[], hidden: (item: PhotoItem) => boolean = () => false): Generator<RecordPhotoItem> {
  for (const item of items) {
    if (hidden(item)) continue;
    if (item.recordPhoto) yield item as RecordPhotoItem;
    if (item.children?.length) yield* recordPhotoFrames(item.children, hidden);
  }
}

export function recordPhotoUses(report: Pick<PhotoReport, 'pages' | 'tables'>) {
  const uses = new Map<string, {owner: PhotoPage; entry: PhotoItem}[]>();
  for (const owner of report.pages ?? []) {
    for (const entry of recordPhotoFrames(owner.items)) {
      const table = report.tables?.[entry.recordPhoto.tableId];
      const column = table?.columns.findIndex(field => field.id === entry.recordPhoto.columnId) ?? -1;
      if (column < 0) continue;
      const keys = new Set(table.rows.map(row => row[column].trim()).filter(Boolean));
      for (const key of keys) {
        const locations = uses.get(key) ?? [];
        locations.push({owner, entry});
        uses.set(key, locations);
      }
    }
  }
  return uses;
}

export function remapRecordPhotoKeys(items: readonly PhotoItem[], tables: PhotoReport['tables'],
  photoKeys: ReadonlyMap<string, string>, copiedTables?: ReadonlySet<string>) {
  if (!photoKeys.size) return;
  const visited = new Map<string, Set<string>>();
  for (const item of items) {
    const binding = item.recordPhoto;
    if (!binding || (copiedTables && !copiedTables.has(binding.tableId))) continue;
    const slots = visited.get(binding.tableId) ?? new Set<string>();
    if (slots.has(binding.columnId)) continue;
    slots.add(binding.columnId);
    visited.set(binding.tableId, slots);
    const table = tables[binding.tableId];
    if (!table) continue;
    const column = table.columns.findIndex(field => field.id === binding.columnId);
    if (column < 0) continue;
    for (const row of table.rows) {
      const mapped = photoKeys.get(row[column].trim());
      if (mapped) row[column] = mapped;
    }
  }
}
