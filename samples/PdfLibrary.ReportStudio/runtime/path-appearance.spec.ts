import {expect, it} from 'vitest';
import {revisePathAppearance} from './path-appearance.js';
import {rectangleVector, validGradient} from './vectors.js';

it('keeps an edited imported gradient stop between closely spaced neighbors', () => {
  const vector = {...rectangleVector({x: 10, y: 10, width: 200, height: 100}), gradient: {
    angle: 12, stops: [0, .15, .1502, .1504, 1].map(offset => ({offset, color: '#193945'}))
  }};
  const result = revisePathAppearance(vector, {type: 'stop-offset', index: 2, value: 0});
  expect(validGradient(result?.gradient)).toBe(true);
  expect(result?.gradient?.stops[2].offset).toBeGreaterThan(.15);
  expect(result?.gradient?.stops[2].offset).toBeLessThan(.1504);
  expect(vector.gradient.stops[2].offset).toBe(.1502);
  expect(revisePathAppearance(vector, {type: 'remove-stop', index: 0})).toBeNull();
});
