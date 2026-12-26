import {chartDataset, defaultMarks} from './chart-data.js';
import type {Chart, ChartDataset, ChartMarks, LineStyle} from './chart-model.js';
import {defaultLineHighlight, lineAnnotations, lineSeriesIds, uniqueChartLabels, validLineStyle} from './line-chart.js';
import {validPaintColor} from './paint-colors.js';
import {validText} from './report-text.js';

export const markLengths = [
  {key: 'pitch', label: 'Mark spacing (pt)'}, {key: 'thickness', label: 'Mark thickness (pt)'},
  {key: 'gap', label: 'Column gap (pt)'}, {key: 'valuePerMark', label: 'Value per mark'}
] as const;
export type MarkLength = typeof markLengths[number]['key'];
type MarkEdit =
  | {type: 'mark-number'; key: MarkLength; value: number}
  | {type: 'mark-color'; key: 'ink' | 'background'; value: string}
  | {type: 'mark-copy'; key: 'note' | 'totalSuffix'; value: string}
  | {type: 'mark-placement'; aside: boolean}
  | {type: 'mark-heading'; total: boolean};
type LineEdit =
  | {type: 'line-color'; key: 'background' | 'ink'; value: string}
  | {type: 'line-labels'; atEnds: boolean}
  | {type: 'line-grid'; value: number}
  | {type: 'range-text'; key: 'from' | 'to' | 'label' | 'color'; value: string}
  | {type: 'range-opacity' | 'band-opacity'; value: number}
  | {type: 'range-labels'; visible: boolean}
  | {type: 'band-text'; key: 'first' | 'second' | 'color'; value: string}
  | {type: 'add-range' | 'remove-range' | 'add-band' | 'remove-band'};

export type LineAppearanceCommand = LineEdit | {type: 'draw-range'};
export type ChartAppearanceCommand = MarkEdit | LineAppearanceCommand;

function markOptions(chart: Chart) {
  return {...defaultMarks, ...chart.marks};
}

function optionsWithFallback(options: {value: string; label: string}[], value: string) {
  return options.some(option => option.value === value) ? options : [{value, label: 'Unavailable'}, ...options];
}

export function lineAppearance(chart: Chart, data: ChartDataset) {
  const style = chart.lineStyle ?? {};
  const {highlight, band} = style;
  const categories = uniqueChartLabels(data.labels);
  const choices = categories.map(value => ({value, label: value}));
  const {issue, dateIssue} = lineAnnotations(chart, data);
  const ids = lineSeriesIds(chart, data.series);
  const series = data.series.map(({name}, index) => ({value: ids[index], label: name || 'Series ' + (index + 1)}));
  return {style, issue, categories, series, canDraw: categories.length > 0 && !data.issue && !dateIssue,
    range: highlight ? {highlight, from: optionsWithFallback(choices, highlight.from), to: optionsWithFallback(choices, highlight.to)} : null,
    band: band ? {fill: band, first: optionsWithFallback(series.filter(({value}) => value !== band.second), band.first),
      second: optionsWithFallback(series.filter(({value}) => value !== band.first), band.second)} : null};
}

export function chartAppearanceState(id: string, chart: Chart, data?: ChartDataset) {
  return {id, fixedAxis: !!chart.valueAxis,
    marks: chart.style === 'marks' || chart.style === 'stacked-marks'
      ? {style: markOptions(chart), stacked: chart.style === 'stacked-marks'} : null,
    line: data && chart.style === 'line' ? lineAppearance(chart, data) : null};
}

export type ChartAppearanceState = ReturnType<typeof chartAppearanceState>;

const clamp = (value: number, low: number, high: number) => Math.max(low, Math.min(value, high));
const round = (value: number) => Number(value.toFixed(6));
const opacity = (value: number) => round(clamp(value, 1, 100) / 100);

