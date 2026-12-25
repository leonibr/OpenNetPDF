import {itemMatrix} from './navigation.js';
import {setGradientAxis, svg} from './scene.js';
import type {Point, Rect, SceneLayer, TextColumns} from './scene-model.js';
import {applyFrameRect} from './object-transform.js';
import type {Table, TableColumn} from './table-model.js';
import {tableColumnLayout} from './tables.js';
import {fitTextColumns, minimumTextWidth} from './text-layout.js';
import {boxPoint, resizeArtwork, resizeFrame, resizeGrips, rotateArtwork, selectionGeometry} from './transform-handles.js';
import type {VectorAnchor} from './vector-model.js';
import {moveAnchor, validPathAnchor, vectorCommands} from './vectors.js';

type Drag = {start: DOMPointReadOnly; entry: SceneLayer};
type PenDrag = {type: 'pen'; start: Point; anchor: VectorAnchor};
type GradientDrag = Drag & {type: 'gradient'; inverse: DOMMatrixReadOnly};
type NodePart = 'anchor' | 'incoming' | 'outgoing';
type NodeDrag = Drag & {type: 'node'; inverse: DOMMatrixReadOnly; points: VectorAnchor[]; index: number; part: NodePart};
type GutterDrag = Drag & {type: 'gutter'; inverse: DOMMatrixReadOnly; columns: TextColumns; movement: number};
type DividerDrag = Drag & {type: 'table-divider'; inverse: DOMMatrixReadOnly;
  left: TableColumn; right: TableColumn; weight: number; rightWeight: number; pairWeight: number; lower: number; upper: number; pointsPerWeight: number};
type FrameDrag = ReturnType<typeof startFrameDrag>;
type RotateDrag = ReturnType<typeof startRotationDrag>;
type TransformDrag = NonNullable<FrameDrag | RotateDrag>;

const round = (value: number) => Number(value.toFixed(6));
const limit = (value: number, minimum: number, maximum: number) => Math.max(minimum, Math.min(maximum, value));

export function startPenDrag(start: Point, align: (value: number) => number): PenDrag {
  return {type: 'pen', start, anchor: {x: align(start.x), y: align(start.y), incoming: null, outgoing: null}};
}

export function dragPen(drag: PenDrag, point: Point) {
  const {anchor, start} = drag;
  const dx = point.x - start.x, dy = point.y - start.y;
  anchor.outgoing = {x: round(anchor.x + dx), y: round(anchor.y + dy)};
  anchor.incoming = {x: round(anchor.x - dx), y: round(anchor.y - dy)};
}

export function startGradientDrag(entry: SceneLayer | undefined, start: DOMPointReadOnly): GradientDrag | null {
  if (!entry?.vector?.gradient || !entry.vector.closed || entry.locked) return null;
  return {type: 'gradient', entry, start, inverse: itemMatrix(entry).inverse()};
}

export function dragGradient({entry, start, inverse}: GradientDrag, point: DOMPointReadOnly, snap: boolean, height: number) {
  const vector = entry.vector;
  if (!vector?.gradient) return false;
  const from = start.matrixTransform(inverse), to = point.matrixTransform(inverse);
  const angle = Math.atan2(to.y - from.y, to.x - from.x) * 180 / Math.PI;
  vector.gradient.angle = round(snap ? Math.round(angle / 15) * 15 : angle);
  entry.commands = vectorCommands(vector, height);
  return true;
}

export function paintGradientDirection(entry: SceneLayer, outer: SVGGElement | undefined, overlay: SVGGElement,
  start: Point, point: Point, scale: number) {
  const id = outer?.querySelector('path[data-gradient]')?.getAttribute('data-gradient');
  const gradient = id && outer?.ownerDocument.getElementById(id);
  const command = entry.commands.find(command => command.op === 'gradient-fill' || command.op === 'gradient-alpha-fill');
  if (gradient instanceof SVGLinearGradientElement && command) setGradientAxis(gradient, command.values);
  const marker = svg('g', {class: 'gradient-direction'});
  marker.append(svg('line', {x1: start.x, y1: start.y, x2: point.x, y2: point.y}),
    svg('circle', {cx: start.x, cy: start.y, r: 4 / scale}),
    svg('circle', {cx: point.x, cy: point.y, r: 4 / scale}));
  overlay.append(marker);
}

export function startNodeDrag(entry: SceneLayer | undefined, points: VectorAnchor[] | null | undefined,
  index: number, part: string | undefined, start: DOMPointReadOnly): NodeDrag | null {
  if (!entry || entry.locked || !points?.[index] || (part !== 'anchor' && part !== 'incoming' && part !== 'outgoing')) return null;
  return {type: 'node', entry, points, index, part, start, inverse: itemMatrix(entry).inverse()};
}

export function dragPathNode({entry, index, part, points, inverse}: NodeDrag, point: DOMPointReadOnly,
  freeHandle: boolean, height: number, applyMask: (points: VectorAnchor[]) => boolean): boolean {
  const before = points[index];
  const anchor = {...before};
  const local = point.matrixTransform(inverse);
  if (part === 'anchor') {
    if (before.incoming) anchor.incoming = {...before.incoming};
    if (before.outgoing) anchor.outgoing = {...before.outgoing};
    moveAnchor(anchor, local.x, local.y);
  } else {
    anchor[part] = {x: round(local.x), y: round(local.y)};
    const opposite = part === 'incoming' ? 'outgoing' : 'incoming';
    if (anchor[opposite] && !freeHandle)
      anchor[opposite] = {x: round(2 * anchor.x - local.x), y: round(2 * anchor.y - local.y)};
  }
  if (!validPathAnchor(anchor)) return false;
  points[index] = anchor;
  if (entry.vector) {
    entry.commands = vectorCommands(entry.vector, height);
    return true;
  }
  if (applyMask(points)) return true;
  points[index] = before;
  return false;
}

