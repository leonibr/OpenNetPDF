import {describe, expect, it} from 'vitest';
import {moveStyles, replaceStyledRanges, styleRange, validStyles} from './text-styles';

describe('Text style ranges', () => {
  it('merges touching runs of the same style and preserves different font runs', () => {
    expect(styleRange([{start: 0, end: 2, font: 1}, {start: 2, end: 4, font: 2}], 1, 4, {color: 0x123456})).toEqual([
      {start: 0, end: 1, font: 1},
      {start: 1, end: 2, font: 1, color: 0x123456},
      {start: 2, end: 4, font: 2, color: 0x123456}
    ]);
    expect(styleRange([{start: 0, end: 2, font: 1}], 1, 4, {font: 1})).toEqual([{start: 0, end: 4, font: 1}]);
  });

  it('preserves the selected run and shifts the next run when typing a replacement', () => {
    expect(moveStyles([{start: 1, end: 2, font: 1}, {start: 2, end: 3, font: 2}], 'abc', 'aXYZc',
      {start: 1, end: 2})).toEqual([{start: 1, end: 4, font: 1}, {start: 4, end: 5, font: 2}]);
  });

  it('shifts styled data substitutions by their cumulative change in length', () => {
    expect(replaceStyledRanges([{start: 0, end: 3, font: 1}, {start: 4, end: 7, font: 2}],
      [{start: 0, end: 3}, {start: 4, end: 7}], 5)).toEqual([
      {start: 0, end: 5, font: 1},
      {start: 6, end: 11, font: 2}
    ]);
  });

  it('rejects overlapping runs and references to missing fonts', () => {
    expect(validStyles([{start: 0, end: 2, font: 1}, {start: 1, end: 3}], 3, 2)).toBe(false);
    expect(validStyles([{start: 0, end: 2, font: 2}], 3, 2)).toBe(false);
    expect(validStyles([{start: 0, end: 2, font: 1}, {start: 2, end: 3}], 3, 2)).toBe(true);
  });
});
