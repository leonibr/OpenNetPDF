import {chartColors, chartDataset, chartNumber, chartUsesStacks, defaultMarks, makeChartBinding, maxChartRows} from './chart-data.js';
import type {Chart, ChartDataset, ChartBinding, ChartStyle} from './chart-model.js';
import {lineSeriesIds} from './line-chart.js';
import {validPaintColor} from './paint-colors.js';
import {validText} from './report-text.js';
import type {Table} from './table-model.js';

export const chartStyles = [
  ['column', 'Columns'], ['bar', 'Bars'], ['stacked-column', 'Stacked columns'], ['stacked-bar', 'Stacked bars'],
  ['line', 'Line'], ['marks', 'Mark stacks'], ['stacked-marks', 'Stacked marks by series'], ['total', 'Calculated total']
] as const;
type Choice = {value: string; label: string};
type Setting = 'title' | 'unit' | 'accent' | 'label-color' | 'style' | 'axis' | 'source' | 'rows';
export type ChartNumberSetting = 'width' | 'height' | 'first' | 'limit';
type ChartEdit =
  | {type: 'text'; key: Setting; value: string}
  | {type: 'number'; key: ChartNumberSetting; value: number}
  | {type: 'detach'}
  | {type: 'category'; value: string}
  | {type: 'series'; index: number; key: 'column' | 'color' | 'subtractColumn' | 'label'; value: string}
  | {type: 'multiplier'; index: number; value: number}
  | {type: 'floor'; index: number; enabled: boolean}
  | {type: 'reorder-series' | 'remove-series'; index: number}
  | {type: 'add-series'};
export type ChartInspectorCommand = ChartEdit | {type: 'edit-source'};

const round = (value: number) => Number(value.toFixed(6));
const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));
const singleSeries = (style: ChartStyle) => style === 'marks' || style === 'total';
const stackOrder = (style: ChartStyle) => style === 'stacked-marks' || chartUsesStacks(style);

function withUnavailable(options: Choice[], value: string, label = 'Unavailable column') {
  return options.some(choice => choice.value === value) ? options : [{value, label}, ...options];
}

function availableColumn(table: Table, binding: ChartBinding) {
  return binding.series.length < 4 && table.columns.find(column =>
    column.id !== binding.category && !binding.series.some(series => series.column === column.id));
}

export function chartInspectorState(id: string, chart: Chart, tables: Record<string, Table>, dataset?: ChartDataset) {
  const binding = chart.binding;
  const table = binding ? tables[binding.tableId] : undefined;
  const data = chart.dispatchSource ? undefined : dataset ?? chartDataset(chart, table);
  const columns = table?.columns.map(({id, label}, index) => ({value: id, label: label || 'Column ' + (index + 1)})) ?? [];
  const sources = [
    {value: '', label: chart.snapshot ? 'Static snapshot' : 'Manual data'},
    ...Object.entries(tables).map(([value, {name: label}]) => ({value, label}))
  ];
  const linked = binding && table ? {
    category: binding.category,
    categories: withUnavailable(columns, binding.category),
    canAdd: (!singleSeries(chart.style) || !binding.series.length) && !!availableColumn(table, binding),
    series: binding.series.map((series, index) => {
      const used = new Set(binding.series.filter((_, candidate) => index !== candidate).map(other => other.column));
      return {
        ...series, ordinal: index + 1,
        options: withUnavailable(columns.filter(({value}) => value !== binding.category && !used.has(value)), series.column),
        subtract: withUnavailable([{value: '', label: 'No subtraction'}, ...columns.filter(({value}) =>
          value !== binding.category && value !== series.column)], series.subtractColumn ?? ''),
        expanded: stackOrder(chart.style) || singleSeries(chart.style) || !!(series.subtractColumn || series.label || series.multiplier || series.floorAtZero),
        canMove: index > 0 && stackOrder(chart.style)
      };
    })
  } : null;
  return {id, chart, linked, sources: withUnavailable(sources, binding?.tableId ?? '', 'Unavailable data source'),
    labelColor: chart.marks?.ink ?? defaultMarks.ink,
    manual: !binding && !chart.snapshot ? chart.rows.map(row => row.label + ', ' + row.value).join('\n') : null,
    issue: data?.issue || (data?.invalid ? data.invalid + ' invalid numeric cells are displayed as gaps.' : ''),
    rows: linked && data ? 'Plotting ' + data.labels.length + ' of ' + data.total + ' rows. Blank values appear as gaps.'
      : chart.snapshot ? chart.snapshot.labels.length + ' saved rows · ' + chart.snapshot.series.length + ' series' : ''};
}

