import {walkItems} from './graphics.js';
import {validPageId} from './navigation.js';
import {printTableRows, validTablePrintView} from './table-print-view.js';
import {maxReportPages} from './template-pagination.js';

import type {RepeatPage, SceneLayer, ScenePage} from './scene-model.js';
import type {Table} from './table-model.js';
import type {TemplateInput} from './template-data.js';

type RepeatSources = {tables: Readonly<Record<string, Table>>; templateInputs?: readonly TemplateInput[]};
type RepeatingReport = RepeatSources & {pages: ScenePage[]; masters?: ScenePage[]; graphics?: ScenePage[]};

export function validPageRepeat(value: unknown): value is RepeatPage {
  if (!value || typeof value !== 'object') return false;
  const repeat = value as Readonly<Record<string, unknown>>;
  return validPageId(repeat.tableId) && validPageId(repeat.keyColumn)
    && validTablePrintView(repeat.view) && repeat.view?.group === undefined;
}

export function pageRepeatSources(report: RepeatSources) {
  return (report.templateInputs ?? []).flatMap(input => {
    const table = report.tables[input.tableId];
    if (input.mode !== 'dataset' || !table) return [];
    const ids = new Set(input.columns.map(column => column.id));
    return [{id: input.tableId, name: table.name, rows: table.rows.length, columns: table.columns
      .filter(column => ids.has(column.id) && !column.calculation).map(({id, label}) => ({id, label}))}];
  });
}

export function pageRecords(report: RepeatSources, owner?: ScenePage) {
  const repeat = owner?.repeatFor;
  if (!repeat) return [];
  const table = report.tables[repeat.tableId];
  if (!table) return [];
  const column = table.columns.findIndex(field => field.id === repeat.keyColumn);
  if (column < 0) return [];
  if (!repeat.view) return table.rows.map((cells, row) => ({row, key: cells[column].trim().normalize('NFC')}));
  const rowNumbers = new Map(table.rows.map((cells, row) => [cells, row]));
  return printTableRows({...table, printView: repeat.view})
    .map(cells => {
      const row = rowNumbers.get(cells);
      if (row === undefined) throw Error('A repeating page refers to an unavailable dataset row.');
      return {row, key: cells[column].trim().normalize('NFC')};
    });
}

export function pageRepeatMappingIssue(repeat: RepeatPage, source?: ReturnType<typeof pageRepeatSources>[number]) {
  const hasColumn = (id: string) => source?.columns.some(column => column.id === id);
  if (!hasColumn(repeat.keyColumn)) return 'Choose a registered dataset and key column.';
  if (repeat.view?.filter && !hasColumn(repeat.view.filter.columnId)) return 'The page filter column is unavailable.';
  if (repeat.view?.sort && !hasColumn(repeat.view.sort.columnId)) return 'The page sort column is unavailable.';
  return '';
}

export function repeatPageIssue(items: readonly SceneLayer[]) {
  for (const item of walkItems(items)) {
    if (item.textBlock?.thread || item.tableFrame)
      return 'A repeating page needs independent text frames. Put running stories and table frames on regular pages.';
  }
  return '';
}

export function repeatRecordFieldIssue(items: readonly SceneLayer[], tableId?: string) {
  for (const item of walkItems(items)) {
    if (item.textBlock?.dataText?.fields.some(field => field.kind === 'record' && field.tableId !== tableId))
      return 'Update or detach the current-record text fields before changing this page’s repeat source.';
    if (item.recordPhoto && item.recordPhoto.tableId !== tableId)
      return 'Update or remove record photo bindings before changing this page’s repeat source.';
    if (item.visibilityRule?.record && item.visibilityRule.tableId !== tableId)
      return 'Update or remove current-record visibility rules before changing this page’s repeat source.';
  }
  return '';
}

export function repeatedOutput<Report extends RepeatingReport>(report: Report): Report {
  if (!report.pages.some(page => page.repeatFor)) return report;
  const sources = new Map(pageRepeatSources(report).map(source => [source.id, source]));
  const plans = report.pages.map(page => {
    const repeat = page.repeatFor;
    if (!repeat) return null;
    const issue = repeatPageIssue(page.items) || repeatRecordFieldIssue(page.items, repeat.tableId);
    if (issue) throw Error('“' + page.name + '” · ' + issue);
    const source = sources.get(repeat.tableId);
    const mappingIssue = pageRepeatMappingIssue(repeat, source);
    if (mappingIssue || !source) throw Error('“' + page.name + '” · ' + mappingIssue);
    const seen = new Set<string>();
    const records = pageRecords(report, page);
    for (const {key, row} of records) {
      if (!key || seen.has(key))
        throw Error('“' + source.name + '” needs a unique, nonblank page key for each included record. Check row ' + (row + 1) + '.');
      seen.add(key);
    }
    return records;
  });
  const pages = plans.reduce((count, plan) => count + (plan?.length ?? 1), 0);
  if (pages > maxReportPages) throw Error('Repeating pages would exceed the ' + maxReportPages + '-page limit.');
  if (!pages) throw Error('No records produce a page. Supply at least one row or keep a regular page.');
  const output = structuredClone(report);
  const omitted = new Set(output.pages.filter((_, index) => plans[index]?.length === 0).map(page => page.id));
  output.pages = output.pages.flatMap((page, index) => {
    const records = plans[index];
    const repeat = page.repeatFor;
    if (!records || !repeat) return [page];
    return records.map(({key, row}, ordinal) => {
      const copy = structuredClone(page);
      if (ordinal > 0) {
        copy.id = crypto.randomUUID();
        delete copy.proofNotes;
      }
      copy.repeatRecord = {pageId: page.id, key, tableId: repeat.tableId, row};
      copy.name = page.name + ' · ' + key.replace(/\s+/g, ' ').slice(0, 120).replace(/[\ud800-\udbff]$/, '');
      delete copy.repeatFor;
      for (const item of walkItems(copy.items)) {
        if (ordinal > 0 && item.link && item.link.target === page.id) item.link.target = copy.id;
        for (const field of item.textBlock?.dataText?.fields ?? []) {
          if (field.kind === 'record') field.recordRow = row;
        }
      }
      return copy;
    });
  });
  if (omitted.size)
    for (const owner of [...output.pages, ...(output.masters ?? []), ...(output.graphics ?? [])])
      for (const item of walkItems(owner.items))
        if (item.link?.target != null && omitted.has(item.link.target)) delete item.link;
  return output;
}
