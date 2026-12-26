import {describe, expect, it} from 'vitest';
import {marginGeometry, marginLayout} from './guide-gestures.js';
import {nearestRulerTick} from './rulers.js';
import type {ScenePage} from './scene-model.js';

const letter: ScenePage = {name: 'Cover', width: 612, height: 792, items: []};

describe('ruler margin gestures', () => {
  it('snaps the right margin edge in page coordinates while retaining the grab offset', () => {
    const drag = marginGeometry(letter, 'right', {x: 578, y: 0});
    const draft = marginLayout(letter, 'right', drag, {x: 562, y: 0}, value => nearestRulerTick(value, 'in'));

    expect(draft?.margins).toEqual({top: 36, right: 54, bottom: 36, left: 36});
    expect(letter.layout).toBeUndefined();
  });

  it('limits a dragged margin to the space required by the column grid', () => {
    const owner = {...letter, width: 200, columnGrid: {count: 3, gutter: 50}};
    const drag = marginGeometry(owner, 'right', {x: 164, y: 0});
    const draft = marginLayout(owner, 'right', drag, {x: 100, y: 0}, value => value);

    expect(draft?.margins.right).toBe(58);
    expect(draft?.margins.left).toBe(36);
  });
});
