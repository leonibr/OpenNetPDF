import type {Chart, ChartDataset, ChartValue, LineBand, LineHighlight, LineStyle} from './chart-model.js';

type Plot = {top: number; bottom: number};
type AxisCoordinates = {at: (index: number) => number; edge: (index: number) => number};
type CategoryAxis = AxisCoordinates & {indexAt: (x: number) => number; ticks?: {x: number; label: string}[]};
type LineAnnotations = {
  issue: string; dateIssue?: string;
  highlight?: LineHighlight & {first: number; last: number};
  band?: Omit<LineBand, 'first' | 'second'> & {first: number; second: number};
};

export function defaultLineHighlight(from: string, to: string): LineHighlight {
  return {from, to, label: '', color: '#f4ca73', opacity: .45, values: true};
}

export const lineMarkerTypes = ['square', 'circle', 'none'];
export const lineRangeEdges = ['categories', 'points'];
export const lineCaptionPositions = ['below', 'inside'];
export const lineLabelFonts = ['sans', 'bold', 'serif', 'mono'];
export const readingLabelPositions = ['above', 'below'];

export function lineHighlightBounds(axis: AxisCoordinates, plot: Plot, first: number, last: number, highlight?: LineHighlight | null) {
  const edges = highlight?.edges, padding = highlight?.padding ?? 0, extendTop = highlight?.extendTop ?? 0;
  const left = edges === 'points' ? axis.at(first) - padding : axis.edge(first);
  const right = edges === 'points' ? axis.at(last) + padding : axis.edge(last + 1);
  return {left, top: plot.top - extendTop, width: right - left, height: plot.bottom - plot.top + extendTop};
}

export function lineSeriesIds(chart: Pick<Chart, 'binding'>, series: readonly unknown[]) {
  return chart.binding?.series.map(item => item.column) ?? series.map((_, index) => String(index));
}

export function uniqueChartLabels(labels: readonly string[]) {
  return labels.filter((label, index) => labels.indexOf(label) === index && labels.lastIndexOf(label) === index);
}

const millisecondsPerDay = 86_400_000;
const dateLabel = new Intl.DateTimeFormat('en-GB', {day: 'numeric', month: 'short', timeZone: 'UTC'});
const datedYearLabel = new Intl.DateTimeFormat('en-GB', {day: 'numeric', month: 'short', year: '2-digit', timeZone: 'UTC'});
const invalidCalendarDates = 'Enter dates as YYYY-MM-DD in increasing order, with one row per date.';

function calendarDays(labels: readonly string[]) {
  const days = labels.map(label => {
    if (!/^\d{4}-\d{2}-\d{2}$/.test(label)) return NaN;
    const time = Date.parse(label);
    return Number.isFinite(time) && new Date(time).toISOString().slice(0, 10) === label
      ? time / millisecondsPerDay : NaN;
  });
  return days.every((day, index) => Number.isFinite(day) && (index === 0 || day > days[index - 1])) ? days : null;
}

export function lineCategoryAxis(chart: Pick<Chart, 'style' | 'lineStyle'>, labels: readonly string[], left: number, right: number): CategoryAxis | {issue: string} {
  const count = labels.length;
  const stride = (right - left) / count;
  if (chart.style !== 'line' || chart.lineStyle?.dateTickDays == null) return {
    at: index => left + stride * (index + .5),
    edge: index => left + stride * index,
    indexAt: x => Math.max(0, Math.min(count - 1, Math.floor((x - left) / stride)))
  };
  const days = calendarDays(labels);
  if (!days) return {issue: invalidCalendarDates};
  const first = days[0], span = days[days.length - 1] - first;
  const position = (day: number) => span ? left + (right - left) * (day - first) / span : (left + right) / 2;
  const at = (index: number) => position(days[index]);
  const edge = (index: number) => index === 0 ? left : index === count ? right : (at(index - 1) + at(index)) / 2;
  const interval = chart.lineStyle.dateTickDays;
  const limit = Math.max(1, Math.min(12, Math.floor((right - left) / 42)));
  const step = interval * Math.max(1, Math.ceil(span / (limit * interval)));
  const formatter = labels[0]?.slice(0, 4) === labels.at(-1)?.slice(0, 4) ? dateLabel : datedYearLabel;
  const ticks = [];
  for (let offset = 0; offset <= span; offset += step) {
    const day = first + offset;
    ticks.push({x: position(day), label: formatter.format(day * millisecondsPerDay)});
  }
  return {at, edge, ticks, indexAt: x => {
    let index = 0;
    while (index < count - 1 && x >= edge(index + 1)) index++;
    return index;
  }};
}

export function lineAnnotations(chart: Pick<Chart, 'style' | 'lineStyle' | 'binding'>, data: Pick<ChartDataset, 'labels' | 'series' | 'issue'>): LineAnnotations {
  const result: LineAnnotations = {issue: ''};
  const {lineStyle} = chart;
  if (chart.style !== 'line' || !lineStyle || data.issue) return result;
  if (lineStyle.dateTickDays != null && !calendarDays(data.labels))
    return {issue: invalidCalendarDates, dateIssue: invalidCalendarDates};
  if (lineStyle.highlight) {
    const unique = uniqueChartLabels(data.labels);
    const {from, to} = lineStyle.highlight;
    if (unique.includes(from) && unique.includes(to)) {
      const first = data.labels.indexOf(from), second = data.labels.indexOf(to);
      result.highlight = {...lineStyle.highlight, first: Math.min(first, second), last: Math.max(first, second)};
    } else result.issue = 'Choose unique available dates or categories for the highlighted range.';
  }
  if (lineStyle.band) {
    const ids = lineSeriesIds(chart, data.series);
    const first = ids.indexOf(lineStyle.band.first), second = ids.indexOf(lineStyle.band.second);
    if (first !== -1 && second !== -1 && first !== second)
      result.band = {...lineStyle.band, first, second};
    else if (!result.issue) result.issue = 'Choose two available series for the comparison fill.';
  }
  return result;
}

