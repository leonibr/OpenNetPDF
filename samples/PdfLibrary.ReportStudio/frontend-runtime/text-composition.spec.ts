import {beforeAll, describe, expect, it, vi} from 'vitest';
import {loadFontMetrics} from './fonts';
import {fitTextColumns, layoutFrame, measureRun} from './text-composition';
import type {TextBlock} from './scene-model';

const block: TextBlock = {text: '', x: 10, baseline: 20, width: 17, size: 10, leading: 12, font: 0, color: 0};

beforeAll(async () => {
  const faces = Array.from({length: 4}, (_, index) => ({
    ascent: 800, descent: -200, advances: Array<number>(95).fill(500),
    extended: index === 1 ? {233: 550} : {}
  }));
  vi.stubGlobal('fetch', vi.fn(async () => Response.json(faces)));
  try {
    await loadFontMetrics();
  } finally {
    vi.unstubAllGlobals();
  }
});

describe('Text composition', () => {
  it('wraps a line at whitespace while preserving the authored leading', () => {
    const result = layoutFrame(block, 200, 'one two');
    const lines = result.commands.filter(command => command.op === 'text');
    expect(result.consumed).toBe(7);
    expect(lines.map(({text, values}) => [text, values[2]])).toEqual([['one', 180], ['two', 168]]);
  });

  it('uses fallback font advances and keeps the same font across a supported word', () => {
    const result = layoutFrame({...block, width: 40}, 200, 'café');
    const text = result.commands.find(command => command.op === 'text');
    expect(text?.values[0]).toBe(1);
    expect(text?.values[4]).toBe(20.5);
    expect(measureRun(0, 'café', 10)).toBe(20.5);
  });

  it('finds the largest quarter-point type size that fits the fixed frame', () => {
    const result = layoutFrame({...block, width: 30, height: 16, size: 16, leading: 20, fitMinSize: 8}, 200, 'abcdef');
    expect(result.renderedSize).toBe(10);
    expect(result.consumed).toBe(6);
    expect(result.lines).toBe(1);
  });

  it('reduces the column count and gutter to preserve minimum readable widths', () => {
    expect(fitTextColumns({count: 4, gutter: 20, balance: true}, 55)).toEqual({count: 3, gutter: 3.5, balance: true});
    expect(fitTextColumns({count: 2, gutter: 20}, 24)).toBeUndefined();
  });
});
