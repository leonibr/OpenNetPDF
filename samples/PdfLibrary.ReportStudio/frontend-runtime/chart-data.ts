import type {
  Chart, ChartBinding, ChartDataset, ChartSnapshot, ChartValue, MarkPlot, MarkTable, MarkTablePrint, TotalPrint
} from './chart-model.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import type {TemplateTable} from './template-data.js';
import {chartNumber, maxChartValue as maxValue} from './data-values.js';
export {chartNumber};
import {validText} from './report-text.js';
import {validPageId} from './navigation.js';

export const chartColors = ['#2457d6', '#c36830', '#25806f', '#8858a5'];
export const maxChartRows = 40;
export const maxMarkTableRows = 6;
export const markTableRowHeight = 21;
type ChartItem = SceneLayer & {chart: Chart};
type ChartInScene = {owner: ScenePage; item: ChartItem};
export function* charts(scene: {pages: ScenePage[]; masters?: ScenePage[]; graphics?: ScenePage[]}): Generator<ChartInScene> {
  function* visit(owner: ScenePage, item: SceneLayer): Generator<ChartInScene> {
    if (item.chart) yield {owner, item: item as ChartItem};
    for (const child of item.children || []) yield* visit(owner, child);
  }
  for (const owner of [...scene.pages, ...(scene.masters || []), ...(scene.graphics || [])])
    for (const item of owner.items) yield* visit(owner, item);
}

export const chartLegendPlacements = ['above', 'below', 'hidden'];

export const chartStyles = ['column', 'bar', 'stacked-column', 'stacked-bar', 'line', 'marks', 'stacked-marks', 'total'];

export function chartUsesStacks(style: unknown) {
  return style === 'stacked-column' || style === 'stacked-bar';
}

export function chartStackRows(data: Pick<ChartDataset, 'labels' | 'series'>) {
  return data.labels.map((_, row) => {
    let positive = 0, negative = 0;
    return data.series.flatMap(({values}, seriesIndex) => {
      const value = values[row];
      if (value == null || value === 0) return [];
      const start = value < 0 ? negative : positive;
      const end = start + value;
      if (value < 0) negative = end;
      else positive = end;
      return [{seriesIndex, start, end}];
    });
  });
}

export const defaultMarks = {
  pitch: 5, thickness: 3.5, gap: 8, ink: '#192940', aside: false, note: '', totalSuffix: null
};
export const markAxisGuides = ['grid', 'ticks', 'none'];
export const maxMarkPlotInset = 2880;

export function validMarkPlot(value: unknown): value is MarkPlot {
  if (!object(value)) return false;
  const {fixedSpacing, guides, leftInset, rightInset} = value;
  return typeof fixedSpacing === 'boolean' && markAxisGuides.some(guide => guide === guides)
    && [leftInset, rightInset].every(value => value === undefined || within(value, 0, maxMarkPlotInset));
}

export function markCount(value: ChartValue, unit: number) {
  return Math.round((value ?? 0) / unit);
}

export const defaultMarkTablePrint = {
  categorySize: 9, labelSize: 10.5, valueSize: 10, rowLeading: markTableRowHeight,
  ruleWidth: .6, footerGap: 4.4
};

const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);
const isColor = (value: unknown): value is string => typeof value === 'string' && /^#[0-9a-f]{6}$/i.test(value);
const within = (value: unknown, minimum: number, maximum: number): value is number =>
  typeof value === 'number' && Number.isFinite(value) && value >= minimum && value <= maximum;
const optionalNumber = (value: unknown, minimum: number, maximum: number) =>
  value == null || within(value, minimum, maximum);
const text = (value: unknown, max: number) => typeof value === 'string' && validText(value, max);

export function validTotalPrint(print: unknown): print is TotalPrint | null | undefined {
  return print == null || (object(print) && optionalNumber(print.numberSize, 6, 144)
    && optionalNumber(print.captionSize, 6, 36) && optionalNumber(print.captionGap, 6, 72));
}