const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);
const color = (value: unknown) => typeof value === 'string' && /^#[0-9a-f]{6}$/i.test(value);
const label = (value: unknown, limit: number) => typeof value === 'string' && value.length <= limit;
const between = (value: unknown, min: number, max: number) =>
  typeof value === 'number' && Number.isFinite(value) && value >= min && value <= max;
const optionalLength = (value: unknown, min: number, max: number) => value == null || between(value, min, max);

function validHighlight(highlight: unknown) {
  if (!object(highlight)) return false;
  const {readings} = highlight;
  if (readings != null && (!Array.isArray(readings) || readings.length > 4
      || new Set(readings.map(reading => reading?.series)).size !== readings.length
      || readings.some((reading: unknown) => !object(reading) || !label(reading.series, 36)
        || !readingLabelPositions.some(position => position === reading.position) || !optionalLength(reading.distance, 0, 72)
        || (reading.color != null && !color(reading.color))))) return false;
  return label(highlight.from, 300) && label(highlight.to, 300) && label(highlight.label, 60)
    && color(highlight.color) && between(highlight.opacity, .01, 1)
    && (highlight.edges == null || lineRangeEdges.some(edge => edge === highlight.edges))
    && (highlight.captionPosition == null || lineCaptionPositions.some(position => position === highlight.captionPosition))
    && optionalLength(highlight.padding, 0, 72) && optionalLength(highlight.extendTop, 0, 144)
    && typeof highlight.values === 'boolean';
}

export function validLineStyle(style: unknown): style is LineStyle {
  if (!object(style)
    || (style.background != null && !color(style.background))
    || (style.ink != null && !color(style.ink))
    || (style.gridColor != null && !color(style.gridColor))
    || !optionalLength(style.lineWidth, .25, 12) || !optionalLength(style.markerSize, .25, 24)
    || (style.marker != null && !lineMarkerTypes.some(marker => marker === style.marker))
    || (style.endLabels != null && typeof style.endLabels !== 'boolean')
    || (style.showHeading != null && typeof style.showHeading !== 'boolean')
    || (style.dateTickDays != null && (!Number.isInteger(style.dateTickDays) || !between(style.dateTickDays, 1, 365)))
    || (style.gridIntervals != null && (!Number.isInteger(style.gridIntervals) || !between(style.gridIntervals, 3, 8)))) return false;
  const {highlight, band, labels} = style;
  if (labels != null && (!object(labels)
    || [labels.axisFont, labels.endFont].some(font => font != null && !lineLabelFonts.some(choice => choice === font))
    || [labels.axisSize, labels.endSize, labels.readingSize].some(size => !optionalLength(size, 6, 24))
    || !optionalLength(labels.valueGap, 0, 72) || !optionalLength(labels.endGap, 0, 72)
    || !optionalLength(labels.endBaseline, -24, 24))) return false;
  return (!highlight || validHighlight(highlight))
    && (!band || (object(band) && label(band.first, 36) && label(band.second, 36) && band.first !== band.second
      && color(band.color) && between(band.opacity, .01, 1)));
}

// Pack labels in screen order. Constrain the last label to the plot and keep
// each preceding label far enough away to preserve its association with a line.
export function positionLineLabels<Label extends {y: number; baseline?: number}>(labels: readonly Label[], top: number, bottom: number, gap = 13, baseline = 3) {
  const sorted = labels.slice().sort((a, b) => a.y - b.y);
  const spacing = Math.min(gap, (bottom - top) / Math.max(1, sorted.length - 1));
  let next = top;
  for (const label of sorted) {
    label.baseline = Math.max(label.y + baseline, next);
    next = label.baseline + spacing;
  }
  next = bottom;
  for (const label of sorted.reverse()) {
    label.baseline = Math.min(label.baseline ?? next, next);
    next = label.baseline - spacing;
  }
  return sorted as (Label & {baseline: number})[];
}

export function comparisonPolygons(first: readonly ChartValue[], second: readonly ChartValue[], xAt: (index: number) => number, yAt: (value: number) => number) {
  const shapes = [];
  for (let index = 1; index < first.length; index++) {
    const a = first[index - 1], b = first[index], c = second[index - 1], d = second[index];
    if (a == null || b == null || c == null || d == null) continue;
    const dx1 = xAt(index - 1), dx2 = xAt(index);
    const a1 = [dx1, yAt(a)], a2 = [dx2, yAt(b)];
    const b1 = [dx1, yAt(c)], b2 = [dx2, yAt(d)];
    if ((a - c) * (b - d) < 0) {
      const fraction = (a - c) / (a - c - b + d);
      const crossing = [dx1 + (dx2 - dx1) * fraction, a1[1] + (a2[1] - a1[1]) * fraction];
      shapes.push([a1, crossing, b1], [crossing, a2, b2]);
    } else if (a !== c || b !== d) shapes.push([a1, a2, b2, b1]);
  }
  return shapes;
}
