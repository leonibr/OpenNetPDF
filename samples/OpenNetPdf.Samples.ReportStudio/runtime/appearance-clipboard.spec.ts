import {describe, expect, it} from 'vitest';
import {appearanceSession} from './appearance-session.js';
import {initializeProject} from './project-state.js';
import {appearanceTargets, applyAppearancePaste, copyAppearance, prepareAppearancePaste} from './appearance-clipboard.js';
import {newItem} from './scene.js';
import type {SceneLayer, TextBlock} from './scene-model.js';
import {rectangleVector} from './vectors.js';

function block(overrides: Partial<TextBlock> = {}): TextBlock {
  return {text: 'Report text', x: 36, width: 300, height: 70, font: 0, size: 12, leading: 16,
    baseline: 48, color: 0x192940, ...overrides};
}

describe('appearance clipboard', () => {
  it('preserves a linked paragraph’s geometry, story and named style while applying local appearance', async () => {
    const source: SceneLayer = {...newItem('paragraph', 'Headline', []),
      textBlock: block({text: 'Headline', size: 24, leading: 30, color: 0x345678, fixedLeading: true})};
    const paint = copyAppearance(source, [])!;
    const style = {id: 'body', name: 'Body', font: 0, size: 12, leading: 16, color: 0x192940};
    const target: SceneLayer = {...newItem('paragraph', 'Body', []),
      textBlock: block({thread: 'story', order: 2, paragraphStyleId: style.id})};
    const plan = await prepareAppearancePaste(paint, []);

    expect(applyAppearancePaste(target, plan, style, () => 792)).toBe('paragraph');
    expect(target.textBlock).toMatchObject({text: 'Report text', thread: 'story', order: 2,
      x: 36, width: 300, height: 70, baseline: 48, size: 24, leading: 30, fixedLeading: true, paragraphStyleId: 'body',
      styleOverrides: {size: 24, leading: 30, color: 0x345678}});
  });

  it('updates shape commands and shadows while keeping the target path and style link', async () => {
    const source: SceneLayer = {...newItem('shape', 'Source', []),
      vector: rectangleVector({x: 0, y: 0, width: 18, height: 26}, '#2457d6'),
      shadow: {x: 2, y: 3, blur: 4, opacity: .5, color: '#000000'}};
    const target: SceneLayer = {...newItem('shape', 'Target', []), shapeStyleId: 'house-style',
      vector: rectangleVector({x: 18, y: 44, width: 85, height: 60}, '#ffffff')};
    const points = target.vector!.points;
    const openPath: SceneLayer = {...target, vector: {...target.vector!, closed: false}};
    const copy = copyAppearance(source, [])!;
    expect(appearanceTargets([target, openPath, {...target, locked: true}], copy)).toEqual([target]);

    expect(applyAppearancePaste(target, await prepareAppearancePaste(copy, []), undefined, () => 792)).toBe('shape');
    expect(target.vector?.points).toBe(points);
    expect(target.vector?.color).toBe('#2457d6');
    expect(target.shadow).toEqual(source.shadow);
    expect(target.shapeStyleId).toBe('house-style');
    expect(target.commands.some(command => command.op === 'fill')).toBe(true);
  });
  it('discards a pending paste after a newer edit and applies a fresh paste', async () => {
    const source = {...newItem('paragraph', 'Headline', []), textBlock: block({size: 24})};
    const target = {...newItem('paragraph', 'Body', []), textBlock: block()};
    const report = initializeProject({title: 'Proof', pages: [{name: 'Cover', width: 612, height: 792, items: [source, target]}]});
    const container = report.pages[0];
    let revision = 0;
    let selection: SceneLayer[] = [source];
    const clipboard = appearanceSession({
      current: () => ({report, container, selection, blocked: false, revision}),
      change(edit) { edit(); revision++; },
      feedback() {}, present() {}, refreshParagraph() {}, layerHeight: () => 792
    });
    expect(clipboard.copy()).toBe(true);
    selection = [target];
    expect(clipboard.paste()).toBe(true);
    revision++;
    await Promise.resolve();
    expect(target.textBlock.size).toBe(12);

    expect(clipboard.paste()).toBe(true);
    await Promise.resolve();
    expect(target.textBlock.size).toBe(24);
    expect(revision).toBe(2);
  });
});
