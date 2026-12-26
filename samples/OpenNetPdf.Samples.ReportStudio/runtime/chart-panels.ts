import {chartLegendIssue} from './authoring.js';
import {chartAppearanceState, planChartAppearance, type ChartAppearanceCommand} from './chart-appearance.js';
import {chartDataset, chartLegendPlacements, defaultMarks, defaultMarkTablePrint,
  maxMarkPlotInset, maxMarkTableRows, totalPrintLayout, validMarkPlot, validMarkTable, validTotalPrint} from './chart-data.js';
import {chartInspectorState, planChartEdit, type ChartInspectorCommand} from './chart-inspector.js';
import type {Chart, ChartAxis, ChartDataset, ChartLegendPlacement, ChartReferenceLine, LineStyle} from './chart-model.js';
import {chartHasValueAxis, chartScaleIssue, suggestedValueAxis, validReferenceLine, validValueAxis} from './chart-scale.js';
import {lineSeriesIds, validLineStyle} from './line-chart.js';
import {colorHex, parseColor} from './scene.js';
import type {SceneLayer} from './scene-model.js';
import type {Table} from './table-model.js';

type Tables = Readonly<Record<string, Table>>;
type EditableChart = SceneLayer & {chart: Chart};
type LineScale = {dateTickDays?: number; showHeading: boolean};
export type LegendPlacement = 'auto' | ChartLegendPlacement;
export type ChartScaleState = {
  id: string; axis?: ChartAxis; target?: ChartReferenceLine; suggested: ChartAxis; needsZero: boolean;
  issue: string; legendIssue: string; line?: LineScale; legendPlacement: LegendPlacement; lineEnds: boolean;
};
type LineEdit = {section: 'plot' | 'range' | 'labels' | 'reading'; key: string; value?: unknown; series?: string};
type ScaleEdit = {axis?: unknown; target?: unknown; line?: LineScale};
type Options = {
  selection: () => readonly SceneLayer[];
  tables: () => Tables;
  blocked: (includeDrag: boolean) => boolean;
  change: (apply: () => void, message: string) => void;
  openTable: (id: string) => void;
  drawRange: () => void;
  feedback: (message: string) => void;
};

function editable(entry: SceneLayer | null | undefined): entry is EditableChart {
  return Boolean(entry?.chart && !entry.locked);
}

function dataFor(chart: Chart, tables: Tables) {
  return chartDataset(chart, chart.binding ? tables[chart.binding.tableId] : undefined);
}

function markTableColumns(chart: Chart, tables: Tables) {
  if (chart.style !== 'stacked-marks' || !chart.binding) return [];
  const {tableId, category} = chart.binding;
  return (tables[tableId]?.columns ?? []).filter(column => column.id !== category).map(({id, label}) => ({id, label}));
}

function tableState(entry: EditableChart, tables: Tables) {
  const {chart, id} = entry;
  const columns = markTableColumns(chart, tables);
  if (chart.style !== 'stacked-marks' || (!columns.length && !(chart.snapshot?.tableRows?.length && chart.markTable))) return null;
  const ink = parseColor(chart.marks?.ink ?? defaultMarks.ink), paper = parseColor(chart.marks?.background ?? '#ffffff');
  return {id, columns, table: chart.markTable, color: chart.marks?.ink ?? defaultMarks.ink,
    defaults: defaultMarkTablePrint, defaultHeading: chart.unit ?? '',
    defaultRuleColor: colorHex(paper.map((channel, index) => .78 * channel + .22 * ink[index])),
    series: (chart.binding?.series ?? []).flatMap(series => {
      const column = columns.find(candidate => candidate.id === series.column);
      return column ? [{id: column.id, label: series.label || column.label}] : [];
    }),
    limit: maxMarkTableRows};
}

function lineSeries(chart: Chart, {series}: ChartDataset) {
  const ids = lineSeriesIds(chart, series);
  return series.map(({name, color}, index) => ({id: ids[index], label: name || 'Series ' + (index + 1), color}));
}

