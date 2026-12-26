import type {PhotoCommand} from './photo-model.js';
import type {Point, Rect} from './scene-model.js';
import type {StrokeCap, StrokeJoin, StrokePattern, VectorAnchor, VectorFade, VectorGradient, VectorShape, VectorStroke} from './vector-model.js';
import {cmd, colorHex, parseColor} from './scene.js';

const q = (value: number) => Number(value.toFixed(6));

function edges(points: readonly VectorAnchor[], closed: boolean) {
  const segments: [VectorAnchor, VectorAnchor][] = [];
  for (let index = 1; index < points.length; index++) segments.push([points[index - 1],points[index]]);
  if (closed && points.length > 1) segments.push([points[points.length - 1],points[0]]);
  return segments;
}

export function pathCommands(points: readonly VectorAnchor[], closed: boolean, height: number): PhotoCommand[] {
  if (!points.length) return [];
  const native = ({x,y}: Point) => [q(x),q(height - y)];
  const commands = [cmd('move',native(points[0]))];
  for (const [from,to] of edges(points,closed)) {
    if (from.outgoing || to.incoming)
      commands.push(cmd('curve',[...native(from.outgoing || from),...native(to.incoming || to),...native(to)]));
    else
      commands.push(cmd('line',native(to)));
  }
  if (closed) commands.push(cmd('close'));
  return commands;
}

export function pathData(commands: readonly PhotoCommand[]) {
  const svgCommands: Readonly<Record<string, string>> = {move:'M',line:'L',curve:'C',close:'Z'};
  return commands.map(command => svgCommands[command.op] + command.values.join(' ')).join(' ');
}

export function editablePath(commands: readonly PhotoCommand[], height: number): VectorShape | null {
  // Sample recordings can preserve several separately painted paths in one object.
  // Only a single closed contour can become a node-editable shape.
  let first = 0, last = commands.length;
  let opacity = 1;
  if (commands[first]?.op === 'push' && commands[last - 1]?.op === 'pop') {
    first++;
    last--;
    if (commands[first]?.op === 'alpha') opacity = commands[first++].values[0];
  }
  const paint = commands[first++];
  if (paint?.op !== 'rgb' || commands[last - 1]?.op !== 'fill') return null;
  const points = closedPathPoints(commands.slice(first, last - 1), height);
  return points ? {points, closed: true, color: colorHex(paint.values), opacity} : null;
}

export function closedPathPoints(commands: readonly PhotoCommand[], height: number) {
  return pathPoints(commands, height, true);
}

function pathPoints(commands: readonly PhotoCommand[], height: number, closed: boolean) {
  const origin = commands[0];
  const valid = (command: PhotoCommand, length: number) => Array.isArray(command?.values) && command.values.length === length
    && command.values.every(Number.isFinite);
  if (origin?.op !== 'move' || !valid(origin, 2) || (closed && commands.at(-1)?.op !== 'close')) return null;
  const point = ([x,y]: readonly number[]): VectorAnchor => ({x, y: q(height - y)});
  const points = [point(origin.values)];
  for (const command of commands.slice(1, closed ? -1 : undefined)) {
    if (command?.op === 'line' && valid(command, 2)) points.push(point(command.values));
    else if (command?.op === 'curve' && valid(command, 6)) {
      points[points.length - 1].outgoing = point(command.values);
      points.push({...point(command.values.slice(4)), incoming: point(command.values.slice(2))});
    } else return null;
  }
  const start = points[0], end = points[points.length - 1];
  if (closed && points.length > 3 && start.x === end.x && start.y === end.y) {
    points.pop();
    if (end.incoming) start.incoming = end.incoming;
  }
  return points.length >= (closed ? 3 : 2) ? points : null;
}

export function svgPath(points: readonly VectorAnchor[], closed: boolean) {
  return pathData(pathCommands(points, closed, 0).map(({op, values}) =>
    ({op, values: values.map((value, index) => index % 2 ? -value : value)})));
}

export const maxPathCoordinate = 1_000_000;

export function validPathAnchor(anchor: VectorAnchor) {
  const withinLimit = (point?: Point | null) => !point
    || (Math.abs(point.x) <= maxPathCoordinate && Math.abs(point.y) <= maxPathCoordinate);
  return withinLimit(anchor) && withinLimit(anchor.incoming) && withinLimit(anchor.outgoing);
}

