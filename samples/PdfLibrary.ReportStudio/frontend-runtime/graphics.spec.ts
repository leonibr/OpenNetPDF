import {describe, expect, it, vi} from 'vitest';
import {loadFontMetrics} from './fonts';
import {graphicTextItems, materializeGraphicText} from './graphic-slots';
import {drawingHeight, graphicClosure, importGraphics, validGraphicGraph} from './graphics';
import type {SceneLayer, SharedGraphic} from './scene-model';

function layer(id: string, changes: Partial<SceneLayer> = {}): SceneLayer {
  return {id, name: id, kind: 'group', x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [], ...changes};
}

function owner(id: string, items: SceneLayer[], height = 100): SharedGraphic {
  return {id, name: id, width: 140, height, items};
}

describe('Shared graphics', () => {
  it('finds nested definitions without including duplicated placements', () => {
    const emblem = owner('emblem', []);
    const callout = owner('callout', [layer('icon', {graphicId: emblem.id})]);
    const items = [layer('first', {graphicId: callout.id}), layer('second', {graphicId: callout.id})];
    expect(graphicClosure(items, [callout, emblem])).toEqual([callout, emblem]);
  });

  it('rejects missing, recursive, and excessively deep graphics', () => {
    const loop = owner('loop', [layer('self', {graphicId: 'loop'})]);
    expect(validGraphicGraph([], [], [loop])).toBe(false);
    expect(validGraphicGraph([owner('page', [layer('missing', {graphicId: 'unknown'})])], [], [])).toBe(false);
    let nested = layer('leaf');
    for (let depth = 0; depth < 13; depth++) nested = layer(String(depth), {children: [nested]});
    expect(validGraphicGraph([owner('page', [nested])], [], [])).toBe(false);
  });

  it('preserves an imported group’s local drawing height', () => {
    const item = layer('leaf');
    const group = layer('group', {sourceHeight: 80, children: [item]});
    expect(drawingHeight(item, owner('page', [group], 700))).toBe(80);
  });

  it('imports an independent definition and resolves case-insensitive name collisions', () => {
    const original = owner('Panel', [layer('emblem')]);
    const {copies, ids} = importGraphics([original], [owner('PANEL', [])], false);
    expect(copies[0].name).toBe('Panel 2');
    expect(ids.get(original.id)).toBe(copies[0].id);
    expect(copies[0].id).not.toBe(original.id);
    expect(copies[0].items[0]).not.toBe(original.items[0]);
  });

  it('materializes placement text without mutating the shared graphic or another placement', async () => {
    const metric = {ascent: 800, descent: -200, advances: Array<number>(95).fill(500), extended: {}};
    vi.stubGlobal('fetch', vi.fn(async () => Response.json(Array(4).fill(metric))));
    try {
      await loadFontMetrics();
    } finally {
      vi.unstubAllGlobals();
    }
    const text = layer('caption', {kind: 'text', textSlotId: 'caption',
      commands: [{op: 'text', text: 'Shared caption', values: [0, 0, 10, 10, 70]}]});
    const graphic = owner('callout', [text]);
    const first = layer('first', {graphicId: graphic.id, graphicText: {caption: 'Harbor'}});
    const second = layer('second', {graphicId: graphic.id});
    const report = {pages: [owner('page', [first, second])], masters: [], graphics: [graphic], tables: {}};
    expect(graphicTextItems(first, graphic, report)[0].commands[0].text).toBe('Harbor');
    const rendered = materializeGraphicText(report);
    expect(rendered.pages[0].items[0].children?.[0].commands[0].text).toBe('Harbor');
    expect(rendered.pages[0].items[0].graphicId).toBeUndefined();
    expect(rendered.pages[0].items[1]).toBe(second);
    expect(rendered.graphics).toBe(report.graphics);
    expect(graphic.items[0].commands[0].text).toBe('Shared caption');
  });
});
