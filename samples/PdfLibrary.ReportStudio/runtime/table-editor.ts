import {fieldCurrencies, fieldLocales, formatFieldValue, validFieldFormat, type FieldFormat} from './field-format.js';
import {safeArea} from './page-layout.js';
import type {EditableProject} from './project-state.js';
import {newItem} from './scene.js';
import type {SceneLayer, ScenePage, TableFrame} from './scene-model.js';
import {canEditTableData, planTableFrameEdit, tableFrameInspector, type TableInspectorCommand} from './table-frame-inspector.js';
import {maxTableHighlights, tableHighlightIssue, validTableHighlights, type HighlightRule} from './table-highlights.js';
import type {Table} from './table-model.js';
import {printTableRows, tablePrintIssue, validTablePrintView, type TablePrintView} from './table-print-view.js';
import {newTable} from './tables.js';

type TableLayer = SceneLayer & {tableFrame: TableFrame};
type Location = {
  report: EditableProject;
  owner: ScenePage;
  layers: SceneLayer[];
  selection: SceneLayer[];
  blocked: boolean;
  dragging: boolean;
};
type Options = {
  current: () => Location | null;
  change: (apply: () => void, message?: string) => void;
  feedback: (message: string) => void;
  select: (id: string) => void;
  next: (entry: TableLayer) => void;
  showSheet: (request: TableSheetRequest) => void;
  highlightsSaved: () => void;
};

export type NewTable = {name: string; columns: number; rows: number};
export type TableSheetRequest = {
  id: string;
  sources: Readonly<Record<string, Table>>;
  issue: () => string | undefined;
  apply: (table: Table) => void;
};
export type TableFrameCommand = {id: string; command: TableInspectorCommand};
export type TablePrintEdit = {id: string; view: TablePrintView | null};
export type TableHighlightsEdit = {id: string; rules: HighlightRule[]};
export type TableColumnFormatEdit = {id: string; column: string; format?: FieldFormat};

function isTableLayer(entry: SceneLayer | null | undefined): entry is TableLayer {
  return Boolean(entry?.tableFrame && !entry.locked);
}

export function tablePanelStates(report: EditableProject, entry: SceneLayer | null) {
  const empty = {frame: null, print: null, highlights: null, columns: null};
  if (!isTableLayer(entry)) return empty;
  const table = report.tables[entry.tableFrame.tableId];
  if (!table) return empty;
  const {id} = entry;
  const rows = printTableRows(table);
  return {
    frame: tableFrameInspector(report, entry, rows.length),
    print: {id, columns: table.columns, view: table.printView, issue: tablePrintIssue(table)},
    highlights: {id, columns: table.columns, rules: table.highlights ?? [], maxRules: maxTableHighlights,
      issue: tableHighlightIssue(table)},
    columns: {id, columns: table.columns.map(({id, label, format}, index) => ({
      id, label: label || 'Column ' + (index + 1), format, sample: rows.find(row => row[index].trim())?.[index].trim()
    })), locales: fieldLocales, currencies: fieldCurrencies, preview: formatFieldValue}
  };
}

export type TablePanels = ReturnType<typeof tablePanelStates>;

export function tableEditor(options: Options) {
  function selected(id: string) {
    const location = options.current();
    const entry = location?.selection[0];
    if (!location || location.blocked || location.selection.length !== 1 || !isTableLayer(entry) || entry.id !== id)
      return null;
    return {...location, entry, table: location.report.tables[entry.tableFrame.tableId]};
  }

  function insert({name, columns, rows}: NewTable) {
    const location = options.current();
    if (!location) return false;
    const {report, owner, layers} = location;
    const area = safeArea(owner, Math.min(36, Math.floor(Math.min(owner.width, owner.height) / 8)));
    const tableFrame = {...area, tableId: crypto.randomUUID(), height: Math.min(area.height, 260),
      order: 0, first: 0, end: 0, overflow: 0};
    const entry: TableLayer = {...newItem('table', name, []), tableFrame};
    const table = newTable(name, columns, rows);
    options.change(() => {
      report.tables[tableFrame.tableId] = table;
      layers.push(entry);
      options.select(entry.id);
    }, 'Table inserted');
    return true;
  }

  function openSheet(id: string) {
    const report = options.current()?.report;
    const table = report?.tables[id];
    if (!report || !table) return;
    const issue = () => options.current()?.report !== report || report.tables[id] !== table
      ? 'The source table changed. Reopen Table data to edit it.' : undefined;
    options.showSheet({id, sources: report.tables, issue, apply(draft) {
      const stale = issue();
      if (stale) {
        options.feedback(stale);
        return;
      }
      options.change(() => {report.tables[id] = draft;}, 'Table data updated');
    }});
  }

  function frame({id, command}: TableFrameCommand) {
    const target = selected(id);
    if (!target || target.dragging) return;
    const {report, entry} = target;
    if (command.type === 'next') options.next(entry);
    else if (command.type === 'data') {
      if (canEditTableData(report, entry.tableFrame, command.id)) openSheet(command.id);
    } else {
      const apply = planTableFrameEdit(report, entry, command);
      if (apply) options.change(apply);
    }
  }

  function print({id, view}: TablePrintEdit) {
    const table = selected(id)?.table;
    if (!table) return;
    if (view !== null) {
      const issue = validTablePrintView(view) ? tablePrintIssue({...table, printView: view})
        : 'Choose a print filter, sort, or group and complete its settings.';
      if (issue) {options.feedback(issue); return;}
    }
    if (JSON.stringify(table.printView) === JSON.stringify(view ?? undefined)) return;
    options.change(() => {
      if (view) table.printView = view;
      else delete table.printView;
    }, view ? 'Table print view applied' : 'Table print view reset');
  }

  function highlights({id, rules}: TableHighlightsEdit) {
    const table = selected(id)?.table;
    if (!table) return;
    if (!Array.isArray(rules) || !validTableHighlights(rules)) {
      options.feedback('Choose a column, valid comparison, and at least one color for each highlight.');
      return;
    }
    if (JSON.stringify(rules) !== JSON.stringify(table.highlights ?? [])) {
      options.change(() => {
        if (rules.length) table.highlights = structuredClone(rules);
        else delete table.highlights;
      }, 'Table highlights updated');
    }
    options.highlightsSaved();
  }

  function columnFormat({id, column, format}: TableColumnFormatEdit) {
    const target = selected(id)?.table?.columns.find(item => item.id === column);
    if (!target || !validFieldFormat(format) || JSON.stringify(target.format) === JSON.stringify(format)) return;
    options.change(() => {
      if (format) target.format = {...format};
      else delete target.format;
    }, 'Table column format updated');
  }

  return {insert, openSheet, frame, print, highlights, columnFormat};
}
