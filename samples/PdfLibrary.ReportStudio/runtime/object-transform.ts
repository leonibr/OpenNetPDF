import type {Placement, Point, Rect, SceneLayer, Size} from './scene-model.js';
import {minimumTextWidth} from './text-layout.js';
import {anchoredTransform, axisLengths, boxPoint, proportionalScale, resizeFrameTo, selectionGeometry} from './transform-handles.js';

export type LengthProperty = 'x' | 'y' | keyof Size;
export type NumericProperty = LengthProperty | 'scaleX' | 'scaleY' | 'rotation';
type ObjectNumericEdit = {kind: 'number'; key: NumericProperty; value: number; proportional: boolean};
export type ObjectEdit = {kind: 'name' | 'layer'; value: string} | {kind: 'unlock'} | ObjectNumericEdit;

const round = (value: number) => Number(value.toFixed(6));
const clamp = (value: number, low: number, high: number) => round(Math.max(low, Math.min(high, value)));

export function applyFrameRect(entry: SceneLayer, rect: Rect, box: Rect, baseline?: number) {
  if (entry.tableFrame) Object.assign(entry.tableFrame, rect);
  else if (entry.textBlock)
    Object.assign(entry.textBlock, {x: rect.x, width: rect.width, height: rect.height,
      baseline: round((baseline ?? entry.textBlock.baseline) + rect.y - box.y)});
}

export function resizeGeometry(entry: SceneLayer, local: Rect | null | undefined) {
  if (!local) return null;
  const {frame, box, matrix} = selectionGeometry(entry, local);
  const lengths = axisLengths(matrix);
  return {frame, box, lengths, dimensions: {
    width: box.width > .001 && lengths.width > .000001 ? box.width * lengths.width : 0,
    height: box.height > .001 && lengths.height > .000001 ? box.height * lengths.height : 0
  }};
}

type Geometry = NonNullable<ReturnType<typeof resizeGeometry>>;
type EditPlan = {apply: () => void; message: string; reflow?: boolean};

export function planObjectResize(entry: SceneLayer, geometry: Geometry, axis: keyof Size, value: number, proportional: boolean, pivot: Point) {
  const {frame, box, lengths, dimensions} = geometry;
  if (!dimensions[axis]) return null;
  if (frame) {
    const minimumWidth = entry.tableFrame ? 40 : minimumTextWidth(entry.textBlock?.columns);
    const rect = resizeFrameTo(box, axis, value / lengths[axis], proportional, pivot, minimumWidth, entry.tableFrame ? 8 : 4);
    const {baseline} = entry.textBlock ?? {};
    return {size: rect[axis] * lengths[axis], changed: rect.width !== box.width || rect.height !== box.height,
      reflow: !!entry.textBlock, apply: () => applyFrameRect(entry, rect, box, baseline)};
  }
  const scaleAxis = axis === 'width' ? 'scaleX' : 'scaleY';
  const scale = clamp(value / box[axis], .01, 100);
  const changes = proportional ? proportionalScale(entry, scaleAxis, scale) : {[scaleAxis]: scale};
  const placement = anchoredTransform({...entry, basis: null}, changes, boxPoint(box, pivot.x, pivot.y));
  return {size: box[axis] * Math.abs(changes[scaleAxis]),
    changed: entry.scaleX !== (changes.scaleX ?? entry.scaleX) || entry.scaleY !== (changes.scaleY ?? entry.scaleY),
    reflow: false, apply: () => Object.assign(entry, placement)};
}

export function planObjectTransform(entry: SceneLayer, edit: ObjectNumericEdit, local: Rect | null | undefined,
  position: Point, pivot: Point | null, scalable: boolean): EditPlan | undefined {
  const {key, value, proportional} = edit;
  if (!Number.isFinite(value)) return;
  if (key === 'x' || key === 'y') {
    const target = clamp(entry[key] + value - position[key], -10000, 10000);
    return {message: 'Object positioned', apply() { entry[key] = target; }};
  }
  if (key === 'width' || key === 'height') {
    const geometry = scalable ? resizeGeometry(entry, local) : null;
    if (!geometry) return;
    const plan = planObjectResize(entry, geometry, key, value, proportional, pivot ?? {x: 0, y: 0});
    return plan?.changed ? {message: geometry.frame ? 'Frame resized' : 'Object resized', apply: plan.apply, reflow: plan.reflow} : undefined;
  }
  let changes: Partial<Placement>;
  if (key === 'rotation') changes = {rotation: clamp(value, -360, 360)};
  else {
    if (!scalable) return;
    const scale = clamp(value / 100, .01, 100);
    changes = proportional ? proportionalScale(entry, key, scale) : {[key]: scale};
  }
  const geometry = local && selectionGeometry(entry, local);
  const origin = geometry && !geometry.frame ? {...entry, basis: null} : entry;
  const anchor = geometry ? boxPoint(geometry.box, pivot?.x ?? 0, pivot?.y ?? 0) : new DOMPoint();
  const placement = anchoredTransform(origin, changes, anchor);
  return {message: 'Object transformed', apply() { Object.assign(entry, placement); }};
}
