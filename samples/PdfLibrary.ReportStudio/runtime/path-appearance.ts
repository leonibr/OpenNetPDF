import {validPaintColor} from './paint-colors.js';
import {colorHex, parseColor} from './scene.js';
import type {StrokeCap, StrokeJoin, StrokePattern, VectorGradient, VectorShape, VectorStroke} from './vector-model.js';
import {defaultFade, defaultStroke, strokeCaps, strokeJoins, strokePatterns, validGradient, validStroke} from './vectors.js';

export const fillTypes = [
  ['solid', 'Solid'], ['gradient', 'Linear gradient'], ['fade', 'Stacked fade'], ['none', 'None']
] as const;
type FillType = typeof fillTypes[number][0];
export type NumberProperty = 'fill-opacity' | 'stroke-width' | 'stroke-opacity' | 'angle';
export type StopProperty = 'stop-opacity' | 'stop-offset';
export type PathAppearanceEdit =
  | {type: 'fill-type'; value: FillType}
  | {type: 'fill-color'; value: string}
  | {type: 'stroke-color'; value: string}
  | {type: 'fill-opacity'; value: number}
  | {type: 'stroke-width'; value: number}
  | {type: 'stroke-opacity'; value: number}
  | {type: 'angle'; value: number}
  | {type: 'stroke-pattern'; value: StrokePattern}
  | {type: 'stroke-cap'; value: StrokeCap}
  | {type: 'stroke-join'; value: StrokeJoin}
  | {type: 'stop-color'; index: number; value: string}
  | {type: StopProperty; index: number; value: number}
  | {type: 'remove-stop'; index: number}
  | {type: 'add-stop'}
  | {type: 'add-stroke'}
  | {type: 'remove-stroke'};

export type PathAppearanceCommand = PathAppearanceEdit | {type: 'draw-direction'};
export type PathAppearanceState = {id: string; vector: VectorShape};

const round = (value: number) => Number(value.toFixed(6));
const clamp = (value: number, low: number, high: number) => Math.max(low, Math.min(high, value));
const opacity = (value: number) => round(clamp(value / 100, 0, 1));

export function fillType(vector: VectorShape): FillType {
  if (vector.noFill) return 'none';
  if (vector.gradient) return 'gradient';
  return vector.fade ? 'fade' : 'solid';
}

export function shownStroke(vector: VectorShape) {
  return vector.stroke ?? (vector.closed ? null : defaultStroke(vector.color, false));
}

function fillWith(vector: VectorShape, type: FillType) {
  if (type === 'none') return {...vector, noFill: true, stroke: vector.stroke ?? defaultStroke(vector.color, true)};
  const {noFill, gradient, fade, ...appearance} = vector;
  if (type === 'gradient') return {...appearance, gradient: gradient ?? {
    angle: 0, stops: [{offset: 0, color: vector.color}, {offset: 1, color: '#74cbd8'}]
  }};
  return type === 'fade' ? {...appearance, fade: fade ?? {...defaultFade}} : appearance;
}

type GradientStop = VectorGradient['stops'][number];

function addStop(stops: GradientStop[]) {
  if (stops.length >= 8) return;
  let gap = 0, index = 0;
  for (let right = 1; right < stops.length; right++) {
    const width = stops[right].offset - stops[right - 1].offset;
    if (width > gap) { gap = width; index = right; }
  }
  if (!index) return;
  const first = stops[index - 1], last = stops[index];
  const start = parseColor(first.color), end = parseColor(last.color);
  stops.splice(index, 0, {offset: round((first.offset + last.offset) / 2),
    color: colorHex(start.map((value, component) => (value + end[component]) / 2)),
    opacity: round(((first.opacity ?? 1) + (last.opacity ?? 1)) / 2)});
}

type GradientEdit = Extract<PathAppearanceEdit, {index: number}>
  | {type: 'angle'; value: number} | {type: 'add-stop'};

function changeGradient(vector: VectorShape, command: GradientEdit) {
  if (!vector.closed || vector.noFill || !vector.gradient) return null;
  const gradient = {angle: vector.gradient.angle, stops: vector.gradient.stops.map(stop => ({...stop}))};
  const {stops} = gradient;
  if (command.type === 'angle') gradient.angle = round(clamp(command.value, -360, 360));
  else if (command.type === 'add-stop') {
    if (stops.length >= 8) return null;
    addStop(stops);
  } else {
    const {index} = command;
    const stop = stops[index];
    if (!stop) return null;
    const inner = index > 0 && index < stops.length - 1;
    if (command.type === 'stop-color') stop.color = command.value;
    else if (command.type === 'stop-opacity') stop.opacity = opacity(command.value);
    else if (!inner) return null;
    else if (command.type === 'remove-stop') stops.splice(index, 1);
    else {
      const left = stops[index - 1].offset, right = stops[index + 1].offset;
      const spacing = Math.min(.001, (right - left) / 3);
      const offset = clamp(command.value / 100, left + spacing, right - spacing);
      const rounded = round(offset);
      stop.offset = left < rounded && rounded < right ? rounded : offset;
    }
  }
  return validGradient(gradient) ? {...vector, gradient} : null;
}

type StrokeEdit = Extract<PathAppearanceEdit, {type: 'stroke-pattern' | 'stroke-cap' | 'stroke-join'}>
  | {type: 'stroke-width' | 'stroke-opacity'; value: number} | {type: 'stroke-color'; value: string};

function changeStroke(vector: VectorShape, command: StrokeEdit) {
  const current = shownStroke(vector);
  if (!current) return null;
  const stroke: VectorStroke = {...current};
  switch (command.type) {
    case 'stroke-color': stroke.color = command.value; break;
    case 'stroke-width': stroke.width = round(clamp(command.value, .25, 72)); break;
    case 'stroke-opacity': stroke.opacity = opacity(command.value); break;
    case 'stroke-pattern':
      if (stroke.endWidth != null || !strokePatterns.includes(command.value)) return null;
      stroke.pattern = command.value;
      if (stroke.pattern === 'dotted') stroke.cap = 'round';
      break;
    case 'stroke-cap':
      if (stroke.endWidth != null || !strokeCaps.includes(command.value)) return null;
      stroke.cap = command.value;
      break;
    case 'stroke-join':
      if (stroke.endWidth != null || !strokeJoins.includes(command.value)) return null;
      stroke.join = command.value;
      break;
  }
  return validStroke(stroke) ? {...vector, stroke} : null;
}

export function revisePathAppearance(vector: VectorShape, command: PathAppearanceEdit): VectorShape | null {
  if ('value' in command && typeof command.value === 'number' && !Number.isFinite(command.value)) return null;
  switch (command.type) {
    case 'fill-type':
      return vector.closed && fillTypes.some(([type]) => type === command.value) ? fillWith(vector, command.value) : null;
    case 'fill-color':
      return vector.closed && !vector.noFill && !vector.gradient && validPaintColor(command.value)
        ? {...vector, color: command.value} : null;
    case 'fill-opacity':
      return vector.closed && !vector.noFill ? {...vector, opacity: opacity(command.value)} : null;
    case 'angle':
    case 'stop-color':
    case 'stop-opacity':
    case 'stop-offset':
    case 'add-stop':
    case 'remove-stop':
      return changeGradient(vector, command);
    case 'add-stroke':
      return vector.closed && !vector.stroke ? {...vector, stroke: defaultStroke('#192940', true)} : null;
    case 'remove-stroke': {
      const {stroke, ...appearance} = vector;
      return vector.closed && !vector.noFill && stroke ? appearance : null;
    }
    default:
      return changeStroke(vector, command);
  }
}