function lineState(entry: EditableChart, data?: ChartDataset) {
  const {id, chart} = entry;
  if (chart.style !== 'line') return null;
  const {highlight, labels, ...plot} = chart.lineStyle ?? {};
  const paper = plot.background ? parseColor(plot.background) : [1, 1, 1];
  const ink = plot.ink ? parseColor(plot.ink) : [.11, .16, .25];
  const grid = plot.background || plot.ink ? paper.map((color, index) => .8 * color + .2 * ink[index]) : [.85, .89, .95];
  const series = highlight?.values && data ? lineSeries(chart, data).map(item => ({
    ...item, reading: highlight.readings?.find(reading => reading.series === item.id)
  })) : [];
  return {id, plot, range: highlight, labels, series, automaticGridColor: colorHex(grid)};
}

function scaleState(entry: EditableChart, data?: ChartDataset): ChartScaleState | null {
  const {id, chart} = entry;
  if (!data || !chartHasValueAxis(chart.style)) return null;
  const line = chart.style === 'line'
    ? {dateTickDays: chart.lineStyle?.dateTickDays ?? undefined, showHeading: chart.lineStyle?.showHeading !== false} : undefined;
  return {id, axis: chart.valueAxis, target: chart.referenceLine, needsZero: chart.style !== 'line', line,
    suggested: suggestedValueAxis(chart, data), issue: chartScaleIssue(chart, data), legendIssue: chartLegendIssue(chart, data),
    legendPlacement: chart.legendPlacement ?? 'auto', lineEnds: chart.style === 'line' && chart.lineStyle?.endLabels === true};
}

function markState(entry: EditableChart) {
  const {chart, id} = entry;
  if (chart.style === 'stacked-marks')
    return {id, kind: 'stack' as const, plot: chart.marks?.plot ?? {fixedSpacing: false, guides: 'grid'}, limit: maxMarkPlotInset};
  if (chart.style === 'total')
    return {id, kind: 'total' as const, total: chart.marks?.totalPrint ?? {}, defaults: totalPrintLayout({...chart, marks: undefined})};
  return null;
}

export function chartPanelStates(entry: SceneLayer | null | undefined, tables: Tables) {
  if (!editable(entry)) return {inspector: null, appearance: null, scale: null, line: null, table: null, marks: null};
  const {chart, id} = entry;
  const data = !chart.dispatchSource || chartHasValueAxis(chart.style) ? dataFor(chart, tables) : undefined;
  return {
    inspector: chartInspectorState(id, chart, tables, data),
    appearance: chartAppearanceState(id, chart, data),
    scale: scaleState(entry, data), line: lineState(entry, data), table: tableState(entry, tables), marks: markState(entry)
  };
}

function revisedLineStyle(chart: Chart, tables: Tables, {section, key, value, series}: LineEdit) {
  const style: Record<string, unknown> = {...chart.lineStyle};
  const {highlight, labels} = chart.lineStyle ?? {};
  if (section === 'plot' && ['lineWidth', 'marker', 'markerSize', 'gridColor'].includes(key)) {
    if (value === undefined) delete style[key];
    else style[key] = value;
  } else if (section === 'range' && highlight && ['edges', 'padding', 'extendTop', 'captionPosition'].includes(key)) {
    style.highlight = {...highlight, [key]: value};
  } else if (section === 'labels'
    && ['axisFont', 'axisSize', 'valueGap', 'endFont', 'endSize', 'endGap', 'endBaseline', 'readingSize'].includes(key)) {
    const next: Record<string, unknown> = {...labels};
    if (value === undefined) delete next[key];
    else next[key] = value;
    style.labels = next;
  } else if (section === 'reading' && highlight?.values && series
    && ['position', 'distance', 'color'].includes(key) && lineSeries(chart, dataFor(chart, tables)).some(item => item.id === series)) {
    const readings = highlight.readings ?? [];
    const previous = readings.find(item => item.series === series);
    if (!previous && key !== 'position') return null;
    const next: object[] = readings.filter(item => item.series !== series);
    if (value !== 'auto') next.push({...previous, series, [key]: value});
    const range = {...highlight};
    delete range.readings;
    style.highlight = next.length ? {...range, readings: next} : range;
  } else return null;
  return validLineStyle(style) ? style : null;
}

