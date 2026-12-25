import type {Chart, ChartAxis, ChartDataset, ChartReferenceLine} from './chart-model.js';
import {validText} from './report-text.js';
import {chartStackRows, chartUsesStacks} from './chart-data.js';

export const maxAxisValue = 10_000_000;
export const maxAxisIntervals = 12;
export const maxTargetLabel = 48;

const axisNumber = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && Math.abs(value) <= maxAxisValue;
const axisStyles = new Set(['bar', 'column', 'stacked-bar', 'stacked-column', 'line']);

export function chartHasValueAxis(style: unknown) {
  return typeof style === 'string' && axisStyles.has(style);
}

export function validValueAxis(axis: unknown): axis is ChartAxis | undefined {
  if (axis === undefined) return true;
  if (!axis || typeof axis !== 'object') return false;
  const {minimum, maximum, intervals} = axis as Partial<Record<keyof ChartAxis, unknown>>;
  return axisNumber(minimum) && axisNumber(maximum) && typeof intervals === 'number' && Number.isInteger(intervals)
    && maximum - minimum >= Math.max(1e-12,
      Number.EPSILON * Math.max(Math.abs(minimum), Math.abs(maximum)) * intervals * 2)
    && intervals >= 2 && intervals <= maxAxisIntervals;
}

export function validReferenceLine(line: unknown): line is ChartReferenceLine | undefined {
  if (line === undefined) return true;
  if (!line || typeof line !== 'object') return false;
  const {value, color, label} = line as Partial<Record<keyof ChartReferenceLine, unknown>>;
  return axisNumber(value) && typeof color === 'string' && /^#[0-9a-f]{6}$/i.test(color)
    && typeof label === 'string' && validText(label, maxTargetLabel);
}

type ScaledChart = Pick<Chart, 'style' | 'valueAxis' | 'referenceLine' | 'axis' | 'lineStyle'>;
type ScaledData = Pick<ChartDataset, 'labels' | 'series'>;

function valuesForAxis(chart: ScaledChart, data: ScaledData) {
  if (chartUsesStacks(chart.style)) return chartStackRows(data).flatMap(row => row.map(segment => segment.end));
  return data.series.flatMap(series => series.values.filter(value => value != null));
}

export function chartScaleIssue(chart: ScaledChart, data: ScaledData) {
  if (!chartHasValueAxis(chart.style) || !chart.valueAxis) return '';
  const {minimum, maximum} = chart.valueAxis;
  if (chart.style !== 'line' && (minimum > 0 || maximum < 0))
    return 'A fixed bar or column scale must include zero.';
  const stacked = chartUsesStacks(chart.style);
  const tolerance = (value: number, edge: number) => stacked
    ? Math.max(Math.abs(value), Math.abs(edge)) * Number.EPSILON * data.series.length : 0;
  if (valuesForAxis(chart, data).some(value =>
    minimum - value > tolerance(value, minimum) || value - maximum > tolerance(value, maximum)))
    return stacked ? 'The fixed scale excludes one or more stack totals.' : 'The fixed scale excludes one or more chart values.';
  const reference = chart.referenceLine;
  return reference && (reference.value < minimum || reference.value > maximum)
    ? 'The target line is outside the fixed scale.' : '';
}

export function automaticAxisScale(values: readonly number[], includeZero: boolean, intervals = 4) {
  if (!values.length) values = [0, 100];
  let low = Math.min(...values), high = Math.max(...values);
  if (includeZero) {low = Math.min(0, low); high = Math.max(0, high);}
  if (low === high) {
    const pad = Math.max(.5, Math.abs(low) * .05);
    if (!includeZero) low -= pad;
    high += pad;
  }
  const step = Math.max(1e-12, (high - low) / intervals);
  const magnitude = 10 ** Math.floor(Math.log10(step));
  const tick = ([1, 2, 2.5, 5, 10].find(value => value >= step / magnitude) ?? 10) * magnitude;
  const first = Math.floor(low / tick), last = Math.max(first + 1, Math.ceil(high / tick));
  const ticks = Array.from({length: last - first + 1}, (_, index) => (first + index) * tick);
  const fraction = (value: number) => (value / tick - first) / (last - first);
  return {ticks, fraction, tick};
}

export function chartAxisScale(chart: ScaledChart, data: ScaledData) {
  if (chart.valueAxis) {
    const {minimum, maximum, intervals} = chart.valueAxis;
    const range = maximum - minimum, tick = range / intervals;
    const ticks = Array.from({length: intervals + 1}, (_, index) =>
      index === intervals ? maximum : minimum + index * tick);
    return {ticks, tick, fraction: (value: number) => (value - minimum) / range};
  }
  const values = valuesForAxis(chart, data);
  if (!values.length) {
    const hasZeroStack = chartUsesStacks(chart.style) && data.series.some(series => series.values.includes(0));
    values.push(0, hasZeroStack ? 0 : 100);
  }
  if (chart.referenceLine) values.push(chart.referenceLine.value);
  return automaticAxisScale(values, chart.style !== 'line' || chart.axis !== 'fit',
    chart.style === 'line' ? chart.lineStyle?.gridIntervals ?? undefined : undefined);
}

export function suggestedValueAxis(chart: ScaledChart, data: ScaledData): ChartAxis {
  const {ticks} = chartAxisScale({...chart, valueAxis: undefined}, data);
  return {minimum: ticks[0], maximum: ticks[ticks.length - 1], intervals: Math.min(maxAxisIntervals, Math.max(2, ticks.length - 1))};
}
