import {beforeAll, describe, expect, it, vi} from 'vitest';
import {loadFontMetrics} from './fonts.js';
import {initializeProject} from './project-state.js';
import type {SceneLayer, ScenePage, TextBlock} from './scene-model.js';
import {newItem} from './scene.js';
import {continueTextStory, planStorySplit, planTextLink} from './story-editing.js';
import {reflowText} from './text-layout.js';

beforeAll(async () => {
  const metrics = {ascent: 800, descent: -200, advances: Array<number>(95).fill(500), extended: {}};
  vi.stubGlobal('fetch', vi.fn(async () => Response.json(Array(4).fill(metrics))));
  try { await loadFontMetrics(); }
  finally { vi.unstubAllGlobals(); }
});

function frame(text: string, details: Partial<TextBlock> = {}): SceneLayer & {textBlock: TextBlock} {
  return {...newItem('paragraph', 'Text frame', []),
    textBlock: {text, x: 36, baseline: 48, width: 180, height: 12, size: 12, leading: 16, font: 0, ...details}};
}

function page(items: ScenePage['items']): ScenePage {
  return {name: 'Report page', width: 612, height: 792, items};
}

describe('linked text editing', () => {
  it('keeps existing continuation order and appends styled text only at the end of the story', () => {
    const first = frame('First'), tail = frame(''), next = frame('Next', {styles: [{start: 0, end: 4, font: 1}]});
    const opening = page([first]), destination = page([tail, next]);
    const report = initializeProject({title: 'Report', pages: [opening, destination]});
    const appended = continueTextStory(report, first, opening, destination);
    destination.items[0] = appended;
    const invalid = planTextLink(report, {entry: first, owner: opening}, next, destination);
    expect(invalid.issue).toBeDefined();

    const valid = planTextLink(report, {entry: appended, owner: destination}, next, destination);
    valid.apply?.();
    const thread = first.textBlock.thread!;
    expect(report.stories[thread]).toBe('First\nNext');
    expect(report.storyStyles[thread]).toEqual([{start: 6, end: 10, font: 1}]);
    expect(next.textBlock.order).toBe(2);
  });

  it('splits a story into independent frames with style ranges measured from each frame’s text', () => {
    const thread = 'story';
    const first = frame('', {thread, order: 0, height: 20});
    const second = frame('', {thread, order: 1, height: 20});
    const report = initializeProject({title: 'Report', pages: [page([first]), page([second])],
      stories: {[thread]: 'First\nSecond'}, storyStyles: {[thread]: [{start: 6, end: 12, font: 1}]}});
    reflowText(report);
    const split = planStorySplit(report, first);
    expect(split?.apply().map(({entry}) => entry)).toEqual([first, second]);
    expect(report.stories[thread]).toBeUndefined();
    expect(first.textBlock.thread).toBeUndefined();
    expect(second.textBlock.text).toBe('Second');
    expect(second.textBlock.styles).toEqual([{start: 0, end: 6, font: 1}]);
  });
});
