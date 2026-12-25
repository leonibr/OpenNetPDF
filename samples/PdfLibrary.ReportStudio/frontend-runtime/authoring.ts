import type {Chart, ChartDataset, ChartSeries} from './chart-model.js';
import type {PhotoCommand} from './photo-model.js';
import type {SceneLayer, ScenePage, TextAlignment} from './scene-model.js';
import type {TemplateTable} from './template-data.js';
import {drawingHeight} from './graphics.js';
import {cmd, newItem, parseColor, rectCommands} from './scene.js';
import {chartDataset, chartStackRows, chartUsesStacks, charts, defaultMarks, markCount, stackedMarksLayout,
  totalPrintLayout} from './chart-data.js';
import {fontForText} from './fonts.js';
import {fitTextLabel, measureRun} from './text-layout.js';
import {comparisonPolygons, lineAnnotations, lineCategoryAxis, lineHighlightBounds, lineLabelFonts, lineSeriesIds,
  positionLineLabels} from './line-chart.js';
import {automaticAxisScale, chartAxisScale, chartHasValueAxis, chartScaleIssue} from './chart-scale.js';

type PaintRect = (left: number, top: number, width: number, height: number, color: number[]) => void;
type PaintText = (value: string | number, left: number, baseline: number, size: number, width: number,
  color?: number[], preferred?: number, alignment?: TextAlignment) => void;
type ChartReport = {pages: ScenePage[]; masters?: ScenePage[]; graphics?: ScenePage[]; tables: Record<string, TemplateTable>};

const round = (number: number) => Number(number.toFixed(6));
const formatter = new Intl.NumberFormat('en-US', {maximumFractionDigits: 3});
const format = (value: number) => formatter.format(value === 0 ? 0 : value);
const cache = new WeakMap<SceneLayer, string>();

export function chartItem(page: Pick<ScenePage, 'width' | 'height'>): SceneLayer & {chart: Chart} {
  const chart: Chart = {title: 'Performance by period', style: 'column', x: 48, y: 60,
    width: Math.min(page.width - 60, 456), height: Math.min(page.height - 70, 244), accent: '#2457d6',
    rows: [{label: 'Jan', value: 38}, {label: 'Feb', value: 54}, {label: 'Mar', value: 48}, {label: 'Apr', value: 72}]};
  return {...newItem('chart', chart.title, chartCommands(chart, page.height)), chart};
}

export function reflowCharts(scene: ChartReport) {
  for (const {owner, item} of charts(scene)) {
    const chart = item.chart;
    const table = chart.binding ? scene.tables[chart.binding.tableId] : null;
    const data = chartDataset(chart, table);
    const height = drawingHeight(item, owner);
    const signature = JSON.stringify([height, chart.title, chart.style, chart.axis, chart.unit, chart.x, chart.y, chart.width,
      chart.height, chart.marks, chart.markTable, chart.lineStyle, chart.valueAxis, chart.referenceLine, chart.legendPlacement,
      chart.binding?.series.map(({column}) => column), data.labels, data.series, data.tableRows, data.markPeakSeries, data.issue]);
    if (cache.get(item) === signature) continue;
    item.commands = chartCommands(chart, height, data);
    cache.set(item, signature);
  }
}

export function chartPlotBounds(chart: Chart, data: Pick<ChartDataset, 'series'>) {
  const {x, y, width, height} = chart;
  const horizontal = chart.style === 'bar' || chart.style === 'stacked-bar';
  const endLabels = chart.style === 'line' && chart.lineStyle?.endLabels && data.series.some(item => item.name);
  const compact = chart.style === 'line' && chart.lineStyle?.showHeading === false;
  const legend = endLabels ? null : layoutChartLegend(chart, data.series, compact);
  const labelWidth = endLabels ? (compact ? Math.min(58, width * .22) : Math.min(112, width * .22)) : 0;
  const labelStyle = endLabels ? chart.lineStyle?.labels : null;
  const customEnds = labelStyle && [labelStyle.endGap, labelStyle.endFont, labelStyle.endSize].some(value => value != null);
  const endGap = labelStyle?.endGap ?? 6;
  const endFont = labelStyle?.endFont ? lineLabelFonts.indexOf(labelStyle.endFont) : 1;
  const endSize = labelStyle?.endSize ?? 10;
  const widest = customEnds ? Math.max(0, ...data.series.map(({name}) =>
    name ? measureRun(fontForText(endFont, name) ?? endFont, name, endSize) : 0)) : 0;
  const reserve = Math.max(22 + labelWidth, customEnds ? Math.min(width * .5, widest + endGap) : 0);
  const caption = chart.style === 'line' && chart.lineStyle?.highlight?.label;
  return {horizontal, endLabels, legend, compact, endGap, endFont, endSize,
    endLabelWidth: customEnds ? reserve - endGap : labelWidth + 8,
    left: x + (horizontal ? Math.min(112, width * .26) : Math.min(compact ? 34 : 68, width * .2)),
    right: x + width - reserve,
    top: y + (compact ? 8 : 43) + (legend?.above ?? 0),
    bottom: y + height - (caption ? 38 : 29) - (legend?.below ?? 0)};
}