export function readSvgPath(text: unknown, maxAnchors: number, closed: boolean) {
  // Tokenize only absolute, single-contour SVG path data. Relative commands and
  // arbitrary SVG markup never become part of the document preview.
  if (typeof text !== 'string' || text.length > 65536) return null;
  const tokens = text.match(/[MLCZ]|[-+]?(?:\d+\.?\d*|\.\d+)(?:e[-+]?\d+)?|[^\s,]/gi) ?? [];
  if (tokens[0] !== 'M' || (tokens.at(-1) === 'Z') !== closed) return null;
  const arities = {M: 2, L: 2, C: 6};
  const names = {M: 'move', L: 'line', C: 'curve'};
  const commands = [];
  let index = 0;
  let previous: 'L' | 'C' = 'L';
  while (index < tokens.length - (closed ? 1 : 0)) {
    const next = tokens[index];
    let code: keyof typeof arities = previous;
    if (next === 'M' || next === 'L' || next === 'C') {
      code = next;
      index++;
    }
    if ((code === 'M' && commands.length) || commands.length > maxAnchors) return null;
    const count = arities[code];
    const values = tokens.slice(index, index + count).map(Number);
    if (values.length !== count || values.some(value => !Number.isFinite(value) || Math.abs(value) > maxPathCoordinate))
      return null;
    commands.push(cmd(names[code], values.map((value, coordinate) => coordinate % 2 ? -value : value)));
    index += count;
    previous = code === 'M' ? 'L' : code;
  }
  if (closed) commands.push(cmd('close'));
  const points = pathPoints(commands, 0, closed);
  return points && points.length <= maxAnchors ? points : null;
}

export function rectangleVector({x, y, width, height}: Rect, color = '#2457d6'): VectorShape {
  const points = [{x, y}, {x: x + width, y}, {x: x + width, y: y + height}, {x, y: y + height}];
  return {points, closed: true, color};
}

export function vectorCommands(vector: VectorShape, height: number): PhotoCommand[] {
  const {points, closed, color, gradient, fade, opacity = 1, stroke, noFill} = vector;
  const path = pathCommands(points, closed, height);
  if (!closed && !stroke) return [cmd('stroke-rgb', parseColor(color)), ...path, cmd('stroke')];
  const commands = [];
  if (closed && !noFill) {
    if (fade) commands.push(...stackedFadeCommands(path, color, opacity, fade));
    else {
      const fill = gradient ? [...path, gradientCommand(path, gradient)]
        : [cmd('rgb', parseColor(color)), ...path, cmd('fill')];
      if (opacity < 1) fill.unshift(cmd('alpha', [opacity]));
      commands.push(...(gradient || opacity < 1 ? [cmd('push'), ...fill, cmd('pop')] : fill));
    }
  }
  if (stroke?.endWidth != null && !closed) {
    commands.push(...taperedStrokeCommands(points, height, {...stroke, endWidth: stroke.endWidth}));
  } else if (stroke) {
    const {width, opacity, cap, join, pattern} = stroke;
    const capIndex = strokeCaps.indexOf(cap), joinIndex = strokeJoins.indexOf(join);
    const dash = pattern === 'solid' ? [0, 0] : pattern === 'dashed' ? [q(4 * width), q(2.5 * width)]
      : [q(.25 * width), q(2.25 * width)];
    commands.push(cmd('push'), cmd('stroke-rgb', parseColor(stroke.color)),
      cmd('stroke-style', [width, opacity, capIndex, joinIndex, ...dash]), ...path, cmd('stroke'), cmd('pop'));
  }
  return commands;
}

function midpoint(a: Point, b: Point) { return {x: (a.x + b.x) / 2, y: (a.y + b.y) / 2}; }

function flattenStrokeCurve(a: Point, b: Point, c: Point, d: Point, depth: number, result: Point[]) {
  const deviation = Math.max(Math.abs(a.x - 2 * b.x + c.x), Math.abs(a.y - 2 * b.y + c.y),
    Math.abs(b.x - 2 * c.x + d.x), Math.abs(b.y - 2 * c.y + d.y));
  if (!depth || deviation <= .12) {
    result.push(d);
    return;
  }
  const ab = midpoint(a, b), bc = midpoint(b, c), cd = midpoint(c, d);
  const abc = midpoint(ab, bc), bcd = midpoint(bc, cd), split = midpoint(abc, bcd);
  flattenStrokeCurve(a, ab, abc, split, depth - 1, result);
  flattenStrokeCurve(split, bcd, cd, d, depth - 1, result);
}

