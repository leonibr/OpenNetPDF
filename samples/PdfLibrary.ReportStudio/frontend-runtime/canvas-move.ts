import {alignDrag, unionBounds, type SnapGuide} from './alignment.js';
import {withinPageView} from './facing-pages.js';
import {movableLayer} from './layer-order.js';
import {nearestColumnEdge, pageView, safeArea} from './page-layout.js';
import {captionedItems, captionPhotos, renewCaptionItemIds} from './photo-captions.js';
import {svg, transform} from './scene.js';
import type {Point, Rect, SceneLayer, ScenePage} from './scene-model.js';

export type MoveOrigin = Point & {entry: SceneLayer};
type MoveStart = {start: Point; box: Rect; entries: MoveOrigin[]};
type DropPage = {index: number; entry: ScenePage; model: {root: SVGSVGElement}};
type Drop = {index: number; owner: ScenePage; view: Rect; dx: number; dy: number; guides: ReturnType<typeof alignDrag> | null};
type Snap = {tolerance: number; grid: (value: number) => number; guides: readonly SnapGuide[]};
type MoveGhost = {source: SVGGElement; copy: SVGGElement; entry: SceneLayer; x: number; y: number};
type MovePreview = {clip: SVGSVGElement; artwork: MoveGhost[]; guides: SVGGElement};
type SelectionBounds = (entry: SceneLayer) => Rect | null;
type ArtworkDrag = MoveStart & {
  type: 'move';
  references: Rect[];
  explicitGuides: readonly SnapGuide[];
  transferPreview?: MovePreview;
  visitedFacingPage?: true;
};

const round = (value: number) => Number(value.toFixed(6));

export function moveOrigins(items: readonly SceneLayer[]): MoveOrigin[] {
  return items.filter(entry => !entry.locked && !entry.captionAnchor)
    .map(entry => ({entry, x: entry.x, y: entry.y}));
}

export function moveArtwork(origins: readonly MoveOrigin[], dx: number, dy: number, paint?: (entry: SceneLayer) => void) {
  for (const {entry, x, y} of origins) {
    entry.x = round(x + dx);
    entry.y = round(y + dy);
    paint?.(entry);
  }
}

export function nudgeDirection(x: number, y: number, edit: DOMMatrixReadOnly, page: DOMMatrixReadOnly) {
  return new DOMPoint(x, y, 0, 0).matrixTransform(edit.inverse().multiply(page));
}

export function facingDropAt(event: Pick<PointerEvent, 'clientX' | 'clientY'>, current: MoveStart,
  facing: DropPage, showGuides: boolean, snapFor?: (owner: ScenePage, view: Rect) => Snap): Drop | null {
  if (current.entries.some(({entry}) => !movableLayer(entry))) return null;
  const owner = facing.entry, view = pageView(owner, showGuides);
  const screen = facing.model.root.getScreenCTM();
  if (!screen) return null;
  const point = new DOMPoint(event.clientX, event.clientY).matrixTransform(screen.inverse());
  if (!withinPageView(point, view)) return null;

  const dx = point.x - current.start.x, dy = point.y - current.start.y;
  const snap = snapFor?.(owner, view);
  const references = [{x: 0, y: 0, width: owner.width, height: owner.height}, safeArea(owner)];
  const guides = snap ? alignDrag(current.box, references, dx, dy, snap.tolerance, snap.grid, snap.guides) : null;
  return {index: facing.index, owner, view, dx: guides?.x.delta ?? dx, dy: guides?.y.delta ?? dy, guides};
}