export type ChartInspectorState = ReturnType<typeof chartInspectorState>;

function manualRows(value: string) {
  const lines = value.trim().split('\n');
  if (lines.length < 1 || lines.length > 20) return null;
  const rows = [];
  for (const line of lines) {
    const split = line.lastIndexOf(',');
    if (split < 0) return null;
    const label = line.slice(0, split).trim().normalize('NFC');
    const number = chartNumber(line.slice(split + 1));
    if (!label || !validText(label, 40) || number == null || !Number.isFinite(number)) return null;
    rows.push({label, value: number});
  }
  return rows;
}

function pruneSeriesAnnotations(chart: Chart) {
  const series = chart.binding?.series ?? [];
  const peak = chart.markTable?.peak;
  if (peak && !series.some(binding => binding.column === peak.column)) delete chart.markTable?.peak;
  const highlight = chart.lineStyle?.highlight;
  if (highlight?.readings)
    highlight.readings = highlight.readings.filter(reading => series.some(binding => binding.column === reading.series));
}

function detach(chart: Chart, tables: Record<string, Table>) {
  const binding = chart.binding;
  if (!binding) return false;
  const {labels, series, tableRows} = chartDataset(chart, tables[binding.tableId]);
  const band = chart.lineStyle?.band;
  const highlight = chart.lineStyle?.highlight;
  const ids = lineSeriesIds(chart, series);
  if (band) {
    const snapshotId = (key: string) => ids.includes(key) ? String(ids.indexOf(key)) : key;
    band.first = snapshotId(band.first);
    band.second = snapshotId(band.second);
  }
  if (highlight?.readings) highlight.readings = highlight.readings.flatMap(reading => {
    const index = ids.indexOf(reading.series);
    return index < 0 ? [] : [{...reading, series: String(index)}];
  });
  chart.snapshot = tableRows ? {labels, series, tableRows} : {labels, series};
  const peak = chart.markTable?.peak;
  const markPeakSeries = peak ? binding.series.findIndex(entry => entry.column === peak.column) : -1;
  if (tableRows && markPeakSeries >= 0) chart.snapshot.markPeakSeries = markPeakSeries;
  delete chart.binding;
  if (!tableRows) delete chart.markTable;
  return true;
}

type TextEdit = Extract<ChartEdit, {type: 'text'}>;
type Plan = {chart: Chart; message: string} | {error: string} | undefined;

function editText(chart: Chart, tables: Record<string, Table>, {key, value}: TextEdit): Plan {
  switch (key) {
    case 'title': {
      const title = value.trim().normalize('NFC');
      if (!title || !validText(title, 70)) return {error: 'Use 1–70 characters of report text.'};
      chart.title = title;
      break;
    }
    case 'unit': {
      if (chart.dispatchSource) return;
      const unit = value.trim().normalize('NFC');
      if (!validText(unit, 12)) return {error: 'Use at most 12 characters for the value unit.'};
      chart.unit = unit;
      break;
    }
    case 'style': {
      const style = chartStyles.find(([id]) => id === value);
      if (!style) return;
      chart.style = style[0];
      break;
    }
    case 'axis':
      if (chart.style !== 'line' || chart.valueAxis || (value !== 'zero' && value !== 'fit')) return;
      chart.axis = value;
      break;
    case 'accent':
      if (chart.binding || chart.snapshot || !validPaintColor(value)) return;
      chart.accent = value;
      break;
    case 'label-color':
      if (chart.style !== 'total' || !validPaintColor(value)) return;
      chart.marks = {...defaultMarks, ...chart.marks, ink: value};
      break;
    case 'source':
      if (chart.dispatchSource) return;
      if (!value) return detach(chart, tables) ? {chart, message: 'Chart data snapshotted'} : undefined;
      if (!tables[value]) return;
      chart.binding = makeChartBinding(value, tables[value]);
      if (singleSeries(chart.style)) chart.binding.series = chart.binding.series.slice(0, 1);
      delete chart.markTable;
      pruneSeriesAnnotations(chart);
      return {chart, message: 'Chart data source updated'};
    case 'rows': {
      if (chart.dispatchSource || chart.binding || chart.snapshot) return;
      const rows = manualRows(value);
      if (!rows) return {error: 'Enter 1–20 rows with a label and a number between −1,000,000 and 1,000,000.'};
      chart.rows = rows;
      break;
    }
  }
  return {chart, message: 'Chart updated'};
}

