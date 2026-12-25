import {layerHidden} from './layer-visibility.js';
import {nativeMetrics} from './fonts.js';
import {itemMatrix} from './navigation.js';
import {masterGeometry} from './page-layout.js';
import type {Tables} from './layer-visibility.js';
import type {SceneLayer, ScenePage, TextBlock, TextWrap} from './scene-model.js';

type Vertex = [number, number];
type Contour = Vertex[];
type Bounds = {left: number; top: number; right: number; bottom: number};
type Obstacle = {entry: SceneLayer; shape: Contour[]; gap: number};
type WrapPolygon = {points: Contour; bounds: Bounds; gap: number};
export type WrapBand = (top: number, bottom: number) => {left: number; width: number; blocked: boolean};
type WrapFrame = Pick<TextBlock, 'x' | 'width' | 'baseline' | 'font' | 'size' | 'height'>;
export type WrapFor = (column: WrapFrame) => WrapBand | null;
type FrameContext = {owner: ScenePage; matrix: DOMMatrix; wrap?: WrapFor};
type WrapReport = {pages: ScenePage[]; masters: ScenePage[]; graphics?: ScenePage[]; tables?: Tables};

export function validTextWrap(wrap: unknown): wrap is TextWrap {
  if (!wrap || typeof wrap !== 'object') return false;
  const {mode, gap} = wrap as Partial<Record<keyof TextWrap, unknown>>;
  return (mode === 'bounds' || mode === 'contour')
    && typeof gap === 'number' && Number.isFinite(gap) && gap >= 0 && gap <= 72;
}

export const canWrapText = (item: SceneLayer) => item.kind === 'image' || Boolean(item.vector?.closed);

// Convert the native paint path to local top-down points. Photo clipping paths
// describe the visible frame; the underlying JPEG can extend beyond that frame.
export function paintContours(item: SceneLayer, height: number) {
  let transform = new DOMMatrix();
  let path: Contour = [], contours: Contour[] = [], current: Vertex | null = null;
  let clip: Contour[] = [];
  const painted: Contour[] = [];
  const stack: {transform: DOMMatrix; clip: Contour[]}[] = [];
  const point = (x: number, y: number): Vertex => {
    const mapped = new DOMPoint(x, y).matrixTransform(transform);
    return [mapped.x, height - mapped.y];
  };
  const flush = () => {
    if (path.length >= 3) contours.push(path);
    path = [];
    current = null;
  };
  for (const {op, values} of item.commands) {
    if (op === 'push') stack.push({transform, clip});
    else if (op === 'pop') {
      ({transform, clip} = stack.pop() ?? {transform: new DOMMatrix(), clip: []});
    } else if (op === 'matrix') transform = transform.multiply(new DOMMatrix(values));
    else if (op === 'move') {
      flush();
      current = point(values[0], values[1]);
      path.push(current);
    } else if (op === 'line') {
      current = point(values[0], values[1]);
      path.push(current);
    } else if (op === 'curve' && current) {
      const a = current, b = point(values[0], values[1]), c = point(values[2], values[3]), d = point(values[4], values[5]);
      const segments = Math.min(96, Math.max(8, Math.ceil((distance(a, b) + distance(b, c) + distance(c, d)) / 3)));
      for (let i = 1; i <= segments; i++) {
        const t = i / segments, s = 1 - t;
        const coord = (axis: 0 | 1) =>
          s ** 3 * a[axis] + 3 * s * s * t * b[axis] + 3 * s * t * t * c[axis] + t ** 3 * d[axis];
        path.push([coord(0), coord(1)]);
      }
      current = d;
    } else if (op === 'clip' || op === 'fill' || op === 'gradient-fill' || op === 'gradient-alpha-fill' || op === 'end') {
      flush();
      if (op === 'clip') clip = contours;
      else if (op !== 'end') painted.push(...contours);
      contours = [];
    } else if (op === 'image') {
      const [x, y, w, h] = values;
      // A contained image may leave space inside the mask. Retain the authored
      // mask as its wrap boundary, even when part of it is unpainted.
      painted.push(...(clip.length ? clip : [[point(x, y), point(x + w, y), point(x + w, y + h), point(x, y + h)]]));
    }
  }
  return painted;
}

const distance = (a: Vertex, b: Vertex) => Math.hypot(b[0] - a[0], b[1] - a[1]);

function bounds(points: Contour) {
  let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
  for (const [x, y] of points) {
    left = Math.min(left, x);
    top = Math.min(top, y);
    right = Math.max(right, x);
    bottom = Math.max(bottom, y);
  }
  return {left, top, right, bottom};
}

function project(points: Contour, matrix: DOMMatrix): Contour {
  return points.map(([x, y]) => {
    const mapped = new DOMPoint(x, y).matrixTransform(matrix);
    return [mapped.x, mapped.y];
  });
}

function rectangle({left, top, right, bottom}: Bounds): Contour {
  return [[left, top], [right, top], [right, bottom], [left, bottom]];
}

