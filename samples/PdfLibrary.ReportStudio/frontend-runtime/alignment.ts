import type {AlignmentGuide, Point, Rect, Size} from './scene-model.js';

type Axis = keyof Point;
export type SnapGuide = Pick<AlignmentGuide, 'axis' | 'position'>;
type AlignmentObject = {id: string; box: Rect; locked?: boolean};
type Arrangement = {axis: Axis; anchor: number} | {axis: Axis; space: true};
type SnapMatch = {guide: number; distance: number};

export function alignDrag(box: Rect, candidates: readonly Rect[], dx: number, dy: number, tolerance: number,
  fallback: (value: number) => number, guides: readonly SnapGuide[] = []) {
  function match(axis: Axis, dimension: keyof Size, delta: number) {
    const stops = [box[axis], box[axis] + box[dimension] / 2, box[axis] + box[dimension]];
    let best: SnapMatch | null = null;
    function consider(guide: number, best: SnapMatch | null) {
      for (const stop of stops) {
        const distance = guide - stop - delta;
        if (Math.abs(distance) <= tolerance && (!best || Math.abs(distance) < Math.abs(best.distance)))
          best = {guide, distance};
      }
      return best;
    }
    for (const guide of guides) if (guide.axis === axis) best = consider(guide.position, best);
    for (const reference of candidates) {
      best = consider(reference[axis], best);
      best = consider(reference[axis] + reference[dimension] / 2, best);
      best = consider(reference[axis] + reference[dimension], best);
    }
    return best ? {delta: delta + best.distance, guide: best.guide}
      : {delta: fallback(box[axis] + delta) - box[axis], guide: null};
  }
  return {x: match('x', 'width', dx), y: match('y', 'height', dy)};
}

export function unionBounds(boxes: readonly Rect[]) {
  const minX = Math.min(...boxes.map(box => box.x));
  const minY = Math.min(...boxes.map(box => box.y));
  return {x: minX, y: minY, width: Math.max(...boxes.map(box => box.x + box.width)) - minX,
    height: Math.max(...boxes.map(box => box.y + box.height)) - minY};
}

const arrangements = new Map<string, Arrangement>([
  ['left', {axis: 'x', anchor: 0}], ['horizontal-center', {axis: 'x', anchor: .5}],
  ['right', {axis: 'x', anchor: 1}], ['top', {axis: 'y', anchor: 0}],
  ['vertical-center', {axis: 'y', anchor: .5}], ['bottom', {axis: 'y', anchor: 1}],
  ['space-horizontal', {axis: 'x', space: true}], ['space-vertical', {axis: 'y', space: true}]
]);

export function arrangeObjects(objects: readonly AlignmentObject[], action: string, reference: string,
  keyId: string | null | undefined, page: Rect | null, margins?: Rect | null) {
  const rule = arrangements.get(action);
  if (!rule) return [];
  const {axis} = rule, dimension = axis === 'x' ? 'width' : 'height';
  const space = 'space' in rule;
  const moving = objects.filter(object => !object.locked && (reference !== 'key' || object.id !== keyId));
  const minimum = space ? (reference === 'selection' ? 3 : 2) : (reference === 'selection' ? 2 : 1);
  if (moving.length < minimum || (space && reference === 'key')) return [];

  const target = reference === 'selection' ? unionBounds(moving.map(object => object.box))
    : reference === 'key' ? objects.find(object => object.id === keyId)?.box
    : reference === 'margins' ? margins
    : reference === 'page' ? page : null;
  if (!target) return [];

  if (!space) {
    const {anchor} = rule;
    const line = target[axis] + target[dimension] * anchor;
    return moving.map(({id, box}) => ({id, axis, delta: line - box[axis] - box[dimension] * anchor}));
  }

  const ordered = moving.toSorted((a, b) => a.box[axis] - b.box[axis]);
  const total = ordered.reduce((sum, {box}) => sum + box[dimension], 0);
  const gap = (target[dimension] - total) / (ordered.length - 1);
  let edge = target[axis];
  return ordered.map(({id, box}) => {
    const delta = edge - box[axis];
    edge += box[dimension] + gap;
    return {id, axis, delta};
  });
}