function layoutChartLegend(chart: Chart, series: readonly ChartSeries[], compact: boolean) {
  const {x, y, width, height, legendPlacement} = chart;
  const usable = width - 28;
  if (!series.length || usable <= 15 || legendPlacement === 'hidden') return null;
  const firstBaseline = y + (compact ? 11 : 43);
  if (!legendPlacement) {
    if (series.length < 2) return null;
    const span = usable / series.length;
    return {above: compact ? 16 : 14, below: 0, entries: series.map((item, index) => ({
      ...item, left: x + 14 + span * index, baseline: firstBaseline, labelWidth: span - 15
    }))};
  }

  const rowHeight = 15;
  let row = 0, offset = 0;
  const entries = series.map(item => {
    const name = item.name || 'Value';
    const labelWidth = Math.min(usable - 11, measureRun(fontForText(0, name) ?? 0, name, 9));
    const extent = 11 + labelWidth;
    if (offset > 0 && offset + extent > usable) {
      row++;
      offset = 0;
    }
    const left = x + 14 + offset;
    offset += extent + 14;
    return {...item, name, left, labelWidth, row, baseline: 0};
  });
  const below = legendPlacement === 'below';
  const baseline = below ? y + height - 10 - row * rowHeight : firstBaseline;
  for (const entry of entries) entry.baseline = baseline + entry.row * rowHeight;
  const reserve = (row + 1) * rowHeight;
  return {above: below ? 0 : reserve, below: below ? reserve : 0, entries};
}

export function chartLegendIssue(chart: Chart, data: Pick<ChartDataset, 'series'>,
  plot?: Pick<ReturnType<typeof chartPlotBounds>, 'legend' | 'top' | 'bottom'>) {
  if (!chartHasValueAxis(chart.style) || !chart.legendPlacement || chart.legendPlacement === 'hidden') return '';
  const {legend, top, bottom} = plot ?? chartPlotBounds(chart, data);
  return legend && bottom - top < 24 ? 'Make the chart taller or move or hide the legend to leave room for the plot.' : '';
}

