import {describe, expect, it} from 'vitest';
import type {ChartValue} from './chart-model.js';
import {automaticAxisScale, chartAxisScale, chartScaleIssue, validValueAxis} from './chart-scale.js';
import {comparisonPolygons, lineCategoryAxis} from './line-chart.js';

const series = (...values: ChartValue[][]) => values.map(values => ({name: '', color: '#2457d6', values}));

describe('Chart scales', () => {
  it('includes a target above the largest column and keeps an empty automatic domain finite', () => {
    const axis = chartAxisScale({style: 'column', referenceLine: {value: 160, label: '', color: '#2457d6'}},
      {labels: ['A', 'B'], series: series([22, 41])});
    expect(axis.ticks.at(-1)).toBeGreaterThanOrEqual(160);
    expect(automaticAxisScale([], false).ticks).toEqual([0, 25, 50, 75, 100]);
  });

  it('scales positive and negative stacks independently and accepts rounded decimal sums', () => {
    const signed = {labels: ['One'], series: series([30], [35], [-15], [-30])};
    const automatic = chartAxisScale({style: 'stacked-bar'}, signed);
    expect(automatic.ticks[0]).toBeLessThanOrEqual(-45);
    expect(automatic.ticks.at(-1)).toBeGreaterThanOrEqual(65);
    expect(chartScaleIssue({style: 'stacked-bar', valueAxis: {minimum: -40, maximum: 60, intervals: 5}}, signed))
      .toBe('The fixed scale excludes one or more stack totals.');
    expect(chartScaleIssue({style: 'stacked-column', valueAxis: {minimum: 0, maximum: .3, intervals: 3}},
      {labels: ['One'], series: series([.1], [.2])})).toBe('');
  });

  it('rejects fixed axes whose steps cannot be represented at the requested magnitude', () => {
    expect(validValueAxis({minimum: 9_000_000, maximum: 9_000_000 + 2e-9, intervals: 12})).toBe(false);
    expect(validValueAxis({minimum: -.0000001, maximum: .0000001, intervals: 4})).toBe(true);
  });
});

describe('Line chart geometry', () => {
  it('uses elapsed days across a leap day and rejects nonexistent dates', () => {
    const chart = {style: 'line', lineStyle: {dateTickDays: 1}} as const;
    const axis = lineCategoryAxis(chart, ['2024-02-28', '2024-02-29', '2024-03-02'], 0, 150);
    if ('issue' in axis) throw Error(axis.issue);
    expect(axis.at(1)).toBe(50);
    expect(axis.indexAt(101)).toBe(2);
    expect(lineCategoryAxis(chart, ['2023-02-29'], 0, 150)).toHaveProperty('issue');
  });

  it('splits comparison fills at a crossing and leaves gaps blank', () => {
    const shapes = comparisonPolygons([0, 6, null, 2], [6, 0, 4, 3], index => index * 10, value => value);
    expect(shapes).toEqual([[[0, 0], [5, 3], [0, 6]], [[5, 3], [10, 6], [10, 0]]]);
  });
});