export function textWrapContexts(scene: WrapReport, resizedFrame: {entry: SceneLayer; height: number} | null = null) {
  const frames = new Map<SceneLayer, FrameContext>(), obstacles = new Map<ScenePage, Obstacle[]>();
  const definitions = scene.graphics ?? [];
  const hidden = (entry: SceneLayer) => layerHidden(entry, scene.tables);
  function visit(items: SceneLayer[], owner: ScenePage, basis: DOMMatrix, height: number,
    sourcesOnly: boolean, ancestry: ScenePage[] = []) {
    for (const entry of items) {
      if (hidden(entry)) continue;
      const matrix = basis.multiply(itemMatrix(entry));
      const sourceHeight = entry.sourceHeight ?? height;
      if (entry.textBlock && !entry.captionAnchor && !sourcesOnly) frames.set(entry, {owner, matrix});
      if (entry.textWrap && canWrapText(entry)) {
        const painted = paintContours(entry, sourceHeight).map(points => project(points, matrix));
        if (painted.length) {
          const shape = entry.textWrap.mode === 'bounds' ? [rectangle(bounds(painted.flat()))] : painted;
          const obstacle = {entry, shape, gap: entry.textWrap.gap};
          const list = obstacles.get(owner);
          if (list) list.push(obstacle);
          else obstacles.set(owner, [obstacle]);
        }
      }
      if (entry.children?.length) visit(entry.children, owner, matrix, sourceHeight, sourcesOnly, ancestry);
      if (entry.graphicId) {
        const graphic = definitions.find(model => model.id === entry.graphicId);
        if (graphic && !ancestry.includes(graphic)) visit(graphic.items, owner, matrix, graphic.height, true, [...ancestry, graphic]);
      }
    }
  }
  if (![...scene.pages, ...scene.masters, ...definitions].some(owner => hasWrap(owner.items, hidden))) return frames;
  for (const owner of [...scene.pages, ...scene.masters, ...definitions]) {
    const master = scene.masters.find(candidate => candidate.id === owner.masterId);
    if (master) {
      const {x, y, scale} = masterGeometry(owner, master);
      visit(master.items, owner, new DOMMatrix().translate(x, y).scale(scale), master.height, true);
    }
    visit(owner.items, owner, new DOMMatrix(), owner.height, false);
  }
  for (const [entry, frame] of frames) {
    const text = entry.textBlock;
    if (!text) continue;
    const local = frame.matrix.inverse();
    const specs = (obstacles.get(frame.owner) ?? []).filter(obstacle => obstacle.entry !== entry)
      .flatMap(obstacle => obstacle.shape.map(polygon => {
        const points = project(polygon, local);
        return {points, bounds: bounds(points), gap: obstacle.gap};
      }));
    const block = resizedFrame?.entry === entry ? {...text, height: resizedFrame.height} : text;
    if (specs.length && wrapSlots(block, specs))
      frame.wrap = column => wrapSlots(column, specs);
  }
  return frames;
}

function hasWrap(items: SceneLayer[], hidden: (entry: SceneLayer) => boolean): boolean {
  return items.some(entry => !hidden(entry) && (entry.textWrap || (entry.children && hasWrap(entry.children, hidden))));
}

// Clip each occupied polygon to the vertical band used by the line, project
// that band onto x, then pick the widest available interval in the text frame.
function wrapSlots(block: WrapFrame, obstacles: WrapPolygon[]): WrapBand | null {
  const {x, width} = block;
  const right = x + width;
  const top = block.baseline - nativeMetrics(block.font).ascent * block.size / 1000;
  const bottom = block.height == null ? Infinity : top + block.height;
  const relevant = obstacles.filter(({bounds: box, gap}) =>
    box.right + gap > x && box.left - gap < right && box.bottom + gap > top && box.top - gap < bottom);
  if (!relevant.length) return null;
  return (top, bottom) => {
    const blocked: Vertex[] = [];
    for (const {points, bounds: box, gap} of relevant) {
      const start = top - gap, end = bottom + gap;
      if (box.bottom < start || box.top > end) continue;
      let left = Infinity, edge = -Infinity;
      const take = (value: number) => {left = Math.min(left, value); edge = Math.max(edge, value);};
      for (const [index, [ax, ay]] of points.entries()) {
        const [bx, by] = points[(index + 1) % points.length];
        if (ay >= start && ay <= end) take(ax);
        if (ay === by) continue;
        for (const y of [start, end])
          if (y > Math.min(ay, by) && y < Math.max(ay, by)) take(ax + (bx - ax) * (y - ay) / (by - ay));
      }
      if (edge + gap > x && left - gap < right) blocked.push([Math.max(x, left - gap), Math.min(right, edge + gap)]);
    }
    if (!blocked.length) return {left: x, width, blocked: false};
    blocked.sort((a, b) => a[0] - b[0]);
    let left = x, widest = {left: x, width: 0, blocked: true};
    for (const [a, b] of [...blocked, [right, right] as const]) {
      if (a - left > widest.width) widest = {left, width: a - left, blocked: true};
      left = Math.max(left, b);
    }
    return widest;
  };
}