export function chartCommands(chart: Chart, height: number, data = chartDataset(chart)): PhotoCommand[] {
  const commands: PhotoCommand[] = [];
  const {x, y, width: w, height: h} = chart;
  const {labels, series, issue} = data;
  const lineStyle = chart.style === 'line' ? chart.lineStyle : null;
  const labelStyle = lineStyle?.labels;
  const axisFont = labelStyle?.axisFont ? lineLabelFonts.indexOf(labelStyle.axisFont) : 0;
  const {highlight, band, dateIssue} = lineAnnotations(chart, data);
  const ink = lineStyle?.ink ? parseColor(lineStyle.ink) : [.11,.16,.25];
  const background = lineStyle?.background ? parseColor(lineStyle.background) : [1,1,1];
  const muted = lineStyle?.ink ? ink : [.32,.38,.49];
  const rule = lineStyle?.gridColor ? parseColor(lineStyle.gridColor) : lineStyle?.background || lineStyle?.ink
    ? background.map((channel, index) => round(channel * .8 + ink[index] * .2)) : [.85,.89,.95];
  const rectangle: PaintRect = (left, top, width, tall, color) => {
    if (width <= 0 || tall <= 0) return;
    commands.push(cmd('rgb', color), ...rectCommands(round(left), round(height - top - tall), round(width), round(tall))
      .map(command => ({...command, values: command.values.map(round)})), cmd('fill'));
  };
  const text: PaintText = (value, left, baseline, size, width, color = ink, preferred = 0, alignment = 'left') => {
    const {font, content} = fitTextLabel(String(value), preferred, size, width);
    if (!content) return;
    const advance = measureRun(font, content, size);
    const shift = alignment === 'center' ? (width - advance) / 2 : alignment === 'right' ? width - advance : 0;
    commands.push(cmd('rgb', color), cmd('text', [font, round(left + shift), round(height - baseline), size, advance], content));
  };
  const line = (ax: number, ay: number, bx: number, by: number, weight: number, color: number[]) => {
    const dx = bx - ax, dy = by - ay, length = Math.hypot(dx, dy) || 1;
    const px = -dy / length * weight / 2, py = dx / length * weight / 2;
    const coords = [[ax+px,ay+py],[bx+px,by+py],[bx-px,by-py],[ax-px,ay-py]];
    commands.push(cmd('rgb', color), ...coords.map(([u,v], i) => cmd(i ? 'line' : 'move', [round(u),round(height-v)])),
      cmd('close'), cmd('fill'));
  };

  if (chart.style === 'marks')
    return markChartCommands(chart, height, data, text, commands);
  if (chart.style === 'stacked-marks')
    return stackedMarkCommands(chart, height, data, text, rectangle, commands);
  if (chart.style === 'total') {
    const caption = parseColor(chart.marks?.ink ?? defaultMarks.ink);
    if (issue) text(issue, x, y + 18, 11, w, caption);
    else {
      const [{values, color}] = series;
      const sum = values.reduce<number>((total, value) => total + (value ?? 0), 0);
      const number = [format(sum), chart.unit].filter(Boolean).join(' ');
      const {numberSize, captionSize, captionGap} = totalPrintLayout(chart);
      text(number, x, y + numberSize, numberSize, w, parseColor(color), 1);
      text(chart.title, x, y + numberSize + captionGap, captionSize, w, caption);
    }
    return commands;
  }

  rectangle(x, y, w, h, background);
  const {horizontal, endLabels, legend, endGap, endFont, endSize, endLabelWidth, compact,
    left, right, top, bottom} = chartPlotBounds(chart, data);
  if (!compact) text(chart.title, x + 14, y + 26, 16, w - 28, ink, 1);
  const problem = issue || dateIssue || chartScaleIssue(chart, data) || chartLegendIssue(chart, data, {legend, top, bottom});
  if (problem) {
    text(problem, x + 14, y + 51, 10, w - 28, muted);
    return commands;
  }
  for (const {name, color, left, baseline, labelWidth} of legend?.entries ?? []) {
    rectangle(left, baseline - 6, 7, 7, parseColor(color));
    text(name, left + 11, baseline, 9, labelWidth, muted);
  }
  if (bottom <= top || right <= left) return commands;
  const {ticks, fraction, tick} = chartAxisScale(chart, data);
  const stacked = chartUsesStacks(chart.style);
  const along = (value: number) => {
    const ratio = stacked ? Math.min(1, Math.max(0, fraction(value))) : fraction(value);
    return horizontal ? left + (right - left) * ratio : bottom - (bottom - top) * ratio;
  };
  const fixedFormatter = chart.valueAxis ? new Intl.NumberFormat('en-US', {
    maximumFractionDigits: Math.min(16, Math.max(3, Math.ceil(-Math.log10(tick)) + 1))
  }) : null;
  const tickText = (value: number) => {
    const label = fixedFormatter ? fixedFormatter.format(value === 0 ? 0 : value)
      : Math.abs(tick) < .001 && value !== 0 ? value.toExponential(1) : format(value);
    return chart.unit ? label + (chart.unit === '%' ? '' : ' ') + chart.unit : label;
  };
  const zero = along(0);
  const stride = (horizontal ? bottom - top : right - left) / labels.length;
  const categoryAxis = lineCategoryAxis(chart, labels, left, right);
  if ('issue' in categoryAxis) return commands;
  const {at: xAt, ticks: dateTicks} = categoryAxis;
  if (highlight) {
    const area = lineHighlightBounds(categoryAxis, {top, bottom}, highlight.first, highlight.last, highlight);
    commands.push(cmd('push'), cmd('alpha', [highlight.opacity]));
    rectangle(area.left, area.top, area.width, area.height, parseColor(highlight.color));
    commands.push(cmd('pop'));
    if (highlight.label) {
      const width = Math.min(w - 28, Math.max(75, area.width));
      const anchor = Math.max(x + 14, Math.min(x + w - 14 - width, area.left + (area.width - width) / 2));
      const inside = highlight.captionPosition === 'inside';
      text(highlight.label, anchor, inside ? bottom - 7 : bottom + 26, inside ? 11 : 8,
        width, ink, inside ? 2 : 1, 'center');
    }
  }
  if (band) {
    const paths = comparisonPolygons(series[band.first].values, series[band.second].values, xAt, along);
    if (paths.length) {
      commands.push(cmd('push'), cmd('alpha', [band.opacity]), cmd('rgb', parseColor(band.color)));
      for (const path of paths)
        commands.push(...path.map(([u, v], index) => cmd(index ? 'line' : 'move', [round(u), round(height - v)])), cmd('close'));
      commands.push(cmd('fill'), cmd('pop'));
    }
  }
  for (const value of ticks) {
    const at = along(value), color = value === 0 ? muted : rule;
    if (horizontal) {
      rectangle(at, top, .6, bottom - top, color);
      text(tickText(value), at - 22, bottom + 15, 8, 44, muted, 0, 'center');
    } else {
      rectangle(left, at, right - left, .6, color);
      text(tickText(value), x + 5, at + 3, labelStyle?.axisSize ?? 8,
        left - x - 5 - (labelStyle?.valueGap ?? 5), muted, axisFont, 'right');
    }
  }
  if (stacked && !ticks.some(value => round(along(value)) === round(zero))) {
    if (horizontal) rectangle(zero, top, .6, bottom - top, muted);
    else rectangle(left, zero, right - left, .6, muted);
  }

  const labelStride = Math.max(1, Math.ceil((horizontal ? 12 : 34) / stride));
  if (dateTicks) dateTicks.forEach(({x: center, label}) => {
    const width = Math.min(42, 2 * (center - x), 2 * (x + w - center));
    text(label, center - width / 2, bottom + 16, labelStyle?.axisSize ?? 9, width, muted, axisFont, 'center');
  });
  else labels.forEach((label, index) => {
    if (index % labelStride !== 0) return;
    if (horizontal) text(label, x + 8, top + stride * (index + .5) + 3, 9, left - x - 13, muted, 0, 'right');
    else {
      const center = left + stride * (index + .5);
      const width = Math.min(stride * labelStride, 2 * (center - x), 2 * (x + w - center));
      text(label, center - width / 2, bottom + 16, labelStyle?.axisSize ?? 9, width, muted, axisFont, 'center');
    }
  });
  const cluster = stride * .69;
  const bar = cluster / series.length;
  if (stacked) {
    const paints = series.map(({color}) => parseColor(color));
    for (const [index, row] of chartStackRows(data).entries()) {
      const slot = (horizontal ? top : left) + stride * (index + .5) - cluster / 2;
      for (const {seriesIndex, start, end} of row) {
        const first = along(start), last = along(end);
        if (horizontal) rectangle(Math.min(first, last), slot, Math.abs(last - first), cluster, paints[seriesIndex]);
        else rectangle(slot, Math.min(first, last), cluster, Math.abs(last - first), paints[seriesIndex]);
      }
    }
  } else series.forEach(({values, color}, seriesIndex) => {
    const paint = parseColor(color);
    let last: [number, number] | null = null;
    values.forEach((value, index) => {
      if (value == null) {last = null; return;}
      const at = along(value);
      const center = horizontal ? top + stride * (index + .5) : xAt(index);
      if (chart.style === 'line') {
        if (last) line(last[0], last[1], center, at, lineStyle?.lineWidth ?? 1.6, paint);
        const markerSize = lineStyle?.markerSize ?? 4;
        const radius = markerSize / 2;
        if (lineStyle?.marker === 'circle') {
          commands.push(cmd('rgb', paint));
          for (let point = 0; point < 20; point++) {
            const angle = Math.PI * point / 10;
            commands.push(cmd(point ? 'line' : 'move',
              [round(center + radius * Math.cos(angle)), round(height - at - radius * Math.sin(angle))]));
          }
          commands.push(cmd('close'), cmd('fill'));
        } else if (lineStyle?.marker !== 'none') rectangle(center - radius, at - radius, markerSize, markerSize, paint);
        last = [center, at];
      } else {
        const slot = center - cluster / 2 + bar * seriesIndex;
        if (horizontal) rectangle(Math.min(at, zero), slot, Math.abs(at - zero), bar * .85, paint);
        else rectangle(slot, Math.min(at, zero), bar * .85, Math.abs(at - zero), paint);
      }
    });
  });
  if (chart.referenceLine) {
    const {value, label, color} = chart.referenceLine;
    const target = along(value), paint = parseColor(color);
    const from = horizontal ? top : left, to = horizontal ? bottom : right;
    for (let start = from; start < to; start += 8) {
      const end = Math.min(start + 5, to);
      if (horizontal) line(target, start, target, end, .85, paint);
      else line(start, target, end, target, .85, paint);
    }
    if (label) {
      const size = 8.5;
      const width = Math.min(right - left - 10, measureRun(fontForText(1, label) ?? 1, label, size) + 8);
      const anchor = horizontal ? Math.max(left + 2, Math.min(target + 3, right - width - 2)) : right - width - 2;
      const baseline = horizontal
        ? top + (stacked ? -4 : 13)
        : Math.max(top + 10, Math.min(target - 3, bottom - 2));
      if (width > 6) {
        rectangle(anchor, baseline - 8, width, 11, background);
        text(label, anchor + 3, baseline, size, width - 6, paint, 1);
      }
    }
  }
  if (endLabels) {
    const endpoints = series.flatMap(({name, color, values}) => {
      const value = values.findLast(value => value != null);
      return name && value != null ? [{name, color, y: along(value)}] : [];
    });
    const baseline = labelStyle?.endBaseline ?? 3;
    for (const label of positionLineLabels(endpoints, top + 8, bottom - 1, Math.max(13, endSize), baseline))
      text(label.name, right + endGap, label.baseline, endSize, endLabelWidth, parseColor(label.color), endFont);
  }
  if (highlight?.values) {
    const at = xAt(highlight.last);
    const side = at + 52 > right ? -1 : 1;
    const ids = lineSeriesIds(chart, series);
    const size = labelStyle?.readingSize ?? 10;
    const readings = series.flatMap(({color, values}, index) => {
      const value = values[highlight.last];
      if (value == null) return [];
      const reading = {name: format(value), color, y: along(value)};
      const placement = highlight.readings?.find(item => item.series === ids[index]);
      if (!placement) return [reading];
      const distance = placement.distance ?? (placement.position === 'above' ? 10 : 18);
      const baseline = reading.y + (placement.position === 'above' ? -distance : distance);
      const span = 2 * Math.min(at - x, x + w - at);
      text(reading.name, at - span / 2, baseline, size, span, parseColor(placement.color ?? color), 1, 'center');
      return [];
    });
    for (const label of positionLineLabels(readings, top + 8, bottom - 2, Math.max(13, size))) {
      const color = parseColor(label.color);
      const anchor = at + side * 10;
      line(at + side * 3, label.y, anchor, label.baseline - 3, .55, color);
      const width = Math.min(44, measureRun(fontForText(1, label.name) ?? 1, label.name, size));
      const nextToPoint = side > 0 ? anchor + 2 : anchor - width - 2;
      const labelX = Math.max(x + 6, Math.min(nextToPoint, x + w - width - 6));
      rectangle(labelX - 1, label.baseline - .8 * size, width + 2, size, background);
      text(label.name, labelX, label.baseline, size, width + 1, color, 1);
    }
  }
  return commands;
}

