import {describe, expect, it, vi} from 'vitest';
import {editorFlow} from './editor-flow.js';
import {paragraphInspectorState} from './paragraph-inspector.js';
import {initializeProject} from './project-state.js';
import type {SceneLayer, TextBlock} from './scene-model.js';

function frame(id: string, order: number): SceneLayer & {textBlock: TextBlock} {
  return {id, name: id, kind: 'paragraph', x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: [],
    textBlock: {thread: 'story', order, text: '', x: 36, baseline: 60, width: 240, height: 80, size: 18, leading: 22, font: 0}};
}

describe('linked frame navigation', () => {
  it('finds adjacent frames and labels their positions when saved order values have gaps', () => {
    const first = frame('first', 2), second = frame('second', 8);
    const report = initializeProject({title: 'Flow', stories: {story: 'Linked copy'}, pages: [
      {id: 'page-1', name: 'Page 1', width: 612, height: 792, items: [first]},
      {id: 'page-2', name: 'Page 2', width: 612, height: 792, items: [second]}
    ]});
    let index = 0;
    const select = vi.fn(), change = vi.fn();
    const noop = () => {};
    const flow = editorFlow({
      current: () => ({report, index, owner: report.pages[index], inDefinition: false}),
      useSelectTool: noop, change, showLinks: noop, refreshParagraph: noop,
      selectPage: noop, select, selectLinked: noop,
      activatePage: next => { index = next; }, showLayers: noop, selectWithinGroups: noop, feedback: noop
    });
    expect(paragraphInspectorState(report, first, false, false).flow)
      .toMatchObject({previous: false, continued: true, summary: 'Linked frame 1 of 2.'});
    expect(paragraphInspectorState(report, second, false, false).flow)
      .toMatchObject({previous: true, continued: false, summary: 'Linked frame 2 of 2.'});

    flow.step(first, 'next');
    expect(index).toBe(1);
    expect(select).toHaveBeenLastCalledWith(second);
    flow.step(second, 'previous');
    expect(index).toBe(0);
    expect(select).toHaveBeenLastCalledWith(first);
    expect(change).not.toHaveBeenCalled();
  });
});
