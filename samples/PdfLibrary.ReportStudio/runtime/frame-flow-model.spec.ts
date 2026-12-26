import {describe, expect, it} from 'vitest';
import {frameFlows, linkableText} from './frame-flow-model';
import type {SceneLayer, ScenePage, TextBlock} from './scene-model';

function layer(id: string, attrs: Partial<SceneLayer> = {}): SceneLayer {
  return {id, name: id, kind: 'paragraph', commands: [], x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, ...attrs};
}

function textFrame(id: string, attrs: Partial<TextBlock> = {}): SceneLayer {
  return layer(id, {textBlock: {text: 'Example', x: 12, baseline: 18, width: 80, height: 48, size: 10, leading: 14, font: 0, ...attrs}});
}

function page(items: SceneLayer[]): ScenePage {
  return {name: 'Example', height: 792, width: 612, items};
}

describe('Frame flow', () => {
  it('links continuations in story order even when the pages are rearranged', () => {
    const first = textFrame('first', {thread: 'news', order: 0});
    const second = textFrame('second', {thread: 'news', order: 1});
    const standalone = textFrame('standalone');
    const frames = frameFlows([page([second, standalone]), page([first])]);
    expect(frames.get(first)).toMatchObject({index: 1, next: {item: second, index: 0}});
    expect(frames.get(second)).toMatchObject({previous: {item: first}});
    expect(frames.get(standalone)?.next).toBeUndefined();
  });

  it('keeps table and text chains separate even if their identifiers match', () => {
    const first = layer('table-1', {kind: 'table', tableFrame: {tableId: 'shared', order: 0, x: 0, y: 0, width: 80, height: 48}});
    const second = layer('table-2', {kind: 'table', tableFrame: {tableId: 'shared', order: 1, x: 0, y: 0, width: 80, height: 48}});
    const story = textFrame('story', {thread: 'shared', order: 0});
    const frames = frameFlows([page([story, first]), page([second])]);
    expect(frames.get(first)?.next?.item).toBe(second);
    expect(frames.get(second)?.previous?.item).toBe(first);
    expect(frames.get(story)?.next).toBeUndefined();
  });

  it('carries hidden and locked ancestor state into nested frames', () => {
    const frame = textFrame('nested', {thread: 'news', order: 1});
    const inner = layer('inner', {kind: 'group', children: [frame]});
    const outer = layer('outer', {kind: 'group', children: [inner], hidden: true, locked: true});
    expect(frameFlows([page([outer])]).get(frame)).toMatchObject({hidden: true, parentLocked: true});
  });

  it('allows data-driven text as a source and keeps it out of target choices', () => {
    const frame = textFrame('data', {dataText: {source: '{{1}}', fields: []}});
    expect(linkableText(frame)).toBe(true);
    expect(linkableText(frame, true)).toBe(false);
    expect(linkableText({...frame, hidden: true})).toBe(false);
  });
});
