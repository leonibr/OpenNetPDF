import {safeArea} from './page-layout.js';
import {printTableRows} from './table-print-view.js';
import {newItem} from './scene.js';
import {layoutTable, reflowTables} from './tables.js';
import {tableFrames, type TableFrameEntry} from './table-links.js';
import type {SceneLayer, ScenePage, TableFrame} from './scene-model.js';
import type {TemplateInput} from './template-data.js';
import type {Table} from './table-model.js';
import type {DataField} from './data-text.js';

export const maxReportPages = 30;
type ContinuationOrigin = [pageId: string | undefined, tableId: string, offset: number];
type PageableReport = {
  pages: ScenePage[]; masters?: ScenePage[]; graphics?: ScenePage[]; tables: Record<string, Table>;
  templateInputs?: TemplateInput[]; storyFields?: Readonly<Record<string, DataField[]>>;
};
const continuationOrigins = new WeakMap<object, ContinuationOrigin>();

export function continuationOrigin(page: object) {
  return continuationOrigins.get(page);
}

export function paginatedOutput<Report extends PageableReport>(source: Report): Report {
  const tables = new Set((source.templateInputs ?? []).filter(input => input.paginate).map(input => input.tableId));
  if (!tables.size) return source;
  const frames = tableFrames(source).filter(({frame}) => tables.has(frame.tableId));
  const visible = new Set(frames.filter(frame => frame.visible).map(({frame}) => frame.tableId));
  if (!frames.some(({frame, visible: shown}) => visible.has(frame.tableId) && (!shown || frame.overflow))) return source;

  const output = structuredClone(source);
  reflowTables(output, visible);
  const lastFrames = new Map<string, TableFrameEntry>();
  for (const entry of tableFrames(output)) {
    const {frame} = entry;
    if (entry.visible && visible.has(frame.tableId) && frame.overflow) lastFrames.set(frame.tableId, entry);
  }

  const insertions = new Map<ScenePage, ScenePage[]>();
  let pageCount = output.pages.length;
  for (const id of tables) {
    const last = lastFrames.get(id);
    if (!last) continue;
    const {owner, frame, item} = last;
    const sourceTable = output.tables[id];
    const table = {...sourceTable, rows: printTableRows(sourceTable)};
    const pages = insertions.get(owner) ?? [];
    const {width, height, layout, masterId, baselineGrid, backgroundColor} = owner;
    const area = safeArea(owner, Math.min(36, Math.floor(Math.min(width, height) / 8)));
    let first = frame.end;
    if (first === undefined) throw Error('The last table frame has no row range.');
    let order = frame.order;
    while (first < table.rows.length) {
      if (pageCount >= maxReportPages) throw Error('Continuing “' + table.name + '” would exceed the ' + maxReportPages + '-page limit.');
      const continued: TableFrame = {...area, tableId: id, order: ++order, first, overflow: 0};
      const tagged = item.reading?.role === 'Table';
      const {commands, next, tableReading} = layoutTable(table, continued, height, first, false, tagged);
      if (next <= first)
        throw Error('Row ' + (first + 1) + ' of “' + table.name + '” cannot fit within the continuation page margins.');
      continued.end = next;
      const entry: SceneLayer = {...newItem('table', item.name + ' continued', commands), tableFrame: continued};
      if (tagged && item.reading) {
        entry.reading = {...item.reading};
        entry.tableReading = tableReading;
      }
      const continuation = {id: crypto.randomUUID(), name: table.name + ' · Continued', width, height, layout,
        masterId, baselineGrid, backgroundColor, items: [entry]};
      continuationOrigins.set(continuation, [owner.id, id, order - frame.order]);
      pages.push(continuation);
      first = next;
      pageCount++;
    }
    frame.overflow = 0;
    insertions.set(owner, pages);
  }
  output.pages = output.pages.flatMap(page => [page, ...(insertions.get(page) ?? [])]);
  return output;
}
