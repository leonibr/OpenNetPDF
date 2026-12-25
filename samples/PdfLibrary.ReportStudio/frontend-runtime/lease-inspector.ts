import {makeChartBinding} from './chart-data.js';
import {chartNumber} from './data-values.js';
import {walkItems} from './graphics.js';
import {safeArea} from './page-layout.js';
import {readReserveTable, reserveSlotsIssue, validReserveStudy} from './reserve-study.js';
import type {ReserveOption, ReserveStudy, ReserveTerms} from './sample-report-model.js';
import type {Rect, SceneLayer, ScenePage} from './scene-model.js';
import {newItem} from './scene.js';
import type {Table} from './table-model.js';

export const leaseOptions = [
  {key: 'power', suffix: 'MW', step: 2}, {key: 'energy', suffix: 'MWh', step: 1}, {key: 'lease', suffix: 'lease ($)', step: 1}
] as const;
export const leaseTermNumbers = [
  {key: 'days', label: 'Trial days'}, {key: 'calmEvenings', label: 'Calm evenings'},
  {key: 'shortfallCharge', label: 'Shortfall charge ($/MWh)'}, {key: 'reviewThreshold', label: 'Review threshold (MWh)'}
] as const;

export type LeaseTermNumber = typeof leaseTermNumbers[number]['key'];
export type LeaseMappingNumber = 'first' | 'limit';
type LeaseEdit =
  | {type: 'trial'; index: number}
  | {type: 'option'; index: number; key: keyof ReserveOption; value: number}
  | {type: 'start'; value: string}
  | {type: 'term'; key: LeaseTermNumber; value: number}
  | {type: 'source' | 'manual'; value: string}
  | {type: 'mapping'; key: 'category' | 'series' | 'subtract' | 'unit'; value: string}
  | {type: 'mapping-number'; key: LeaseMappingNumber; value: number};

export type LeaseInspectorCommand = LeaseEdit
  | {type: 'summary'} | {type: 'open-table'} | {type: 'open-lease'} | {type: 'detach-lease'};

type Choice = {key: string; label: string};

function withUnavailable(choices: Choice[], key: string) {
  return choices.some(choice => choice.key === key) ? choices : [{key, label: 'Unavailable'}, ...choices];
}

export function linkedLease(entry: SceneLayer, pages: ScenePage[]) {
  const block = entry.textBlock;
  if (!block?.binding || !block.reserveSource) return null;
  const index = pages.findIndex(page => [...walkItems(page.items)].some(item => item.reserveStudy?.id === block.reserveSource));
  const target = index >= 0 ? [...walkItems(pages[index].items)].find(item => item.reserveStudy?.id === block.reserveSource) : undefined;
  return {index, target, detach() { delete block.reserveSource; block.binding = null; }};
}

export function leaseInspectorState(entry: SceneLayer, pages: ScenePage[], tables: Record<string, Table>) {
  const study = entry.reserveStudy;
  const link = linkedLease(entry, pages);
  if (!study && !link) return null;
  const binding = study?.tableBinding;
  const series = binding?.series[0];
  const table = binding ? tables[binding.tableId] : undefined;
  const columns = (table?.columns ?? []).map(({id, label}, index) => ({key: id, label: label || 'Column ' + (index + 1)}));
  const sources = Object.entries(tables).flatMap(([key, source]) => source.columns.length > 1 || key === binding?.tableId
    ? [{key, label: source.name}] : []);
  return {id: entry.id, study, terms: study?.terms, link: link && {available: !!link.target},
    sources: withUnavailable([{key: '', label: 'Manual shortfalls'}, ...sources], binding?.tableId ?? ''),
    manual: study?.labels.map((label, index) => label + ', ' + study.shortfalls[index]).join('\n') ?? '',
    mapping: binding && series ? {
      binding, series, categories: withUnavailable(columns, binding.category), canOpen: !!table,
      seriesOptions: withUnavailable(columns.filter(({key}) => key !== binding.category), series.column),
      subtractOptions: withUnavailable([{key: '', label: 'No subtraction'}, ...columns.filter(({key}) => key !== binding.category && key !== series.column)],
        series.subtractColumn ?? ''),
      issue: readReserveTable(binding, table).issue
    } : null};
}

export type LeaseInspectorState = NonNullable<ReturnType<typeof leaseInspectorState>>;

const clampWhole = (value: number, min: number, max: number) => Math.min(max, Math.max(min, Math.round(value)));
const optionError = 'Use increasing even MW values, and MWh and lease prices that do not decrease.';
const termError = 'Use a valid start date, with calm evenings no greater than trial days and positive thresholds.';
type LeasePlan = {study: ReserveStudy; message: string} | {error: string} | undefined;

function reviseTerms(study: ReserveStudy, edit: Extract<LeaseEdit, {type: 'start' | 'term'}>): LeasePlan {
  if (!study.terms) return;
  const terms: ReserveTerms = edit.type === 'start' ? {...study.terms, starts: edit.value}
    : {...study.terms, [edit.key]: edit.value};
  const updated = {...study, terms};
  return validReserveStudy(updated) ? {study: updated, message: 'Trial assumptions updated'} : {error: termError};
}

