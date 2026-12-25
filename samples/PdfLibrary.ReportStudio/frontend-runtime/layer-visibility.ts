import {captionPhotos} from './photo-captions.js';
import {validPageId} from './navigation.js';
import {validText} from './report-text.js';

import type {RepeatRecord, SceneLayer, ScenePage, VisibilityOperator, VisibilityRule} from './scene-model.js';

type RecordContext = Pick<RepeatRecord, 'tableId' | 'row'>;
type Column = {id: string; label: string; calculation?: unknown};
type Table = {name: string; rows: string[][]; columns: Column[]};
export type Tables = Readonly<Record<string, Table>>;
type LayerOwner = {items: SceneLayer[]; repeatRecord?: RecordContext};
type VisibilityReport = {pages: ScenePage[]; masters?: LayerOwner[]; graphics?: LayerOwner[]; tables?: Tables};
type Visibility = 'visible' | 'hidden' | 'missing';

export const visibilityOperators = ['equals', 'differs', 'filled', 'blank'] as const satisfies readonly VisibilityOperator[];
export const visibilityTextLimit = 256;
const recordContexts = new WeakMap<VisibilityRule, RecordContext>();

export function validVisibilityRule(rule: unknown): rule is VisibilityRule {
  if (!rule || typeof rule !== 'object') return false;
  const {tableId, columnId, record, operator, value} = rule as Partial<Record<keyof VisibilityRule, unknown>>;
  if (!validPageId(tableId) || !validPageId(columnId) || (record !== undefined && record !== true)) return false;
  if (operator === 'equals' || operator === 'differs')
    return typeof value === 'string' && !!value.trim() && validText(value, visibilityTextLimit);
  return (operator === 'filled' || operator === 'blank') && value === undefined;
}

function sourceColumn(table: Table, id: string) {
  if (table?.rows.length !== 1) return -1;
  return table.columns.findIndex((column, index) => index > 0 && column.id === id && !column.calculation);
}

export function visibilitySources(tables: Tables) {
  return Object.entries(tables).flatMap(([tableId, table]) => table.rows.length === 1
    ? table.columns.slice(1).filter(column => !column.calculation).map(column => ({
      tableId, columnId: column.id, label: table.name + ' · ' + column.label
    })) : []);
}

export function syncRecordVisibility(items: SceneLayer[], record?: RecordContext | null) {
  for (const item of items) {
    const rule = item.visibilityRule;
    if (rule?.record) {
      if (record) recordContexts.set(rule, record);
      else recordContexts.delete(rule);
    }
    if (item.children?.length) syncRecordVisibility(item.children, record);
  }
}

export function conditionResult(rule: VisibilityRule | undefined, tables?: Tables,
  record: RecordContext | null | undefined = rule && recordContexts.get(rule)): Visibility {
  if (!rule) return 'visible';
  const table = tables && Object.hasOwn(tables, rule.tableId) ? tables[rule.tableId] : undefined;
  if (!table) return 'missing';
  const row = rule.record ? (record?.tableId === rule.tableId ? table.rows[record.row] : undefined) : table.rows[0];
  const index = rule.record ? table.columns.findIndex(column => column.id === rule.columnId && !column.calculation)
    : sourceColumn(table, rule.columnId);
  if (index === -1 || !row) return 'missing';
  const actual = row[index].trim().normalize('NFC');
  const expected = rule.value?.trim().normalize('NFC');
  const matches = rule.operator === 'filled' ? !!actual : rule.operator === 'blank' ? !actual
    : rule.operator === 'equals' ? actual === expected : actual !== expected;
  return matches ? 'visible' : 'hidden';
}

export function layerHidden(item: SceneLayer, tables?: Tables, record?: RecordContext | null) {
  return Boolean(item.hidden) || conditionResult(item.visibilityRule, tables, record) === 'hidden';
}

function* reportLayers(report: VisibilityReport) {
  function* visit(items: SceneLayer[], record: RecordContext | null): Generator<{layer: SceneLayer; hidden: boolean}> {
    const photos = captionPhotos(items);
    for (const layer of items) {
      const photo = photos.get(layer);
      yield {layer, hidden: layerHidden(layer, report.tables, record) || Boolean(photo && layerHidden(photo, report.tables, record))};
      if (layer.children?.length) yield* visit(layer.children, record);
    }
  }
  for (const owner of [...report.pages, ...(report.masters ?? []), ...(report.graphics ?? [])])
    yield* visit(owner.items, owner.repeatRecord ?? null);
}

export function applyRecordLayerVisibility(report: VisibilityReport) {
  for (const {layer, hidden} of reportLayers(report))
    if (hidden) layer.hidden = true;
}

export function resolveOutputVisibility<Report extends VisibilityReport>(report: Report): Report {
  const visible = report.pages.map(page => conditionResult(page.visibilityRule, report.tables) !== 'hidden');
  if (!visible.some(Boolean)) throw Error('Current data excludes every page. Keep at least one page in the report.');
  const omitted = new Set(report.pages.flatMap((page, index) => page.id && !visible[index] ? [page.id] : []));
  let hidesLayers = false;
  for (const {layer, hidden} of reportLayers(report)) {
    if (layer.hidden || !hidden) continue;
    hidesLayers = true;
    break;
  }
  if (visible.every(Boolean) && !hidesLayers) return report;

  const projected = structuredClone(report);
  projected.pages = projected.pages.filter((_, index) => visible[index]);
  for (const {layer, hidden} of reportLayers(projected)) {
    if (hidden) layer.hidden = true;
    if (layer.link?.target && omitted.has(layer.link.target)) delete layer.link;
  }
  return projected;
}

export function printedPageIndex(output: Pick<VisibilityReport, 'pages'>, id?: string, recordKey?: string) {
  if (recordKey !== undefined) {
    const index = output.pages.findIndex(page => page.repeatRecord && page.repeatRecord.pageId === id && page.repeatRecord.key === recordKey);
    if (index >= 0) return index;
  }
  return output.pages.findIndex(page => page.id === id);
}

export function proofPageIndex(output: Pick<VisibilityReport, 'pages'>, source: Pick<VisibilityReport, 'pages'>, index: number, recordKey?: string) {
  if (recordKey !== undefined) {
    const printed = printedPageIndex(output, source.pages[index].id, recordKey);
    if (printed >= 0) return printed;
  }
  const indexes = new Map(output.pages.map((page, position) => [page.id, position]));
  for (let current = index; current < source.pages.length; current++) {
    const found = indexes.get(source.pages[current].id);
    if (found !== undefined) return found;
  }
  for (let current = index - 1; current >= 0; current--) {
    const found = indexes.get(source.pages[current].id);
    if (found !== undefined) return found;
  }
  return 0;
}