export function totalPrintLayout(chart: Pick<Chart, 'height' | 'marks'>) {
  const print = chart.marks?.totalPrint;
  return {numberSize: print?.numberSize ?? Math.min(38, Math.max(16, chart.height - 22)),
    captionSize: print?.captionSize ?? 11, captionGap: print?.captionGap ?? 16};
}

export function validMarkTablePrint(print: unknown): print is MarkTablePrint | null | undefined {
  return print == null || (object(print)
    && (print.columnHeading == null || text(print.columnHeading, 24))
    && (print.ruleColor == null || isColor(print.ruleColor)) && (print.ink == null || isColor(print.ink))
    && [print.categorySize, print.labelSize, print.valueSize].every(size => optionalNumber(size, 6, 24))
    && optionalNumber(print.rowLeading, 12, 72) && optionalNumber(print.ruleWidth, 0, 4)
    && optionalNumber(print.footerGap, 0, 72));
}

export function validMarkTable(table: unknown): table is MarkTable {
  if (!object(table)) return false;
  const {heading, rows, peak, print} = table;
  return typeof heading === 'boolean' && Array.isArray(rows) && rows.length >= 1 && rows.length <= maxMarkTableRows
    && validMarkTablePrint(print)
    && (peak == null || (object(peak) && validPageId(peak.column) && text(peak.suffix, 24) && optionalNumber(peak.size, 6, 36)))
    && rows.every((row: unknown) => object(row) && validPageId(row.column) && text(row.label, 24)
      && (row.subtractColumn == null || (validPageId(row.subtractColumn) && row.subtractColumn !== row.column))
      && (row.bold == null || typeof row.bold === 'boolean') && isColor(row.color));
}

export function chartDataset(chart: Chart, table?: TemplateTable | null): ChartDataset {
  const data = readChartDataset(chart, table);
  if (data.issue) return data;
  if (chart.style === 'stacked-marks') {
    const {left, right, top, bottom, print} = stackedMarksLayout(chart, data.tableRows);
    if (data.tableRows && print.rowLeading < Math.max(print.labelSize, print.valueSize))
      return {...data, issue: 'Increase the chart table row spacing to fit the labels and values.'};
    if (data.tableRows && chart.height <= top + bottom)
      return {...data, issue: 'Increase the chart height to fit the stacks and data table.'};
    if (chart.marks?.plot && left + right >= chart.width)
      return {...data, issue: 'Reduce the plot insets or increase the chart width.'};
    const unit = chart.marks?.valuePerMark ?? 1;
    let total = 0;
    const complete = data.labels.map((_, row) => data.series.every(series => series.values[row] != null));
    if (!complete.some(Boolean)) return {...data, issue: 'No rows have a value for every stack series.'};
    for (const row of data.labels.keys()) {
      if (!complete[row]) continue;
      let stack = 0;
      for (const series of data.series) {
        const value = series.values[row];
        if (value == null) continue;
        const count = markCount(value, unit);
        if (value < 0 || Math.abs(value / unit - count) > 1e-7)
          return {...data, issue: 'Stacked marks require non-negative multiples of the value per mark.'};
        stack += count;
      }
      total += stack;
      if (stack > 200 || total > 2000)
        return {...data, issue: 'Use at most 200 marks per stack and 2,000 marks in total.'};
      if (chart.marks?.plot?.fixedSpacing && stack > 0
          && (stack - 1) * chart.marks.pitch + chart.marks.thickness > chart.height - top - bottom + 1e-6)
        return {...data, issue: 'Increase the chart height or use automatic mark spacing.'};
    }
    return {...data, complete};
  }
  if (chart.style === 'total') {
    if (data.series.length !== 1) return {...data, issue: 'A calculated total requires one value series.'};
    if (chart.marks?.totalPrint) {
      const {numberSize, captionGap, captionSize} = totalPrintLayout(chart);
      if (captionGap < captionSize || numberSize + captionGap + captionSize * .25 > chart.height)
        return {...data, issue: 'Increase the total frame height or adjust its type sizes and caption gap.'};
    }
  }
  if (chart.style !== 'marks') return data;
  if (data.series.length !== 1) return {...data, issue: 'A mark chart requires one value series.'};
  const values = data.series[0].values.filter(value => value != null);
  if (values.some(value => !Number.isInteger(value) || value < 0 || value > 200)
    || values.reduce((total, value) => total + value, 0) > 2000)
    return {...data, issue: 'Use whole values from 0 to 200 and at most 2,000 marks in total.'};
  return data;
}