export function editMarkAppearance(chart: Chart, edit: MarkEdit): ChartMarks | undefined {
  if (chart.style !== 'marks' && chart.style !== 'stacked-marks') return;
  const marks = markOptions(chart);
  const stacked = chart.style === 'stacked-marks';
  switch (edit.type) {
    case 'mark-number':
      if (!Number.isFinite(edit.value)) return;
      switch (edit.key) {
        case 'pitch': marks.pitch = round(clamp(edit.value, marks.thickness, 40)); break;
        case 'thickness': marks.thickness = round(clamp(edit.value, .25, marks.pitch)); break;
        case 'gap': marks.gap = round(clamp(edit.value, 0, 100)); break;
        case 'valuePerMark':
          if (!stacked) return;
          marks.valuePerMark = round(clamp(edit.value, .000001, 1_000_000));
          break;
      }
      break;
    case 'mark-color':
      if (!validPaintColor(edit.value) || (edit.key === 'background' && !stacked)) return;
      marks[edit.key] = edit.value;
      break;
    case 'mark-placement':
      if (stacked) return;
      marks.aside = edit.aside;
      break;
    case 'mark-heading':
      if (stacked) return;
      marks.totalSuffix = edit.total ? '' : null;
      break;
    case 'mark-copy': {
      const value = edit.value.trim().normalize('NFC');
      if (stacked || !validText(value, edit.key === 'note' ? 60 : 18)) return;
      marks[edit.key] = value;
      break;
    }
  }
  return marks;
}

export function editLineAppearance(chart: Chart, data: ChartDataset, edit: LineEdit): LineStyle | undefined {
  if (chart.style !== 'line') return;
  const style = {...chart.lineStyle};
  const highlight = style.highlight;
  const band = style.band;
  switch (edit.type) {
    case 'line-color': style[edit.key] = edit.value; break;
    case 'line-labels': style.endLabels = edit.atEnds; break;
    case 'line-grid':
      if (chart.valueAxis) return;
      style.gridIntervals = edit.value;
      break;
    case 'add-range': {
      const [first, second = first] = uniqueChartLabels(data.labels);
      if (highlight || first === undefined) return;
      style.highlight = defaultLineHighlight(first, second);
      break;
    }
    case 'remove-range': style.highlight = null; break;
    case 'range-text': {
      if (!highlight) return;
      const value = edit.key === 'label' ? edit.value.trim().normalize('NFC') : edit.value;
      if (edit.key === 'label' && !validText(value, 60)) return;
      if ((edit.key === 'from' || edit.key === 'to') && !uniqueChartLabels(data.labels).includes(value)) return;
      style.highlight = {...highlight, [edit.key]: value};
      break;
    }
    case 'range-opacity':
      if (!highlight || !Number.isFinite(edit.value)) return;
      style.highlight = {...highlight, opacity: opacity(edit.value)};
      break;
    case 'range-labels':
      if (!highlight) return;
      style.highlight = {...highlight, values: edit.visible};
      break;
    case 'add-band': {
      const [first, second] = lineSeriesIds(chart, data.series);
      if (band || data.series.length < 2) return;
      style.band = {first, second, color: '#f0b94f', opacity: .34};
      break;
    }
    case 'remove-band': style.band = null; break;
    case 'band-text':
      if (!band || (edit.key !== 'color' && !lineSeriesIds(chart, data.series).includes(edit.value))) return;
      style.band = {...band, [edit.key]: edit.value};
      break;
    case 'band-opacity':
      if (!band || !Number.isFinite(edit.value)) return;
      style.band = {...band, opacity: opacity(edit.value)};
      break;
  }
  return validLineStyle(style) ? style : undefined;
}

export function planChartAppearance(chart: Chart, table: Parameters<typeof chartDataset>[1], command: ChartAppearanceCommand) {
  switch (command.type) {
    case 'mark-number':
    case 'mark-color':
    case 'mark-copy':
    case 'mark-placement':
    case 'mark-heading': {
      const marks = editMarkAppearance(chart, command);
      return marks ? {type: 'marks' as const, value: marks} : undefined;
    }
    case 'draw-range':
      return chart.style === 'line' && lineAppearance(chart, chartDataset(chart, table)).canDraw
        ? {type: 'draw' as const} : undefined;
    default: {
      const style = editLineAppearance(chart, chartDataset(chart, table), command);
      return style ? {type: 'line' as const, value: style} : undefined;
    }
  }
}
