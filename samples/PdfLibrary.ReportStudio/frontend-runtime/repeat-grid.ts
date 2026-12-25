import type {Point, Size} from './scene-model.js';

export type RepeatGrid = {columns: number; rows: number; horizontal: number; vertical: number};

export const maxRepeatCells = 100;
const maxGap = 2880;

export function repeatOffsets(box: Size, {columns, rows, horizontal, vertical}: RepeatGrid): Point[] | null {
  if (!Number.isInteger(columns) || !Number.isInteger(rows) || columns < 1 || rows < 1
    || columns * rows < 2 || columns * rows > maxRepeatCells
    || ![horizontal, vertical].every(value => Number.isFinite(value) && value >= 0 && value <= maxGap))
    return null;
  const offsets = [];
  for (let row = 0; row < rows; row++) {
    for (let column = row ? 0 : 1; column < columns; column++) {
      offsets.push({x: column * (box.width + horizontal), y: row * (box.height + vertical)});
    }
  }
  return offsets;
}