function taperedStrokeCommands(anchors: readonly VectorAnchor[], height: number,
  {color, width, endWidth, opacity}: VectorStroke & {endWidth: number}) {
  if (anchors.length < 2) return [];
  const samples: Point[] = [anchors[0]];
  const depth = Math.min(7, Math.floor(Math.log2(Math.max(1, 2048 / (anchors.length - 1)))));
  for (const [a, d] of edges(anchors, false)) {
    if (a.outgoing || d.incoming) flattenStrokeCurve(a, a.outgoing ?? a, d.incoming ?? d, d, depth, samples);
    else samples.push(d);
  }
  const points = samples.filter((point, index) => !index
    || Math.hypot(point.x - samples[index - 1].x, point.y - samples[index - 1].y) > .000001);
  if (points.length < 2) return [];
  const distances = [0];
  for (let i = 1; i < points.length; i++)
    distances.push(distances[distances.length - 1] + Math.hypot(points[i].x - points[i - 1].x, points[i].y - points[i - 1].y));
  const near = [], far = [];
  for (const [index, point] of points.entries()) {
    const before = points[Math.max(0, index - 1)], after = points[Math.min(points.length - 1, index + 1)];
    let dx = after.x - before.x, dy = after.y - before.y;
    if (Math.hypot(dx, dy) < .000001) { dx = after.x - point.x; dy = after.y - point.y; }
    const half = (width + (endWidth - width) * distances[index] / distances[distances.length - 1]) / (2 * Math.hypot(dx, dy));
    near.push({x: point.x - dy * half, y: point.y + dx * half});
    far.push({x: point.x + dy * half, y: point.y - dx * half});
  }
  const fill = [cmd('rgb', parseColor(color)), ...pathCommands(near.concat(far.reverse()), true, height), cmd('fill')];
  return opacity < 1 ? [cmd('push'), cmd('alpha', [opacity]), ...fill, cmd('pop')] : fill;
}

export const maxFadeLayers = 64;
export const defaultFade: VectorFade = {angle: 90, extent: 1, layers: 24, opacity: .05, darkest: 'end'};

const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);
const within = (value: unknown, min: number, max: number): value is number =>
  typeof value === 'number' && Number.isFinite(value) && value >= min && value <= max;
const paintColor = (value: unknown) => typeof value === 'string' && /^#[0-9a-f]{6}$/i.test(value);

export function validFade(fade: unknown): fade is VectorFade {
  return object(fade) && within(fade.angle, -360, 360) && within(fade.extent, Number.MIN_VALUE, 1)
    && within(fade.layers, 2, maxFadeLayers) && Number.isInteger(fade.layers)
    && within(fade.opacity, 0, 1) && (fade.darkest === 'start' || fade.darkest === 'end');
}

function stackedFadeCommands(path: readonly PhotoCommand[], color: string, opacity: number,
  {angle, extent, layers, opacity: layerOpacity, darkest}: VectorFade) {
  if (!opacity || !layerOpacity || !path.length) return [];
  const radians = angle * Math.PI / 180;
  const dx = Math.cos(radians), dy = -Math.sin(radians);
  const points = path.flatMap(({values}) => values.flatMap((value, index) => index % 2 ? [] : [[value, values[index + 1]]]));
  const along = points.map(([x, y]) => x * dx + y * dy);
  const across = points.map(([x, y]) => y * dx - x * dy);
  const start = Math.min(...along), end = Math.max(...along);
  const low = Math.min(...across) - 1, high = Math.max(...across) + 1;
  const point = (a: number, b: number) => [q(a * dx - b * dy), q(a * dy + b * dx)];
  const commands = [cmd('push'), ...path, cmd('clip'), cmd('end'),
    cmd('rgb', parseColor(color)), cmd('alpha', [q(opacity * layerOpacity)])];
  for (let layer = 1; layer <= layers; layer++) {
    const stop = start + (end - start) * extent * layer / layers;
    const from = darkest === 'start' ? start - 1 : stop;
    const to = darkest === 'start' ? stop : end + 1;
    commands.push(cmd('move', point(from, low)), cmd('line', point(to, low)),
      cmd('line', point(to, high)), cmd('line', point(from, high)), cmd('close'), cmd('fill'));
  }
  commands.push(cmd('pop'));
  return commands;
}

export const strokeCaps = ['butt', 'round', 'square'] as const satisfies readonly StrokeCap[];
export const strokeJoins = ['miter', 'round', 'bevel'] as const satisfies readonly StrokeJoin[];
export const strokePatterns = ['solid', 'dashed', 'dotted'] as const satisfies readonly StrokePattern[];

