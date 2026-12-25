import {chartPlotBounds} from './authoring.js';
import {chartDataset} from './chart-data.js';
import type {Chart} from './chart-model.js';
import {defaultLineHighlight, lineCategoryAxis, lineHighlightBounds, uniqueChartLabels} from './line-chart.js';
import {itemMatrix} from './navigation.js';
import {svg, transform} from './scene.js';
import type {SceneLayer} from './scene-model.js';
import type {Table} from './table-model.js';

export function startChartRange(entry: SceneLayer, chart: Chart, tables: Readonly<Record<string, Table>>,
  start: DOMPointReadOnly) {
  const data = chartDataset(chart, chart.binding ? tables[chart.binding.tableId] : undefined);
  if (data.issue || !data.labels.length) return null;
  const plot = chartPlotBounds(chart, data);
  const inverse = itemMatrix(entry).inverse();
  const local = start.matrixTransform(inverse);
  if (local.x < plot.left || local.x > plot.right || local.y < plot.top || local.y > plot.bottom) return null;

  const axis = lineCategoryAxis(chart, data.labels, plot.left, plot.right);
  if ('issue' in axis) return null;
  const index = axis.indexAt(local.x);
  return {type: 'chart-range' as const, entry, chart, start, inverse, plot, axis, labels: data.labels, first: index, last: index};
}

type ChartRange = NonNullable<ReturnType<typeof startChartRange>>;

export function advanceChartRange(range: ChartRange, point: DOMPointReadOnly) {
  range.last = range.axis.indexAt(point.matrixTransform(range.inverse).x);
}

export function paintChartRange(overlay: SVGGElement, {entry, chart, plot, axis, first, last}: ChartRange) {
  const {left, top, width, height} = lineHighlightBounds(axis, plot, Math.min(first, last), Math.max(first, last),
    chart.lineStyle?.highlight);
  overlay.append(svg('rect', {x: left, y: top, width, height, transform: transform(entry), class: 'marquee chart-range-preview'}));
}

export function chartRangeHighlight({chart, labels, first, last}: ChartRange) {
  const from = labels[Math.min(first, last)], to = labels[Math.max(first, last)];
  const unique = uniqueChartLabels(labels);
  if (!unique.includes(from) || !unique.includes(to)) return null;
  return {...(chart.lineStyle?.highlight ?? defaultLineHighlight(from, to)), from, to};
}