type MappingEdit = Exclude<ChartEdit, TextEdit | {type: 'number'} | {type: 'detach'}>;

function editMapping(chart: Chart, table: Table, binding: ChartBinding, edit: MappingEdit): Plan {
  const exists = (id: string) => table.columns.some(column => column.id === id);
  const series = 'index' in edit ? binding.series[edit.index] : null;
  if ('index' in edit && !series) return;
  switch (edit.type) {
    case 'category':
      if (!exists(edit.value)) return;
      binding.category = edit.value;
      binding.series = binding.series.filter(series => series.column !== edit.value);
      for (const series of binding.series)
        if (series.subtractColumn === edit.value) delete series.subtractColumn;
      if (chart.markTable) {
        chart.markTable.rows = chart.markTable.rows.filter(row => row.column !== edit.value);
        for (const row of chart.markTable.rows)
          if (row.subtractColumn === edit.value) delete row.subtractColumn;
        if (!chart.markTable.rows.length) delete chart.markTable;
      }
      break;
    case 'series':
      if (!series) return;
      switch (edit.key) {
        case 'column':
          if (!exists(edit.value) || edit.value === binding.category
              || binding.series.some(other => other !== series && other.column === edit.value)) return;
          series.column = edit.value;
          if (series.subtractColumn === edit.value) delete series.subtractColumn;
          break;
        case 'color':
          if (!validPaintColor(edit.value)) return;
          series.color = edit.value;
          break;
        case 'subtractColumn':
          if (!edit.value) delete series.subtractColumn;
          else if (exists(edit.value) && edit.value !== binding.category && edit.value !== series.column) series.subtractColumn = edit.value;
          else return;
          break;
        case 'label': {
          const label = edit.value.trim().normalize('NFC');
          if (!validText(label, 60)) return {error: 'Use at most 60 characters for a series label.'};
          if (label) series.label = label;
          else delete series.label;
          break;
        }
      }
      break;
    case 'multiplier': {
      if (!series || !Number.isFinite(edit.value)) return;
      const multiplier = round(clamp(edit.value, -1_000_000, 1_000_000));
      if (!multiplier) return {error: 'Enter a nonzero multiplier.'};
      if (multiplier === 1) delete series.multiplier;
      else series.multiplier = multiplier;
      pruneSeriesAnnotations(chart);
      return {chart, message: 'Chart series multiplier updated'};
    }
    case 'floor':
      if (!series) return;
      if (edit.enabled) series.floorAtZero = true;
      else delete series.floorAtZero;
      break;
    case 'reorder-series':
      if (!series || !stackOrder(chart.style) || edit.index <= 0) return;
      [binding.series[edit.index - 1], binding.series[edit.index]] = [series, binding.series[edit.index - 1]];
      break;
    case 'remove-series':
      binding.series.splice(edit.index, 1);
      break;
    case 'add-series': {
      const free = availableColumn(table, binding);
      if (!free || (singleSeries(chart.style) && binding.series.length)) return;
      const color = chartColors.find(candidate => !binding.series.some(series => series.color === candidate)) ?? chartColors[0];
      binding.series.push({column: free.id, color});
      break;
    }
  }
  pruneSeriesAnnotations(chart);
  return {chart, message: 'Chart mapping updated'};
}

export function planChartEdit(source: Chart, tables: Record<string, Table>, edit: ChartEdit): Plan {
  const chart = structuredClone(source);
  if (edit.type === 'text') return editText(chart, tables, edit);
  if (edit.type === 'detach') return !chart.dispatchSource && detach(chart, tables)
    ? {chart, message: 'Chart data snapshotted'} : undefined;
  const binding = chart.binding;
  const table = binding ? tables[binding.tableId] : undefined;
  if (edit.type === 'number') {
    const {key, value} = edit;
    if (!Number.isFinite(value)) return;
    if (key === 'width' || key === 'height') {
      chart[key] = round(clamp(value, key === 'height' && singleSeries(chart.style) ? 64 : 120, 2880));
      return {chart, message: 'Chart updated'};
    }
    if (!binding || !table || chart.dispatchSource) return;
    binding[key] = clamp(Math.round(value), 1, key === 'first' ? 300 : maxChartRows);
    pruneSeriesAnnotations(chart);
    return {chart, message: 'Chart mapping updated'};
  }
  return table && binding && !chart.dispatchSource ? editMapping(chart, table, binding, edit) : undefined;
}