export function mountFacingMove(origins: readonly MoveOrigin[], items: SceneLayer[], drop: Drop,
  nodes: ReadonlyMap<string, {outer: SVGGElement}>, destination: SVGSVGElement): MovePreview {
  const {x, y, width, height} = drop.view;
  const clip = svg('svg', {x, y, width, height, viewBox: [x, y, width, height].join(' '), overflow: 'hidden',
    class: 'facing-transfer-ghost', 'aria-hidden': 'true'});
  const originals = new Map(origins.map(record => [record.entry, record]));
  const photos = captionPhotos(items);
  const artwork: MoveGhost[] = [];
  for (const entry of captionedItems(items, [...originals.keys()])) {
    const source = nodes.get(entry.id)?.outer;
    if (!source) continue;
    const copy = source.cloneNode(true) as SVGGElement;
    copy.removeAttribute('data-item');
    source.style.visibility = 'hidden';
    const original = originals.get(entry);
    const photo = photos.get(entry), photoStart = photo ? originals.get(photo) : undefined;
    const x = original?.x ?? (photo && photoStart ? entry.x - (photo.x - photoStart.x) : entry.x);
    const y = original?.y ?? (photo && photoStart ? entry.y - (photo.y - photoStart.y) : entry.y);
    artwork.push({entry, source, copy, x, y});
  }
  const guides = svg('g');
  clip.append(...artwork.map(({copy}) => copy), guides);
  destination.append(clip);
  return {clip, artwork, guides};
}

export function paintFacingMove({artwork, guides}: MovePreview, drop: Drop) {
  for (const {entry, copy, x, y} of artwork)
    copy.setAttribute('transform', transform({...entry, x: x + drop.dx, y: y + drop.dy}));
  guides.replaceChildren();
  if (drop.guides?.x.guide != null)
    guides.append(svg('line', {x1: drop.guides.x.guide, x2: drop.guides.x.guide, y1: 0, y2: drop.owner.height, class: 'smart-guide'}));
  if (drop.guides?.y.guide != null)
    guides.append(svg('line', {x1: 0, x2: drop.owner.width, y1: drop.guides.y.guide, y2: drop.guides.y.guide, class: 'smart-guide'}));
}

export function removeFacingMove({clip, artwork}: MovePreview) {
  clip.remove();
  for (const {source} of artwork) source.style.removeProperty('visibility');
}

export function transferArtwork(origin: ScenePage, destination: ScenePage, origins: readonly MoveOrigin[],
  dx: number, dy: number) {
  const originals = new Map(origins.map(record => [record.entry, record]));
  const moving = captionedItems(origin.items, [...originals.keys()]);
  for (const entry of moving) {
    const {x, y} = originals.get(entry) ?? entry;
    if (origin.height !== destination.height) entry.sourceHeight ??= origin.height;
    entry.x = round(x + dx);
    entry.y = round(y + dy);
  }
  const moved = new Set(moving);
  origin.items = origin.items.filter(entry => !moved.has(entry));
  const destinationIds = new Set(destination.items.map(entry => entry.id));
  if (moving.some(entry => destinationIds.has(entry.id))) renewCaptionItemIds(moving, () => crypto.randomUUID());
  destination.items.push(...moving);
  return moving;
}

export function creationBounds(start: Point, at: Point, align: (value: number) => number,
  columnEdges: readonly number[], edgeTolerance: number): Rect {
  const left = Math.min(start.x, at.x), right = Math.max(start.x, at.x);
  const nearLeft = edgeTolerance ? nearestColumnEdge(left, columnEdges, edgeTolerance) : null;
  const nearRight = edgeTolerance ? nearestColumnEdge(right, columnEdges, edgeTolerance) : null;
  const x = nearLeft ?? align(left);
  const width = nearLeft === null && nearRight === null ? align(right - left) : round((nearRight ?? align(right)) - x);
  return {x, y: align(Math.min(start.y, at.y)), width: Math.max(2, width), height: Math.max(2, align(Math.abs(at.y - start.y)))};
}