function reviseMapping(study: ReserveStudy, tables: Record<string, Table>,
  edit: Extract<LeaseEdit, {type: 'mapping' | 'mapping-number'}>): LeasePlan {
  const binding = study.tableBinding && structuredClone(study.tableBinding);
  const series = binding?.series[0];
  if (!binding || !series) return;
  if (edit.type === 'mapping-number') {
    if (!Number.isFinite(edit.value)) return;
    binding[edit.key] = edit.key === 'first' ? clampWhole(edit.value, 1, 300) : clampWhole(edit.value, 3, 14);
  } else {
    const {key, value} = edit;
    if (key === 'unit') {
      if (value !== 'MW' && value !== 'MWh') return;
      binding.unit = value;
    } else {
      const columns = tables[binding.tableId]?.columns;
      if (!(key === 'subtract' && !value) && !columns?.some(column => column.id === value)) return;
      if (key === 'category') {
        if (series.column === value) series.column = binding.category;
        if (series.subtractColumn === value) delete series.subtractColumn;
        binding.category = value;
      } else if (key === 'series') {
        if (value === binding.category) return;
        series.column = value;
        if (series.subtractColumn === value) delete series.subtractColumn;
      } else if (!value) delete series.subtractColumn;
      else if (value === binding.category || value === series.column) return;
      else series.subtractColumn = value;
    }
  }
  return {study: {...study, tableBinding: binding}, message: 'Lease data mapping updated'};
}

export function planLeaseEdit(study: ReserveStudy, tables: Record<string, Table>, edit: LeaseEdit): LeasePlan {
  switch (edit.type) {
    case 'trial':
      return Number.isInteger(edit.index) && study.options[edit.index] ? {
        study: {...study, trialIndex: edit.index}, message: 'Trial option updated'
      } : undefined;
    case 'option': {
      if (!Number.isInteger(edit.index) || !study.options[edit.index]) return;
      const options = study.options.map((option, index) => index === edit.index ? {...option, [edit.key]: edit.value} : option);
      const next = {...study, options};
      return validReserveStudy(next) ? {study: next, message: 'Lease scenarios updated'} : {error: optionError};
    }
    case 'start':
    case 'term':
      return reviseTerms(study, edit);
    case 'source': {
      if (!study.terms) return;
      const next = {...study};
      if (!edit.value) delete next.tableBinding;
      else {
        const source = tables[edit.value];
        if (!source || source.columns.length < 2) return;
        const binding = makeChartBinding(edit.value, source);
        next.tableBinding = {...binding, series: binding.series.slice(0, 1), limit: 14, unit: 'MWh'};
      }
      return {study: next, message: 'Lease data source updated'};
    }
    case 'manual': {
      if (!study.terms || study.tableBinding) return;
      const rows = edit.value.trim().split('\n').map(line => line.split(',').map(cell => cell.trim()));
      const labels = rows.map(row => row[0]), shortfalls = rows.map(row => chartNumber(row[1]) ?? NaN);
      const next = {...study, labels, shortfalls};
      return rows.every(row => row.length === 2) && validReserveStudy(next)
        ? {study: next, message: 'Shortfalls updated'} : {error: reserveSlotsIssue};
    }
    case 'mapping':
    case 'mapping-number':
      return reviseMapping(study, tables, edit);
  }
}

export function leaseParagraphs(owner: ScenePage, study: ReserveStudy, choice: 'summary' | 'alternatives' | 'method',
  bounds?: Rect | null) {
  const area = safeArea(owner);
  const top = Math.max(area.y, Math.min(area.y + 42, (bounds?.y ?? area.y + 150) - 142));
  const layouts = {
    summary: [
      {name: 'Trial recommendation', binding: 'reserve-title', baseline: top + 39, size: 38, leading: 44, font: 1},
      {name: 'Trial lease summary', binding: 'reserve-summary', baseline: top + 83, size: 13, leading: 19, font: 0}
    ],
    alternatives: [{name: 'Trial alternatives', binding: 'reserve-alternatives', baseline: area.y + 104, size: 42, leading: 46, font: 1}],
    method: [{name: 'Trial methodology', binding: 'reserve-method', baseline: area.y + area.height - 20, size: 10, leading: 13, font: 0}]
  };
  const reserveSource = study.id ?? crypto.randomUUID();
  const entries = layouts[choice].map(({name, ...layout}) => ({
    ...newItem('paragraph', name, []), textBlock: {text: '', x: area.x, width: area.width, color: 0x0e1a2c, reserveSource, ...layout}
  }));
  const message = {summary: 'Linked trial summary inserted', alternatives: 'Linked alternatives inserted', method: 'Linked methodology inserted'};
  return {reserveSource, entries, message: message[choice]};
}
