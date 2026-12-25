import {describe, expect, it, vi} from 'vitest';
import {navigatorModel} from './navigator.js';
import {initializeProject} from './project-state.js';
import type {SceneLayer} from './scene-model.js';

const view = {pageIndex: 0, masterId: null, inGraphic: false, inGroup: false, masterStack: false,
  items: [], selected: new Set<string>()};
const report = () => initializeProject({title: 'Report', pages: [{name: 'Cover', width: 612, height: 792, items: []}]});

describe('report navigator', () => {
  it('keeps thumbnails lazy and supplies a fresh renderer when artwork changes', () => {
    const scene = report();
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    const draw = vi.fn(() => svg);
    const model = navigatorModel(draw);
    const pages = {...view, tab: 'pages'} as const;
    const first = model.present(scene, pages).cards[0];

    expect(draw).not.toHaveBeenCalled();
    expect(model.present(scene, pages).cards[0].thumbnail).toBe(first.thumbnail);
    expect(first.thumbnail()).toBe(svg);
    expect(draw).toHaveBeenCalledWith(scene.pages[0], 0, false);
    model.invalidate();
    expect(model.present(scene, pages).cards[0].thumbnail).not.toBe(first.thumbnail);
    expect(draw).toHaveBeenCalledOnce();
  });

  it('lists above-page and behind-page master layers in visual stacking order', () => {
    const layer = (id: string, masterLayer?: SceneLayer['masterLayer']): SceneLayer =>
      ({id, name: id, kind: 'shape', commands: [], x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, masterLayer});
    const items = [layer('under', 'under'), layer('upper first'), layer('upper second')];
    const model = navigatorModel(() => document.createElementNS('http://www.w3.org/2000/svg', 'svg'));
    const state = model.present(report(), {...view, tab: 'layers', masterId: 'master', masterStack: true, items});
    expect(state.layers.map(row => row.id)).toEqual(['band-over', 'upper second', 'upper first', 'band-under', 'under']);
    expect(state.footer.importDisabled).toBe(true);
  });
});