function readChartDataset(chart: Chart, table?: TemplateTable | null): ChartDataset {
  const binding = chart.binding;
  if (!binding && chart.snapshot) return {...chart.snapshot, issue: chart.snapshot.series.some(entry =>
    entry.values.some(value => value != null)) ? '' : 'There are no numeric values in this chart.',
    invalid: 0, total: chart.snapshot.labels.length};
  if (!binding) return {labels: chart.rows.map(row => row.label),
    series: [{name: '', color: chart.accent, values: chart.rows.map(row => row.value)}],
    issue: '', invalid: 0, total: chart.rows.length};
  return readBoundChartDataset(binding, table, chart.style === 'stacked-marks' ? chart.markTable : undefined);
}

export function readBoundChartDataset(binding: ChartBinding, table?: TemplateTable | null, markTable?: MarkTable | null): ChartDataset {
  if (!table) return {labels: [], series: [], invalid: 0, total: 0, issue: 'The source table is unavailable.'};
  const indexOf = (id: string) => table.columns.findIndex(column => column.id === id);
  const category = indexOf(binding.category);
  const sources = binding.series.map(series => ({
    ...series, index: indexOf(series.column), subtract: series.subtractColumn ? indexOf(series.subtractColumn) : null
  }));
  const total = table.rows.length;
  if (category < 0 || !sources.length || sources.some(({index, subtract}) =>
    index < 0 || index === category || subtract === -1 || subtract === category))
    return {labels: [], series: [], invalid: 0, total, issue: 'Choose a label column and available value columns.'};
  const first = binding.first - 1;
  const rows = table.rows.slice(first, first + binding.limit);
  const labels = rows.map((row, index) => row[category].replace(/\s+/g, ' ').trim() || 'Row ' + (first + index + 1));
  let invalid = 0;
  const {columns} = table;
  function resolve({color, label, index, subtract, multiplier = 1, floorAtZero}: {
    color: string; label?: string | null; index: number; subtract: number | null;
    multiplier?: number | null; floorAtZero?: boolean | null;
  }) {
    return {
      color, name: label || columns[index].label || 'Column ' + (index + 1),
      values: rows.map(row => {
        const value = chartNumber(row[index]);
        const subtrahend = subtract == null ? 0 : chartNumber(row[subtract]);
        if (Number.isNaN(value) || Number.isNaN(subtrahend)) {invalid++; return null;}
        if (value == null || subtrahend == null) return null;
        const result = (value - subtrahend) * (multiplier ?? 0);
        if (Math.abs(result) > maxValue) {invalid++; return null;}
        return floorAtZero ? Math.max(0, result) : result;
      })
    };
  }
  const series = sources.map(resolve);
  const hasValues = series.some(entry => entry.values.some(value => value != null));
  if (!hasValues) return {labels, series, invalid, total, issue: 'There are no numeric values in the selected rows.'};
  if (!markTable) return {labels, series, invalid, total, issue: ''};
  const tableSources = markTable.rows.map(row => ({
    ...row, index: indexOf(row.column), subtract: row.subtractColumn ? indexOf(row.subtractColumn) : null
  }));
  if (tableSources.some(({index, subtract}) => index < 0 || index === category || subtract === -1 || subtract === category))
    return {labels, series, invalid, total, issue: 'Choose available source columns for the chart table.'};
  const tableRows = tableSources.map(resolve);
  return {labels, series, tableRows, invalid, total, issue: ''};
}

