import type {SceneLayer, ScenePage} from './scene-model.js';
import type {ShapeAppearance, ShapeStyle, VectorShape} from './vector-model.js';
import {walkItems, drawingHeight} from './graphics.js';
import {validPageId} from './navigation.js';
import {uniqueStyleName} from './paragraph-styles.js';
import {validText} from './report-text.js';
import {canShadow, validShadow} from './shadows.js';
import {defaultStroke, validFade, validGradient, validStroke, vectorCommands} from './vectors.js';

export const maxShapeStyles = 40;
const parts = ['fill', 'stroke', 'shadow'] as const;
type ShapeLayer = SceneLayer & {vector: VectorShape};
const colorPattern = /^#[0-9a-f]{6}$/i;
function equal(left: unknown, right: unknown): boolean {
  if (left === right) return true;
  if (!left || !right || typeof left !== 'object' || typeof right !== 'object'
    || Array.isArray(left) !== Array.isArray(right)) return false;
  const before = left as Record<string, unknown>, after = right as Record<string, unknown>;
  const keys = Object.keys(before);
  return keys.length === Object.keys(after).length &&
    keys.every(key => Object.hasOwn(after, key) && equal(before[key], after[key]));
}

export function shapeStyleSelection(entries: readonly SceneLayer[]): ShapeLayer[] {
  const vector = entries[0]?.vector;
  if (!vector) return [];
  const shapes = entries.filter((entry): entry is ShapeLayer => !entry.locked
    && entry.vector?.closed === vector.closed && canShadow(entry));
  return shapes.length === entries.length ? shapes : [];
}

export function validShapeStyleName(name: unknown): name is string {
  return typeof name === 'string' && !!name.trim() && validText(name, 60);
}

export function shapeAppearance(entry: ShapeLayer): ShapeAppearance {
  const {vector, shadow} = entry;
  const {closed, color, opacity = 1, noFill = false, gradient, fade} = vector;
  const stroke = vector.stroke ?? (closed ? null : defaultStroke(color, false));
  return {
    closed,
    fill: closed ? {color, opacity, noFill, ...(fade ? {fade: {...fade}} : {}), gradient: gradient ? {angle: gradient.angle,
      stops: gradient.stops.map(stop => ({offset: stop.offset, color: stop.color, opacity: stop.opacity ?? 1}))} : null} : null,
    stroke: stroke ? {color: stroke.color, width: stroke.width, opacity: stroke.opacity,
      cap: stroke.cap, join: stroke.join, pattern: stroke.pattern,
      ...(stroke.endWidth != null ? {endWidth: stroke.endWidth} : {})} : null,
    shadow: shadow ? {x: shadow.x, y: shadow.y, blur: shadow.blur, opacity: shadow.opacity, color: shadow.color} : null
  };
}

export function hasShapeOverrides(entry: ShapeLayer, style: ShapeStyle) {
  const appearance = shapeAppearance(entry);
  return parts.some(part => !equal(appearance[part], style.appearance[part]));
}

export function applyShapeStyle(entry: ShapeLayer, owner: ScenePage, style: ShapeStyle, previous: ShapeAppearance | null = null) {
  const current = shapeAppearance(entry);
  const appearance = {...style.appearance};
  function preserveOverride<Part extends typeof parts[number]>(part: Part) {
    if (previous && !equal(current[part], previous[part])) appearance[part] = current[part];
  }
  for (const part of parts) preserveOverride(part);
  paintShape(entry, appearance, drawingHeight(entry, owner));
  entry.shapeStyleId = style.id;
}

export function paintShape(entry: ShapeLayer, appearance: ShapeAppearance, height: number) {
  const {vector} = entry;
  if (appearance.fill) {
    const {color, opacity, noFill, gradient, fade} = appearance.fill;
    Object.assign(vector, {color, opacity, noFill});
    if (gradient) vector.gradient = structuredClone(gradient);
    else delete vector.gradient;
    if (fade) vector.fade = {...fade};
    else delete vector.fade;
  }
  if (appearance.stroke) vector.stroke = {...appearance.stroke};
  else if (appearance.fill?.noFill) vector.stroke = defaultStroke(appearance.fill.color, true);
  else delete vector.stroke;
  if (appearance.shadow) entry.shadow = {...appearance.shadow};
  else delete entry.shadow;
  entry.commands = vectorCommands(vector, height);
}

export function* styledShapes(report: {pages: ScenePage[]; masters: ScenePage[]; graphics: ScenePage[]}, styleId: string): Generator<{entry: ShapeLayer; owner: ScenePage}> {
  for (const owner of [...report.pages, ...report.masters, ...report.graphics]) {
    for (const entry of walkItems(owner.items)) {
      if (entry.vector && entry.shapeStyleId === styleId) yield {entry: entry as ShapeLayer, owner};
    }
  }
}

const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);

export function validShapeStyles(styles: unknown): styles is ShapeStyle[] {
  if (!Array.isArray(styles) || styles.length > maxShapeStyles) return false;
  const ids = new Set(), names = new Set();
  for (const style of styles as unknown[]) {
    if (!object(style) || !validPageId(style.id) || ids.has(style.id) || !validShapeStyleName(style.name)) return false;
    const name = style.name.trim().toLowerCase();
    if (names.has(name) || !validAppearance(style.appearance)) return false;
    ids.add(style.id);
    names.add(name);
  }
  return true;
}

function validAppearance(appearance: unknown): appearance is ShapeAppearance {
  if (!object(appearance) || typeof appearance.closed !== 'boolean') return false;
  const {closed, fill, stroke, shadow} = appearance;
  if (closed) {
    if (!object(fill) || typeof fill.color !== 'string' || !colorPattern.test(fill.color)
      || typeof fill.opacity !== 'number' || !Number.isFinite(fill.opacity) || fill.opacity < 0 || fill.opacity > 1
      || (fill.fade !== undefined && (!validFade(fill.fade) || fill.gradient !== null))
      || typeof fill.noFill !== 'boolean' || (fill.gradient !== null && (!fill.gradient || !validGradient(fill.gradient)))) return false;
  } else if (fill !== null || !stroke) return false;
  return (stroke === null || (!!validStroke(stroke) && (!closed || stroke.endWidth == null)))
    && (shadow === null || !!validShadow(shadow));
}

export function copyShapeStyles(styles: readonly ShapeStyle[] | undefined, entries: readonly SceneLayer[]) {
  const used = new Set(entries.map(entry => entry.shapeStyleId));
  return (styles ?? []).filter(style => used.has(style.id));
}

export function importShapeStyles(destination: readonly ShapeStyle[] | undefined, source: readonly ShapeStyle[] | undefined,
  entries: readonly SceneLayer[]) {
  const styles = [...(destination ?? [])], ids = new Map<string, string>();
  for (const style of copyShapeStyles(source, entries)) {
    const same = styles.find(candidate => candidate.name === style.name && equal(candidate.appearance, style.appearance));
    if (same) {
      ids.set(style.id, same.id);
      continue;
    }
    if (styles.length >= maxShapeStyles) throw Error('The report supports up to ' + maxShapeStyles + ' shape styles.');
    const id = styles.some(candidate => candidate.id === style.id) ? crypto.randomUUID() : style.id;
    styles.push({...structuredClone(style), id, name: uniqueStyleName(styles, style.name)});
    ids.set(style.id, id);
  }
  for (const entry of entries) {
    if (entry.shapeStyleId && ids.has(entry.shapeStyleId)) entry.shapeStyleId = ids.get(entry.shapeStyleId);
    else if (entry.shapeStyleId) delete entry.shapeStyleId;
  }
  return styles;
}
