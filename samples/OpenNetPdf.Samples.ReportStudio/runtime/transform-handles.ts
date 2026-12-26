import type {Placement, Point, Rect, SceneLayer, Size} from './scene-model.js';

type Resize = {box: Rect; x: number; y: number; inverse: DOMMatrixReadOnly; localStart: Point};
type ResizeOptions = {center: boolean; proportional: boolean};
type Rotate = {origin: Placement; center: Point; localCenter: DOMPointReadOnly; startAngle: number};

import {itemMatrix} from './navigation.js';

const limit = (value: number, low: number, high: number) => Math.max(low, Math.min(value, high));
const round = (value: number) => Number(value.toFixed(6));

export const resizeGrips = [
  ['nw', -1, -1], ['n', 0, -1], ['ne', 1, -1], ['w', -1, 0],
  ['e', 1, 0], ['sw', -1, 1], ['s', 0, 1], ['se', 1, 1]
] as const;

export function boxPoint(box: Rect, x: number, y: number) {
  return new DOMPoint(box.x + box.width * (x + 1) / 2, box.y + box.height * (y + 1) / 2);
}

export function transformBounds(box: Rect, matrix: DOMMatrixReadOnly) {
  const points = [-1, 1].flatMap(y => [-1, 1].map(x => boxPoint(box, x, y).matrixTransform(matrix)));
  const left = Math.min(...points.map(point => point.x)), top = Math.min(...points.map(point => point.y));
  return {x: left, y: top, width: Math.max(...points.map(point => point.x)) - left,
    height: Math.max(...points.map(point => point.y)) - top};
}

export function selectionGeometry(entry: Placement & Pick<SceneLayer, 'textBlock' | 'tableFrame'>, local: Rect) {
  const frame = entry.textBlock?.height != null || Boolean(entry.tableFrame);
  if (frame || !entry.basis) return {frame, box: local, matrix: itemMatrix(entry)};
  // Artwork with a baked-in affine basis uses the bounds along its editable
  // rotation and scale axes. Frame handles use the full affine transform.
  return {frame, box: transformBounds(local, new DOMMatrix(entry.basis)), matrix: itemMatrix({...entry, basis: null})};
}

export function selectionPivot({box, matrix}: ReturnType<typeof selectionGeometry>, point: Point | null) {
  return boxPoint(box, point?.x ?? 0, point?.y ?? 0).matrixTransform(matrix);
}

function resizeFractions(box: Rect, dx: number, dy: number, x: number, y: number, center: boolean, proportional: boolean) {
  const motion = center ? 2 : 1;
  let fx = x ? 1 + motion * x * dx / box.width : 1;
  let fy = y ? 1 + motion * y * dy / box.height : 1;
  if (proportional && box.width > 0 && box.height > 0) {
    const widthWeight = x ? box.width ** 2 : 0;
    const heightWeight = y ? box.height ** 2 : 0;
    fx = fy = (widthWeight * fx + heightWeight * fy) / (widthWeight + heightWeight);
  }
  return {fx, fy};
}

export function resizeFrame(current: Resize, point: DOMPointReadOnly, {center, proportional}: ResizeOptions,
  minimumWidth: number, minimumHeight: number, snapSize: (size: number) => number) {
  const {box, x, y, inverse, localStart} = current;
  const local = point.matrixTransform(inverse);
  const {fx, fy} = resizeFractions(box, local.x - localStart.x, local.y - localStart.y, x, y, center, proportional);
  let width, height;
  if (proportional) {
    const shared = limit(fx, Math.max(minimumWidth / box.width, minimumHeight / box.height),
      Math.min(2880 / box.width, 2880 / box.height));
    width = box.width * shared;
    height = box.height * shared;
  } else {
    width = x ? limit(snapSize(box.width * fx), minimumWidth, 2880) : box.width;
    height = y ? limit(snapSize(box.height * fy), minimumHeight, 2880) : box.height;
  }
  return resizeFrameBox(box, width, height, center ? {x: 0, y: 0} : {x: -x, y: -y});
}

function resizeFrameBox(box: Rect, width: number, height: number, pivot: Point) {
  return {x: round(box.x + (box.width - width) * (pivot.x + 1) / 2),
    y: round(box.y + (box.height - height) * (pivot.y + 1) / 2), width: round(width), height: round(height)};
}

export function resizeFrameTo(box: Rect, axis: keyof Size, target: number, proportional: boolean, pivot: Point,
  minimumWidth: number, minimumHeight: number) {
  let {width, height} = box;
  if (proportional) {
    const factor = limit(target / box[axis], Math.max(minimumWidth / width, minimumHeight / height),
      Math.min(2880 / width, 2880 / height));
    width *= factor;
    height *= factor;
  } else if (axis === 'width') width = limit(target, minimumWidth, 2880);
  else height = limit(target, minimumHeight, 2880);
  return resizeFrameBox(box, width, height, pivot);
}

export function axisLengths(matrix: DOMMatrixReadOnly) {
  return {width: Math.hypot(matrix.a, matrix.b), height: Math.hypot(matrix.c, matrix.d)};
}

export function anchoredTransform<Changes extends Partial<Placement>>(origin: Placement, changes: Changes, anchor: DOMPointReadOnly) {
  const original = itemMatrix(origin);
  const opposite = anchor.matrixTransform(original);
  const updated = anchor.matrixTransform(itemMatrix({...origin, ...changes}));
  return {...changes, x: round(origin.x + opposite.x - updated.x), y: round(origin.y + opposite.y - updated.y)};
}

export function proportionalScale(origin: Placement, axis: 'scaleX' | 'scaleY', target: number) {
  const factor = limit(target / origin[axis], Math.max(.01 / origin.scaleX, .01 / origin.scaleY),
    Math.min(100 / origin.scaleX, 100 / origin.scaleY));
  return {scaleX: round(origin.scaleX * factor), scaleY: round(origin.scaleY * factor)};
}

export function resizeArtwork(current: Resize & {origin: Placement}, point: DOMPointReadOnly, {center, proportional}: ResizeOptions) {
  const {box, origin, x, y, inverse, localStart} = current;
  const local = point.matrixTransform(inverse);
  let {fx, fy} = resizeFractions(box, local.x - localStart.x, local.y - localStart.y, x, y, center, proportional);
  if (proportional && box.width > 0 && box.height > 0)
    fx = fy = limit(fx, Math.max(.01 / origin.scaleX, .01 / origin.scaleY),
      Math.min(100 / origin.scaleX, 100 / origin.scaleY));
  const changes = {scaleX: round(limit(origin.scaleX * fx, .01, 100)), scaleY: round(limit(origin.scaleY * fy, .01, 100))};
  const anchor = boxPoint(box, center ? 0 : -x, center ? 0 : -y);
  return anchoredTransform({...origin, basis: null}, changes, anchor);
}

export function rotateArtwork(current: Rotate, point: Point, snap: boolean) {
  const {origin, center, localCenter, startAngle} = current;
  const angle = Math.atan2(point.y - center.y, point.x - center.x);
  const delta = (angle - startAngle) * 180 / Math.PI;
  let rotation = (origin.rotation + delta + 900) % 360 - 180;
  if (snap) rotation = Math.round(rotation / 15) * 15;
  return anchoredTransform(origin, {rotation: round(rotation)}, localCenter);
}