function markChartCommands(chart: Chart, height: number, data: ChartDataset, text: PaintText, commands: PhotoCommand[]) {
  const {x, y, width, height: tall} = chart;
  const {labels, series, issue} = data;
  const {pitch, thickness, gap, aside, note, totalSuffix, ink} = {...defaultMarks, ...chart.marks};
  const foreground = parseColor(ink);
  const anchor = aside ? x + width - Math.min(width, 125) : x;
  const captionWidth = x + width - anchor;
  const unit = chart.unit || 'unit';
  if (issue) {
    text(chart.title, x, y + 19, 19, width, foreground, 1);
    text(issue, x, y + 37, 11, width, foreground);
    return commands;
  }

  const {values, color} = series[0];
  const total = values.reduce<number>((sum, value) => sum + (value ?? 0), 0);
  const heading = totalSuffix === null ? chart.title : [format(total), chart.unit, totalSuffix].filter(Boolean).join(' ');
  const advance = measureRun(fontForText(1, heading) ?? 1, heading, 19);
  const size = aside && advance > captionWidth
    ? Math.max(10, Math.floor(19 * captionWidth / advance * 100) / 100) : 19;
  text(heading, anchor, y + 19, size, captionWidth, parseColor(color), 1);
  if (note) text(note, anchor, y + 37, 11, captionWidth, foreground);
  text('one bar per ' + unit, anchor, y + (note ? 51 : 37), 11, captionWidth, foreground);

  const floor = y + tall - 15;
  const plotWidth = aside ? width - Math.min(6, width / 2) : width;
  const spacing = Math.min(gap, plotWidth / (2 * labels.length));
  const column = (plotWidth - spacing * (labels.length - 1)) / labels.length;
  const stride = column + spacing;
  const labelWidth = Math.max(...labels.map(label =>
    measureRun(fontForText(3, label) ?? 3, label, 9)));
  const labelStep = labelWidth <= column ? 1 : Math.max(2, Math.ceil((Math.min(labelWidth, 54) + 6) / stride));
  const labelSpan = Math.min(plotWidth, Math.min(labelWidth, 54) + 2, labelStep * stride - 4);
  const captionBottom = y + (note ? 55 : 41);
  let scale = 1;
  for (const [index, value] of values.entries()) {
    if (!value) continue;
    const xEnd = x + stride * index + column;
    const available = floor - (aside && xEnd <= anchor ? y : captionBottom);
    if (available <= 0) return commands;
    scale = Math.min(scale, available / ((value - 1) * pitch + thickness));
  }
  for (const [index, label] of labels.entries()) {
    const left = x + stride * index;
    const value = values[index];
    if (value) {
      commands.push(cmd('rgb', parseColor(color)));
      for (let mark = 0; mark < value; mark++) {
        const bottom = height - floor + mark * pitch * scale;
        commands.push(...rectCommands(left, bottom, column, thickness * scale)
          .map(command => cmd(command.op, command.values.map(round))));
      }
      commands.push(cmd('fill'));
    }
    if (labelStep === 1) text(label, left, floor + 15, 9, column, foreground, 3, 'center');
    else if (index % labelStep === 0) {
      const labelX = Math.max(x, Math.min(left + (column - labelSpan) / 2, x + plotWidth - labelSpan));
      text(label, labelX, floor + 15, 9, labelSpan, foreground, 3, 'center');
    }
  }
  return commands;
}