export function startArtworkDrag(start: Point, items: SceneLayer[], selection: ReadonlySet<string>,
  bounds: SelectionBounds, page: ScenePage | null, explicitGuides: readonly SnapGuide[]): ArtworkDrag | null {
  const entries = moveOrigins(items.filter(entry => selection.has(entry.id)));
  if (!entries.length) return null;
  const boxes = entries.map(({entry}) => bounds(entry)).filter(box => box !== null);
  if (!boxes.length) return null;
  const moving = new Set(captionedItems(items, entries.map(({entry}) => entry)));
  const references = items.filter(entry => !entry.hidden && !selection.has(entry.id) && !moving.has(entry) && entry.kind !== 'paper')
    .map(bounds).filter(box => box !== null);
  if (page) references.push({x: 0, y: 0, width: page.width, height: page.height}, safeArea(page));
  return {type: 'move', start, entries, box: unionBounds(boxes), references, explicitGuides};
}

export function previewArtworkDrag(current: ArtworkDrag, at: Point, nodes: ReadonlyMap<string, {outer: SVGGElement}>,
  snapping?: {tolerance: number; grid: (value: number) => number}) {
  const dx = at.x - current.start.x, dy = at.y - current.start.y;
  const guides = snapping ? alignDrag(current.box, current.references, dx, dy, snapping.tolerance, snapping.grid,
    current.explicitGuides) : null;
  moveArtwork(current.entries, guides?.x.delta ?? dx, guides?.y.delta ?? dy,
    entry => nodes.get(entry.id)?.outer.setAttribute('transform', transform(entry)));
  return guides;
}

export function previewArtworkTransfer(current: ArtworkDrag, items: SceneLayer[], drop: Drop,
  drawing: {nodes: ReadonlyMap<string, {outer: SVGGElement}>; overlay: SVGGElement},
  destination: SVGSVGElement, mount: HTMLElement, beforeMount: () => void, afterMount: () => void) {
  if (!current.transferPreview) {
    beforeMount();
    current.transferPreview = mountFacingMove(current.entries, items, drop, drawing.nodes, destination);
    current.visitedFacingPage = true;
    mount.classList.add('incoming-artwork');
    afterMount();
  }
  paintFacingMove(current.transferPreview, drop);
  drawing.overlay.replaceChildren();
}

export function clearArtworkTransfer(current: ArtworkDrag, mount: HTMLElement) {
  if (!current.transferPreview) return false;
  removeFacingMove(current.transferPreview);
  delete current.transferPreview;
  mount.classList.remove('incoming-artwork');
  return true;
}

export function finishArtworkDrag(current: ArtworkDrag, drop: Drop | null, at: () => Point | null, page: ScenePage,
  showGuides: boolean, mount: HTMLElement) {
  const wasOnFacingPage = clearArtworkTransfer(current, mount);
  if (drop) {
    const moved = transferArtwork(page, drop.owner, current.entries, drop.dx, drop.dy);
    return {type: 'transfer', pageIndex: drop.index, selection: new Set(moved.map(entry => entry.id))} as const;
  }
  if (!current.visitedFacingPage) return {type: 'move'} as const;
  const point = at();
  if (!point || !withinPageView(point, pageView(page, showGuides))) return {type: 'restore'} as const;
  if (wasOnFacingPage) moveArtwork(current.entries, point.x - current.start.x, point.y - current.start.y);
  return {type: 'move'} as const;
}

export function marqueeBounds(start: Point, at: Point): Rect {
  return {x: Math.min(start.x, at.x), y: Math.min(start.y, at.y),
    width: Math.abs(at.x - start.x), height: Math.abs(at.y - start.y)};
}

export function marqueeSelection(items: readonly SceneLayer[], area: Rect, bounds: SelectionBounds) {
  const result = new Set<string>();
  for (const entry of items) {
    if (entry.hidden || entry.locked) continue;
    const box = bounds(entry);
    if (box && box.x >= area.x && box.y >= area.y && box.x + box.width <= area.x + area.width
      && box.y + box.height <= area.y + area.height) result.add(entry.id);
  }
  return result;
}
