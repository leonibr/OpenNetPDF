import {validPaintColor} from './paint-colors.js';
import {emptyPage} from './page-authoring.js';
import {safeArea} from './page-layout.js';
import type {EditableProject} from './project-state.js';
import {newItem} from './scene.js';
import type {SceneLayer, TableFrame} from './scene-model.js';
import {tableCalculationSources} from './table-calculations.js';
import {tableFrames} from './table-links.js';
import type {Table} from './table-model.js';
import {printTableRows} from './table-print-view.js';

type TableLayer = SceneLayer & {tableFrame: TableFrame};

export const tableFrameFields = [
  {key: 'width', label: 'Frame width (pt)', min: 40, max: 2880},
  {key: 'height', label: 'Frame height (pt)', min: 8, max: 2880},
  {key: 'fontSize', label: 'Type size (pt)', min: 5, max: 36},
  {key: 'padding', label: 'Cell padding (pt)', min: 1, max: 24},
  {key: 'rowHeight', label: 'Minimum row (pt)', min: 8, max: 400}
] as const;
export type TableFrameNumber = typeof tableFrameFields[number]['key'];

export type TableFrameEdit =
  | {type: 'number'; key: TableFrameNumber; value: number}
  | {type: 'color'; key: 'headerFill' | 'headerText'; value: string}
  | {type: 'stripe'; enabled: boolean};
export type TableInspectorCommand = TableFrameEdit | {type: 'data'; id: string} | {type: 'next'};

function followingFrame(report: EditableProject, frame: TableFrame) {
  return tableFrames(report, frame.tableId).find(candidate => candidate.frame.order === frame.order + 1);
}

function calculationTables(report: EditableProject, table: Table, tableId: string) {
  return [...new Set(tableCalculationSources(table))].filter(id => id !== tableId && !!report.tables[id]);
}

export function tableFrameInspector(report: EditableProject, {id, tableFrame: frame}: TableLayer, printedRows?: number) {
  const table = report.tables[frame.tableId];
  if (!table) return null;
  const total = printedRows ?? printTableRows(table).length;
  const range = (frame.end ?? 0) > (frame.first ?? 0) ? 'Rows ' + ((frame.first ?? 0) + 1) + '–' + frame.end + ' of ' + total
    : table.printView?.filter && !total && table.rows.length ? 'No rows match the print filter.' : 'No body rows fit here.';
  const filtered = table.rows.length - total;
  const paginates = report.templateInputs?.some(input => input.tableId === frame.tableId && input.paginate);
  const overflow = frame.overflow ?? 0;
  const summary = range + (filtered > 0 && total > 0 ? ' · ' + filtered + ' filtered out' : '')
    + (overflow ? ' · ' + overflow + (paginates ? ' reserved for continuation in Print Proof' : ' overset') : '');
  return {
    id, tableId: frame.tableId, summary, overset: overflow > 0 && !paginates,
    hasNext: !!followingFrame(report, frame),
    sources: calculationTables(report, table, frame.tableId).map(id => ({id, name: report.tables[id].name})),
    values: {width: Number(frame.width.toFixed(2)), height: Number(frame.height.toFixed(2)),
      fontSize: table.fontSize, padding: table.padding, rowHeight: table.rowHeight},
    headerFill: table.headerFill, headerText: table.headerText, stripe: !!table.stripe
  };
}

export type TableFrameInspectorState = NonNullable<ReturnType<typeof tableFrameInspector>>;

export function canEditTableData(report: EditableProject, frame: TableFrame, id: string) {
  const table = report.tables[frame.tableId];
  return !!table && (id === frame.tableId || calculationTables(report, table, frame.tableId).includes(id));
}

export function planTableFrameEdit(report: EditableProject, {tableFrame: frame}: TableLayer, edit: TableFrameEdit) {
  const table = report.tables[frame.tableId];
  if (!table) return;
  if (edit.type === 'stripe' && typeof edit.enabled === 'boolean') return () => { table.stripe = edit.enabled; };
  if (edit.type === 'color' && validPaintColor(edit.value)) return () => { table[edit.key] = edit.value; };
  if (edit.type !== 'number' || !Number.isFinite(edit.value)) return;
  const field = tableFrameFields.find(({key}) => key === edit.key);
  if (!field) return;
  const value = Number(Math.max(field.min, Math.min(field.max, edit.value)).toFixed(6));
  const {key} = field;
  if (key === 'width' || key === 'height') return () => { frame[key] = value; };
  return () => { table[key] = value; };
}

export function planTableContinuation(report: EditableProject, index: number, layer: TableLayer) {
  const frame = layer.tableFrame;
  const following = followingFrame(report, frame);
  if (following) return {type: 'reveal' as const, index: report.pages.findIndex(page => page === following.owner),
    item: following.item};
  const owner = report.pages[index];
  if (!owner || !report.tables[frame.tableId]) return null;
  const next = report.pages[index + 1];
  if (!next && report.pages.length >= 30) return {type: 'limit' as const};

  const destination = next ?? emptyPage(owner, 'Table continuation');
  const area = safeArea(destination, Math.min(36, Math.floor(Math.min(destination.width, destination.height) / 8)));
  const item = {...newItem('table', layer.name + ' continued', []), tableFrame: {
    ...frame, ...area, width: Math.min(frame.width, area.width), order: frame.order + 1, first: 0, end: 0, overflow: 0
  }};
  return {type: 'insert' as const, index: index + 1, item, apply() {
    if (!next) report.pages.push(destination);
    destination.items.push(item);
  }};
}