export function stackedMarksLayout(chart: Pick<Chart, 'markTable' | 'marks' | 'width'>, tableRows?: ChartDataset['tableRows'] | null) {
  const heading = chart.markTable?.heading !== false || !tableRows;
  const plot = chart.marks?.plot;
  const defined = chart.markTable?.print;
  const print = {
    ...defined,
    categorySize: defined?.categorySize ?? defaultMarkTablePrint.categorySize,
    labelSize: defined?.labelSize ?? defaultMarkTablePrint.labelSize,
    valueSize: defined?.valueSize ?? defaultMarkTablePrint.valueSize,
    rowLeading: defined?.rowLeading ?? defaultMarkTablePrint.rowLeading,
    ruleWidth: defined?.ruleWidth ?? defaultMarkTablePrint.ruleWidth,
    footerGap: defined?.footerGap ?? defaultMarkTablePrint.footerGap
  };
  const bottom = tableRows?.length ? 43 + (tableRows.length - 1) * print.rowLeading + print.footerGap + print.ruleWidth : 27;
  return {heading, top: heading ? 77 : 8, bottom, print,
    left: plot?.leftInset ?? Math.min(tableRows ? 70 : 62, chart.width * .19),
    right: plot?.rightInset ?? (tableRows ? 0 : 16)};
}

export function makeChartBinding(tableId: string, table: TemplateTable): ChartBinding {
  const category = table.columns[0].id;
  const series = table.columns.slice(1).map((column, i) => ({column, i})).filter(({i}) =>
    table.rows.some(row => {
      const value = chartNumber(row[i + 1]);
      return value != null && !Number.isNaN(value);
    })).slice(0, 4).map(({column}, index) => ({column: column.id, color: chartColors[index]}));
  if (!series.length && table.columns[1]) series.push({column: table.columns[1].id, color: chartColors[0]});
  return {tableId, category, series, first: 1, limit: 20};
}

export function validChartBinding(binding: unknown, tables: Readonly<Record<string, unknown>>): binding is ChartBinding {
  const id = (value: unknown): value is string => typeof value === 'string' && /^[0-9a-f-]{36}$/i.test(value);
  if (!object(binding)) return false;
  const {tableId, category, first, limit, series} = binding;
  return id(tableId) && Object.hasOwn(tables, tableId) && id(category)
    && within(first, 1, 300) && Number.isInteger(first)
    && within(limit, 1, maxChartRows) && Number.isInteger(limit)
    && Array.isArray(series) && series.length <= 4
    && series.every((value: unknown) => object(value) && id(value.column) && isColor(value.color)
      && (value.subtractColumn == null || (id(value.subtractColumn) && value.subtractColumn !== value.column))
      && (value.label == null || (typeof value.label === 'string' && value.label.length <= 60))
      && (value.floorAtZero == null || typeof value.floorAtZero === 'boolean')
      && (value.multiplier == null || (within(value.multiplier, -maxValue, maxValue) && value.multiplier !== 0)))
    && new Set(series.map(value => value.column)).size === series.length;
}

export function validChartSnapshot(snapshot: unknown): snapshot is ChartSnapshot {
  if (!object(snapshot) || !Array.isArray(snapshot.labels) || snapshot.labels.length > maxChartRows) return false;
  const {labels, series, tableRows, markPeakSeries} = snapshot;
  const validSeries = (entries: unknown, limit: number): entries is ChartSnapshot['series'] =>
    Array.isArray(entries) && entries.length <= limit
    && entries.every((entry: unknown) => object(entry) && typeof entry.name === 'string' && entry.name.length <= 300
      && isColor(entry.color) && Array.isArray(entry.values) && entry.values.length === labels.length
      && entry.values.every((value: unknown) => value == null || within(value, -maxValue, maxValue)));
  return validSeries(series, 4)
    && labels.every(label => typeof label === 'string' && label.length <= 300)
    && (markPeakSeries == null || (within(markPeakSeries, 0, series.length - 1) && Number.isInteger(markPeakSeries)))
    && (tableRows == null || validSeries(tableRows, maxMarkTableRows));
}