function stackedMarkCommands(chart: Chart, height: number, data: ChartDataset, text: PaintText, rectangle: PaintRect, commands: PhotoCommand[]) {
  const {x, y, width, height: tall} = chart;
  const {labels, series, issue, complete, tableRows} = data;
  const {pitch, thickness, gap, ink, background = '#ffffff', valuePerMark = 1, plot} = {...defaultMarks, ...chart.marks};
  const foreground = parseColor(ink);
  const backdrop = parseColor(background);
  const grid = backdrop.map((channel, index) => round(.78 * channel + .22 * foreground[index]));
  const padding = 16;
  rectangle(x, y, width, tall, backdrop);
  const layout = stackedMarksLayout(chart, tableRows);
  const {heading, print} = layout;
  const tableInk = print.ink ? parseColor(print.ink) : foreground;
  if (heading || issue) text(chart.title, x + padding, y + 27, 18, width - 2 * padding, foreground, 1);
  if (issue) {
    text(issue, x + padding, y + 48, 10, width - 2 * padding, foreground);
    return commands;
  }

  if (heading) {
    const legendWidth = (width - 2 * padding) / series.length;
    for (const [index, item] of series.entries()) {
      const left = x + padding + index * legendWidth;
      rectangle(left, y + 38, 8, 6, parseColor(item.color));
      text(item.name || 'Value', left + 12, y + 44, 9.5, legendWidth - 16, foreground);
    }
    const unit = chart.unit ? ' ' + chart.unit : valuePerMark === 1 ? ' unit' : ' units';
    const formattedUnit = valuePerMark.toLocaleString('en-US', {maximumFractionDigits: 6});
    text('One bar = ' + formattedUnit + unit, x + padding, y + 63, 9, width - 2 * padding, foreground);
  }

  const left = x + layout.left;
  const right = x + width - layout.right;
  const top = y + layout.top, floor = y + tall - layout.bottom;
  if (floor <= top || right <= left) return commands;
  const stride = (right - left) / labels.length;
  const column = stride - Math.min(gap, stride / 2);
  const totals = labels.map((_, i) => complete?.[i] ?
    series.reduce((sum, entry) => sum + markCount(entry.values[i], valuePerMark), 0) : 0);
  const max = Math.max(...totals);
  const {ticks, tick} = max > 0 ? automaticAxisScale([0, max * valuePerMark], true) : {ticks: [0], tick: 1};
  const step = plot?.fixedSpacing ? pitch : Math.min(pitch, (floor - top) / Math.max(1, ticks[ticks.length - 1] / valuePerMark));
  const barHeight = thickness * step / pitch;
  const guides = plot?.guides ?? 'grid';
  for (const value of guides === 'none' ? [] : ticks) {
    if (tableRows && !heading && value > max * valuePerMark) continue;
    const offset = value / valuePerMark * step;
    const vertical = floor - offset;
    if (vertical < top - 1e-6) continue;
    if (guides === 'grid') rectangle(left, vertical, right - left, .6, grid);
    else if (layout.left >= 5.75) rectangle(left - 5.75, vertical, 5, .7, foreground);
    const label = value === 0 && guides === 'ticks' && chart.unit ? '0 ' + chart.unit
      : value !== 0 && tick < .001 ? value.toExponential(1) : format(value);
    text(label, x + 5, vertical + 3, 9, left - x - (guides === 'ticks' ? 13.75 : 13), foreground, 3, 'right');
  }

  const labelStride = tableRows ? 1 : Math.max(1, Math.ceil(25 / stride));
  for (const [index, label] of labels.entries()) {
    const center = left + stride * (index + .5);
    let offset = 0;
    for (const {color, values} of series) {
      if (!complete?.[index]) break;
      const count = markCount(values[index], valuePerMark);
      if (!count) continue;
      commands.push(cmd('rgb', parseColor(color)));
      for (let mark = offset; mark < offset + count; mark++)
        commands.push(...rectCommands(center - column / 2, height - floor + mark * step, column, barHeight)
          .map(command => cmd(command.op, command.values.map(round))));
      commands.push(cmd('fill'));
      offset += count;
    }
    if (index % labelStride === 0) {
      const span = Math.min(stride * labelStride, (center - x) * 2, (x + width - center) * 2);
      text(label, center - span / 2, floor + (tableRows ? 18 : 17), tableRows ? print.categorySize : 9, span,
        tableRows ? tableInk : foreground, 3, 'center');
    }
  }
  if (tableRows) {
    const peak = chart.markTable?.peak;
    if (peak) {
      const index = chart.binding?.series.findIndex(entry => entry.column === peak.column) ?? data.markPeakSeries;
      const values = index === undefined ? [] : series[index]?.values ?? [];
      let largest = 0, row = -1;
      for (const [i, value] of values.entries()) {
        if (complete?.[i] && value != null && value > largest) {
          largest = value;
          row = i;
        }
      }
      if (row >= 0) {
        const center = left + stride * (row + .5);
        const span = Math.min(104, (center - x) * 2, (x + width - center) * 2);
        text([format(largest), chart.unit, peak.suffix].filter(Boolean).join(' '),
          center - span / 2, floor - totals[row] * step - 7, peak.size ?? 14, span, tableInk, 1, 'center');
      }
    }
    const rules = print.ruleColor ? parseColor(print.ruleColor) : grid;
    const columnHeading = print.columnHeading ?? chart.unit;
    if (columnHeading) text(columnHeading, x, floor + 18, print.labelSize, left - x - 3, tableInk, 1);
    for (const [index, row] of tableRows.entries()) {
      const baseline = floor + 43 + index * print.rowLeading;
      const color = parseColor(row.color);
      rectangle(x, baseline - Math.min(15, print.rowLeading - print.ruleWidth), width, print.ruleWidth, rules);
      text(row.name, x, baseline, print.labelSize, left - x - 2, color, chart.markTable?.rows[index]?.bold ? 1 : 0);
      for (const [i, value] of row.values.entries())
        text(value == null ? '–' : format(value), left + i * stride, baseline, print.valueSize, stride, color, 3, 'center');
    }
    rectangle(x, y + tall - print.ruleWidth, width, print.ruleWidth, rules);
  }
  return commands;
}
