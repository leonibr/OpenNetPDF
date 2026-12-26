import {afterEach, describe, expect, it, vi} from 'vitest';
import {reflowCharts} from './authoring.js';
import type {Chart, ChartBinding} from './chart-model.js';
import {loadFontMetrics} from './fonts.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

describe('Chart drawing cache', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('rebuilds comparison fills when series are rebound to identically named columns with the same data', async () => {
    const metrics = {ascent: 800, descent: -200, advances: Array<number>(95).fill(480), extended: {}};
    vi.stubGlobal('fetch', vi.fn(async () => Response.json(Array(4).fill(metrics))));
    await loadFontMetrics();
    const binding: ChartBinding = {tableId: 'readings', category: 'day', first: 1, limit: 20, series: [
      {column: 'current', color: '#2457d6'}, {column: 'reference', color: '#c36830'}
    ]};
    const chart: Chart = {
      title: 'Readings', style: 'line', x: 40, y: 60, width: 400, height: 250, accent: '#2457d6', rows: [], binding,
      lineStyle: {band: {first: 'current', second: 'reference', color: '#f4ca73', opacity: .45}}
    };
    const item: SceneLayer = {id: 'chart', name: 'Readings', kind: 'chart', chart, x: 0, y: 0,
      scaleX: 1, scaleY: 1, rotation: 0, commands: []};
    const page: ScenePage = {id: 'cover', name: 'Cover', width: 612, height: 792, items: [item]};
    const report = {
      pages: [page],
      tables: {readings: {name: 'Readings', columns: [
        {id: 'day', label: 'Day'},
        {id: 'current', label: 'Current'},
        {id: 'reference', label: 'Reference'},
        {id: 'copied', label: 'Reference'}
      ], rows: [['Jan', '22', '17', '17'], ['Feb', '28', '23', '23']]}}
    };
    reflowCharts(report);
    expect(item.commands.some(command => command.op === 'alpha')).toBe(true);
    const initial = item.commands;
    reflowCharts(report);
    expect(item.commands).toBe(initial);

    binding.series[1].column = 'copied';
    reflowCharts(report);
    expect(item.commands).not.toBe(initial);
    expect(item.commands.some(command => command.op === 'alpha')).toBe(false);
    binding.series[1].column = 'reference';
    reflowCharts(report);
    expect(item.commands).toEqual(initial);
  });
});