export function chartPanelCommands(options: Options) {
  function target(id: string, includeDrag = false) {
    const [entry, extra] = options.selection();
    return !extra && editable(entry) && entry.id === id && !options.blocked(includeDrag) ? entry : null;
  }

  function table(id: string, table: unknown) {
    const entry = target(id);
    if (!entry || entry.chart.style !== 'stacked-marks') return;
    const {chart} = entry;
    if (!chart.snapshot?.tableRows?.length && !markTableColumns(chart, options.tables()).length) return;
    if (table !== null && !validMarkTable(table)) {
      options.feedback('Use a report text label of up to 24 characters and valid column selections.');
      return;
    }
    options.change(() => {
      if (table === null) delete chart.markTable;
      else chart.markTable = table;
    }, 'Chart data table updated');
  }

  function marks(id: string, plot: unknown, total: unknown) {
    const chart = target(id)?.chart;
    if (!chart) return;
    if (chart.style === 'stacked-marks' && validMarkPlot(plot))
      options.change(() => { chart.marks = {...defaultMarks, ...chart.marks, plot}; }, 'Stacked mark plot updated');
    if (chart.style === 'total' && total && validTotalPrint(total)) {
      options.change(() => {
        const marks = {...defaultMarks, ...chart.marks};
        if (Object.values(total).some(value => value !== undefined)) marks.totalPrint = total;
        else delete marks.totalPrint;
        chart.marks = marks;
      }, 'Calculated total typography updated');
    }
  }

  function line(id: string, edit: LineEdit) {
    const chart = target(id)?.chart;
    if (chart?.style !== 'line') return;
    const style = revisedLineStyle(chart, options.tables(), edit);
    if (style) options.change(() => { chart.lineStyle = style; }, 'Line plot styling updated');
  }

  function legend(id: string, placement: LegendPlacement) {
    const chart = target(id)?.chart;
    if (!chart || !chartHasValueAxis(chart.style) || (placement !== 'auto' && !chartLegendPlacements.includes(placement))) return;
    options.change(() => {
      if (placement === 'auto') delete chart.legendPlacement;
      else chart.legendPlacement = placement;
    }, 'Chart legend updated');
  }

  function scale(id: string, {axis, target: reference, line}: ScaleEdit) {
    const chart = target(id)?.chart;
    if (!chart || !chartHasValueAxis(chart.style)) return;
    if (!validValueAxis(axis) || !validReferenceLine(reference) || (axis && chart.style !== 'line' && (axis.minimum > 0 || axis.maximum < 0))) {
      options.feedback('Use a valid axis range and a finite target with a supported label.');
      return;
    }
    let style = chart.lineStyle;
    if (chart.style === 'line' && line) {
      const next: LineStyle = {...style};
      if (line.dateTickDays == null) delete next.dateTickDays;
      else next.dateTickDays = line.dateTickDays;
      if (line.showHeading === true) delete next.showHeading;
      else next.showHeading = line.showHeading;
      if (!validLineStyle(next)) return;
      style = Object.keys(next).length ? next : undefined;
    }
    if (JSON.stringify([chart.valueAxis, chart.referenceLine, chart.lineStyle]) === JSON.stringify([axis, reference, style])) return;
    options.change(() => {
      if (axis) chart.valueAxis = {...axis};
      else delete chart.valueAxis;
      if (reference) chart.referenceLine = {...reference};
      else delete chart.referenceLine;
      if (style) chart.lineStyle = style;
      else delete chart.lineStyle;
    }, 'Chart scale and target updated');
  }

  function inspector(id: string, command: ChartInspectorCommand) {
    const entry = target(id, true);
    if (!entry) return;
    if (command.type === 'edit-source') {
      if (entry.chart.binding && !entry.chart.dispatchSource) options.openTable(entry.chart.binding.tableId);
      return;
    }
    const plan = planChartEdit(entry.chart, options.tables(), command);
    if (!plan) return;
    if ('error' in plan) {
      options.feedback(plan.error);
      return;
    }
    options.change(() => {
      entry.chart = plan.chart;
      if (command.type === 'text' && command.key === 'title') entry.name = plan.chart.title;
    }, plan.message);
  }

  function appearance(id: string, command: ChartAppearanceCommand) {
    const chart = target(id, true)?.chart;
    if (!chart) return;
    const plan = planChartAppearance(chart, chart.binding ? options.tables()[chart.binding.tableId] : undefined, command);
    if (!plan) return;
    if (plan.type === 'draw') {
      options.drawRange();
      return;
    }
    options.change(() => {
      if (plan.type === 'marks') chart.marks = plan.value;
      else chart.lineStyle = plan.value;
    }, 'Chart updated');
  }

  return {table, marks, line, legend, scale, inspector, appearance};
}