export function defaultStroke(color: string, closed: boolean): VectorStroke {
  return {color, width: closed ? 2 : 1, opacity: 1, cap: 'butt', join: 'miter', pattern: 'solid'};
}

export function validStroke(stroke: unknown): stroke is VectorStroke {
  return object(stroke) && paintColor(stroke.color) && within(stroke.width, .25, 72)
    && within(stroke.opacity, 0, 1) && (stroke.endWidth == null || within(stroke.endWidth, 0, 72))
    && strokeCaps.some(value => value === stroke.cap) && strokeJoins.some(value => value === stroke.join)
    && strokePatterns.some(value => value === stroke.pattern);
}

export function validGradient(gradient: unknown): gradient is VectorGradient {
  if (!object(gradient)) return false;
  const {angle, stops} = gradient;
  if (!within(angle, -360, 360) || !Array.isArray(stops) || stops.length < 2 || stops.length > 8
    || stops[0]?.offset !== 0 || stops.at(-1)?.offset !== 1) return false;
  let offset = -1;
  for (const value of stops as unknown[]) {
    if (!object(value) || !within(value.offset, 0, 1) || value.offset <= offset
      || !paintColor(value.color) || (value.opacity !== undefined && !within(value.opacity, 0, 1))) return false;
    offset = value.offset;
  }
  return true;
}

function gradientCommand(path: readonly PhotoCommand[], gradient: VectorGradient) {
  const positions = path.flatMap(({values}) =>
    values.flatMap((value, index) => index % 2 ? [] : [[value, values[index + 1]]]));
  const xs = positions.map(([x]) => x), ys = positions.map(([,y]) => y);
  const bounds = [Math.min(...xs) - 1, Math.min(...ys) - 1, Math.max(...xs) + 1, Math.max(...ys) + 1];
  const angle = gradient.angle * Math.PI / 180;
  const dx = Math.cos(angle), dy = -Math.sin(angle);
  const projections = positions.map(([x,y]) => x * dx + y * dy);
  const midX = (bounds[0] + bounds[2]) / 2, midY = (bounds[1] + bounds[3]) / 2;
  const middle = midX * dx + midY * dy;
  const start = Math.min(...projections) - middle;
  const end = Math.max(Math.min(...projections) + 1, ...projections) - middle;
  const axis = [midX + dx * start, midY + dy * start, midX + dx * end, midY + dy * end].map(q);
  const transparent = gradient.stops.some(stop => (stop.opacity ?? 1) < 1);
  const stops = gradient.stops.flatMap(({offset, color, opacity = 1}) =>
    transparent ? [offset, ...parseColor(color), opacity] : [offset, ...parseColor(color)]);
  return cmd(transparent ? 'gradient-alpha-fill' : 'gradient-fill', [...bounds, ...axis, ...stops]);
}

export function moveAnchor(anchor: VectorAnchor, x: number, y: number) {
  const dx = x - anchor.x, dy = y - anchor.y;
  anchor.x = q(x); anchor.y = q(y);
  for (const key of ['incoming','outgoing'] as const) {
    if (anchor[key]) {
      anchor[key].x = q(anchor[key].x + dx);
      anchor[key].y = q(anchor[key].y + dy);
    }
  }
}

export function makeSmooth(vector: Pick<VectorShape, 'points' | 'closed'>, index: number) {
  const points = vector.points, anchor = points[index];
  const before = points[index - 1] || (vector.closed ? points[points.length - 1] : anchor);
  const after = points[index + 1] || (vector.closed ? points[0] : anchor);
  const dx = (after.x - before.x) / 6, dy = (after.y - before.y) / 6;
  anchor.incoming = {x:q(anchor.x - dx),y:q(anchor.y - dy)};
  anchor.outgoing = {x:q(anchor.x + dx),y:q(anchor.y + dy)};
}

export function transformPoints(points: readonly VectorAnchor[], matrix: DOMMatrixReadOnly) {
  const transform = (pos: Point) => {
    const value = new DOMPoint(pos.x,pos.y).matrixTransform(matrix);
    return {x:q(value.x),y:q(value.y)};
  };
  return points.map(anchor => ({
    ...transform(anchor),
    incoming:anchor.incoming ? transform(anchor.incoming) : null,
    outgoing:anchor.outgoing ? transform(anchor.outgoing) : null
  }));
}