export function startFrameDrag(entry: SceneLayer | undefined, local: Rect | null, grip: string | undefined, start: DOMPointReadOnly) {
  const directions = resizeGrips.find(([name]) => name === grip);
  if (!entry || entry.locked || !local || !directions) return null;
  const {frame, box, matrix} = selectionGeometry(entry, local);
  const [, x, y] = directions;
  const inverse = matrix.inverse();
  return {type: frame ? 'frame' as const : 'resize' as const, start, entry, origin: {...entry},
    box, inverse, localStart: start.matrixTransform(inverse), x, y, baseline: entry.textBlock?.baseline};
}

export function startRotationDrag(entry: SceneLayer | undefined, local: Rect | null, pivot: Point | null, start: DOMPointReadOnly) {
  if (!entry || entry.locked || !local) return null;
  const {box, matrix} = selectionGeometry(entry, local);
  const full = itemMatrix(entry);
  const center = pivot ? boxPoint(local, pivot.x, pivot.y).matrixTransform(full)
    : boxPoint(box, 0, 0).matrixTransform(matrix);
  return {type: 'rotate' as const, start, entry, origin: {...entry}, center, localCenter: center.matrixTransform(full.inverse()),
    startAngle: Math.atan2(start.y - center.y, start.x - center.x)};
}

export function dragTransform(drag: TransformDrag, point: DOMPointReadOnly, center: boolean, proportional: boolean,
  snap: (size: number) => number) {
  const {entry} = drag;
  if (drag.type === 'rotate') {
    Object.assign(entry, rotateArtwork(drag, point, proportional));
    return;
  }
  const modifiers = {center, proportional};
  if (drag.type === 'resize') {
    Object.assign(entry, resizeArtwork(drag, point, modifiers));
    return;
  }
  const minimum = entry.tableFrame ? 40 : minimumTextWidth(entry.textBlock?.columns);
  const fit = entry.rotation || entry.basis ? (value: number) => value : snap;
  const rect = resizeFrame(drag, point, modifiers, minimum, entry.tableFrame ? 8 : 4, fit);
  applyFrameRect(entry, rect, drag.box, drag.baseline);
}

export function startTextGutterDrag(entry: SceneLayer | undefined, movement: number, start: DOMPointReadOnly): GutterDrag | null {
  const columns = entry?.textBlock?.columns;
  if (!entry || entry.locked || !columns || !Number.isFinite(movement) || movement === 0) return null;
  return {type: 'gutter', start, entry, columns, movement, inverse: itemMatrix(entry).inverse()};
}

export function dragTextGutter({entry, inverse, start, columns, movement}: GutterDrag, point: DOMPointReadOnly) {
  const block = entry.textBlock;
  if (!block) return;
  const dx = point.matrixTransform(inverse).x - start.matrixTransform(inverse).x;
  const gutter = round(Math.max(0, columns.gutter + dx / movement));
  block.columns = fitTextColumns({...columns, gutter}, block.width);
}

export function startTableDividerDrag(entry: SceneLayer | undefined, table: Table | undefined,
  index: number, start: DOMPointReadOnly): DividerDrag | null {
  if (!entry?.tableFrame || entry.locked || !table) return null;
  const {cells, pointsPerWeight} = tableColumnLayout(table, entry.tableFrame);
  const split = cells.findIndex(cell => cell.index === index);
  if (split < 1 || !Number.isFinite(pointsPerWeight) || pointsPerWeight <= 0) return null;
  const left = cells[split - 1].column, right = cells[split].column;
  const weight = left.weight, pairWeight = weight + right.weight;
  // Preserve the allowed range of existing narrow columns.
  const minimum = Math.min(16, (pairWeight * pointsPerWeight) / 2) / pointsPerWeight;
  const lower = Math.max(.1, pairWeight - 100, Math.min(weight, minimum));
  const upper = Math.min(100, pairWeight - .1, pairWeight - Math.min(right.weight, minimum));
  return {type: 'table-divider', start, entry, inverse: itemMatrix(entry).inverse(), left, right,
    weight, rightWeight: right.weight, pairWeight, lower, upper, pointsPerWeight};
}

export function dragTableDivider(drag: DividerDrag, point: DOMPointReadOnly) {
  const {inverse, start, left, right, weight, rightWeight, pairWeight, lower, upper, pointsPerWeight} = drag;
  const offset = point.matrixTransform(inverse).x - start.matrixTransform(inverse).x;
  const next = offset === 0 ? weight : limit(round(weight + offset / pointsPerWeight), lower, upper);
  if (left.weight === next) return false;
  left.weight = next;
  right.weight = next === weight ? rightWeight : limit(round(pairWeight - next), .1, 100);
  return true;
}

type CanvasPointer = {id: number; capture: Element};

export function captureCanvasPointer(paper: Element, event: PointerEvent, moveArtwork: boolean): CanvasPointer {
  const capture = moveArtwork && event.target instanceof Element && event.target.isConnected ? event.target : paper;
  capture.setPointerCapture(event.pointerId);
  return {id: event.pointerId, capture};
}

export function canvasPointerCaptured(paper: Element, {id, capture}: CanvasPointer) {
  return paper.hasPointerCapture(id) || capture.hasPointerCapture(id);
}

export function releaseCanvasPointer(paper: Element, {id, capture}: CanvasPointer) {
  if (paper.hasPointerCapture(id)) paper.releasePointerCapture(id);
  if (capture !== paper && capture.hasPointerCapture(id)) capture.releasePointerCapture(id);
}
