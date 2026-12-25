import type {alignDrag, SnapGuide} from './alignment.js';
import {captureCanvasPointer, dragGradient, dragPathNode, dragPen, dragTableDivider, dragTextGutter,
  dragTransform, paintGradientDirection, releaseCanvasPointer, startFrameDrag, startGradientDrag, startNodeDrag,
  startPenDrag, startRotationDrag, startTableDividerDrag, startTextGutterDrag} from './canvas-geometry.js';
import {clearArtworkTransfer, creationBounds, facingDropAt, finishArtworkDrag, marqueeBounds, marqueeSelection,
  previewArtworkDrag, previewArtworkTransfer, startArtworkDrag} from './canvas-move.js';
import {planCanvasReflow, type canvasReflow} from './canvas-reflow.js';
import {advanceChartRange, chartRangeHighlight, paintChartRange, startChartRange} from './chart-range.js';
import {applyCrop} from './crop.js';
import {walkItems} from './graphics.js';
import {specimenBays} from './leaf-specimen.js';
import {validLink} from './navigation.js';
import {nearestColumnEdge, pageView} from './page-layout.js';
import type {PhotoCommand, PhotoCrop} from './photo-model.js';
import type {snapshotProject} from './project-state.js';
import {newReserveStudy} from './reserve-study.js';
import {newItem, svg, transform, type renderPage} from './scene.js';
import type {SceneLayer, ScenePage, Rect, Point} from './scene-model.js';
import type {Table} from './table-model.js';
import type {VectorAnchor} from './vector-model.js';
import {rectangleVector, vectorCommands} from './vectors.js';

type Snapshot = ReturnType<typeof snapshotProject>;
type Reflow = ReturnType<typeof canvasReflow>;
type Guides = ReturnType<typeof alignDrag> | null;
type Drawing = Pick<ReturnType<typeof renderPage>, 'nodes' | 'overlay' | 'itemSurfaces'>;
type Creation = {type: 'shape' | 'text' | 'link'; start: Point; columnEdges: number[]; rect?: Rect};
type Marquee = {type: 'marquee'; start: Point; rect?: Rect};
type Move = NonNullable<ReturnType<typeof startArtworkDrag>>;
type Tracked = NonNullable<
  ReturnType<typeof startGradientDrag | typeof startFrameDrag | typeof startRotationDrag |
    typeof startTableDividerDrag | typeof startTextGutterDrag> |
  (ReturnType<typeof startNodeDrag> & {nodeChanged?: boolean}) | Move | Creation>;
type Untracked = NonNullable<ReturnType<typeof startPenDrag | typeof startChartRange>> | Marquee;
type PointerState = {pointer: ReturnType<typeof captureCanvasPointer>; reflow: ReturnType<typeof planCanvasReflow>; changed?: boolean};
type CanvasDrag = PointerState & (Tracked & {before: Snapshot} | Untracked);
type Pointer = Pick<PointerEvent, 'pointerId' | 'clientX' | 'clientY' | 'altKey' | 'shiftKey'>;
type FacingPage = Parameters<typeof facingDropAt>[2];
type Options = {
  layoutGuides: boolean;
  scale: number;
  facing: FacingPage | null;
  facingPaper: HTMLElement;
  snapToGrid: ((value: number) => number) | null;
  snapReferences: ((page: ScenePage, view: Rect) => readonly SnapGuide[]) | null;
};
type AdvanceOptions = Options & {
  drawing: Drawing;
  reflow: Reflow;
  align: (value: number) => number;
  editingScale: () => number;
  layerHeight: (entry: SceneLayer) => number;
  layers: () => SceneLayer[];
  revisedMask: (entry: SceneLayer, points: VectorAnchor[], image: PhotoCommand) => PhotoCrop | null;
  drawSelection: (guides?: Guides) => void;
  updateFlowOverlay: () => void;
};

type StartOptions = {
  paper: Element;
  tool: string;
  align: (value: number) => number;
  editingScale: () => number;
  page: () => ScenePage;
  scoped: boolean;
  inDefinition: boolean;
  graphics: readonly ScenePage[];
  tables: Readonly<Record<string, Table>>;
  layoutGuides: boolean;
  snapReferences: (owner: ScenePage, view: Rect) => readonly SnapGuide[];
  columnEdges: (owner: ScenePage) => number[];
  layers: () => SceneLayer[];
  layerBounds: () => (entry: SceneLayer) => Rect | null;
  localBounds: (id: string) => Rect | null;
  layer: (id: string) => SceneLayer | undefined;
  selectedItems: () => SceneLayer[];
  selection: () => ReadonlySet<string>;
  choose: (id: string | undefined, extend: boolean) => void;
  linkExistingFrame: (entry: SceneLayer | undefined, owner: ScenePage) => boolean;
  snapshot: () => Snapshot;
  penPoints: VectorAnchor[];
  finishPen: (closed: boolean) => void;
  inspectorPivot: Point | null;
  editableMaskPoints: (entry: SceneLayer) => VectorAnchor[] | null;
  addObject: (entry: SceneLayer) => void;
  useSelectTool: () => void;
  feedback: (message: string) => void;
};

export function canvasHit(event: Pick<Event, 'target'>) {
  return event.target instanceof Element ? event.target.closest('[data-item]')?.getAttribute('data-item') ?? undefined : undefined;
}

export function canvasPoint(event: Pick<PointerEvent, 'clientX' | 'clientY'>, editRoot: SVGGraphicsElement) {
  const screen = editRoot.getScreenCTM();
  return screen ? new DOMPoint(event.clientX, event.clientY).matrixTransform(screen.inverse()) : null;
}

function placeSample(tool: 'reserve' | 'specimen', at: Point, state: StartOptions) {
  if (state.inDefinition) {
    state.useSelectTool();
    return;
  }
  const x = state.align(at.x), y = state.align(at.y);
  if (tool === 'reserve') {
    state.addObject({...newItem('chart', 'Battery lease scenarios', []),
      reserveStudy: newReserveStudy(), x: x - 28, y: y - 263});
    return;
  }
  let count = 0;
  for (const entry of walkItems(state.page().items)) if (entry.leafSpecimen) count++;
  const bay = count % specimenBays.length;
  state.addObject({...newItem('specimen', specimenBays[bay].name + ' specimen', []),
    leafSpecimen: {bay, lengthCm: 8, scorches: 0, origin: {x, y}}});
}

export function beginCanvasGesture(event: PointerEvent, hit: string | undefined, at: DOMPointReadOnly, state: StartOptions): CanvasDrag | null {
  const {tool} = state;
  if (tool === 'reserve' || tool === 'specimen') {
    placeSample(tool, at, state);
    return null;
  }
  if (state.linkExistingFrame(hit ? state.layer(hit) : undefined, state.page())) return null;

  const capture = (move: boolean) => captureCanvasPointer(state.paper, event, move);
  function withSnapshot(gesture: Tracked | null): CanvasDrag | null {
    if (!gesture) return null;
    const before = state.snapshot();
    const reflow = planCanvasReflow(gesture, state.layers(), state.graphics);
    return {...gesture, before, reflow, pointer: capture(gesture.type === 'move')};
  }
  function withoutSnapshot(gesture: Untracked | null): CanvasDrag | null {
    return gesture ? {...gesture, reflow: null, pointer: capture(false)} : null;
  }

  const target = event.target;
  const data = target instanceof SVGElement || target instanceof HTMLElement ? target.dataset : {};
  if (tool === 'chart-range') {
    const [entry] = state.selectedItems();
    if (!entry || entry.locked || entry.chart?.style !== 'line') {
      state.useSelectTool();
      return null;
    }
    return withoutSnapshot(startChartRange(entry, entry.chart, state.tables, at));
  }
  if (tool === 'pen') {
    const {penPoints} = state;
    if (penPoints.length >= 3 && Math.hypot(penPoints[0].x - at.x, penPoints[0].y - at.y) < 9 / state.editingScale()) {
      state.finishPen(true);
      return null;
    }
    if (penPoints.length >= 128) {
      state.feedback('Finish this path before adding more points.');
      return null;
    }
    return withoutSnapshot(startPenDrag(at, state.align));
  }
  if (tool === 'gradient') {
    const gesture = startGradientDrag(state.selectedItems()[0], at);
    if (!gesture) state.useSelectTool();
    return withSnapshot(gesture);
  }
  if (tool === 'nodes' && data.node !== undefined) {
    const entry = state.selectedItems().find(candidate => candidate.id === data.nodeOwner);
    const points = entry && (entry.vector?.points ?? state.editableMaskPoints(entry));
    return withSnapshot(startNodeDrag(entry, points, Number(data.node), data.part, at));
  }
  if (tool === 'text' || tool === 'shape' || tool === 'link')
    return withSnapshot({type: tool, start: at, columnEdges: state.scoped ? [] : state.columnEdges(state.page())});
  if (data.rotate) return withSnapshot(startRotationDrag(state.layer(data.rotate), state.localBounds(data.rotate), state.inspectorPivot, at));
  if (data.resize) return withSnapshot(startFrameDrag(state.layer(data.resize), state.localBounds(data.resize), data.grip, at));
  if (event.altKey) return withoutSnapshot({type: 'marquee', start: at});
  if (data.tableDivider !== undefined) {
    const [entry] = state.selectedItems();
    const tableId = entry?.tableFrame?.tableId;
    return withSnapshot(startTableDividerDrag(entry, tableId ? state.tables[tableId] : undefined, Number(data.tableDivider), at));
  }
  if (data.gutter) return withSnapshot(startTextGutterDrag(state.selectedItems()[0], Number(data.gutter), at));

  if (event.shiftKey || !hit || !state.selection().has(hit)) state.choose(hit, event.shiftKey);
  if (event.shiftKey) return null;
  if (!hit) return withoutSnapshot({type: 'marquee', start: at});
  const owner = state.scoped ? null : state.page();
  const guides = state.layoutGuides && owner ? state.snapReferences(owner, pageView(owner, true)) : [];
  return withSnapshot(startArtworkDrag(at, state.layers(), state.selection(), state.layerBounds(), owner, guides));
}

export function cancelCanvasGesture(current: CanvasDrag, paper: Element, facingPaper: HTMLElement, reflow: Reflow,
  penPoints: VectorAnchor[], restore: (before: Snapshot) => void) {
  reflow.cancel();
  if (current.type === 'move') clearArtworkTransfer(current, facingPaper);
  if ('before' in current) restore(current.before);
  if (current.type === 'pen') penPoints.pop();
  releaseCanvasPointer(paper, current.pointer);
}

function transferDrop(event: Pointer, current: Move, {facing, layoutGuides, scale, snapToGrid, snapReferences}: Options) {
  return facing ? facingDropAt(event, current, facing, layoutGuides,
    snapToGrid ? (owner, view) => ({tolerance: 5 / scale, grid: snapToGrid, guides: snapReferences?.(owner, view) ?? []})
      : undefined) : null;
}

export function advanceCanvasDrag(drag: CanvasDrag, event: Pointer, at: DOMPointReadOnly, state: AdvanceOptions) {
  const {drawing, reflow, drawSelection} = state;
  const dx = at.x - drag.start.x, dy = at.y - drag.start.y;
  if (!drag.changed && Math.abs(dx) + Math.abs(dy) < 1) return;
  drag.changed = true;
  switch (drag.type) {
    case 'pen':
      dragPen(drag, at);
      drawSelection();
      return;
    case 'gradient': {
      const {entry} = drag;
      if (!dragGradient(drag, at, event.shiftKey, state.layerHeight(entry))) return;
      drawSelection();
      paintGradientDirection(entry, drawing.nodes.get(entry.id)?.outer, drawing.overlay, drag.start, at, state.editingScale());
      return;
    }
    case 'node': {
      const {entry} = drag;
      const updated = dragPathNode(drag, at, event.altKey, state.layerHeight(entry), points => {
        const image = entry.commands.find(command => command.op === 'image');
        if (!image?.text) return false;
        const crop = state.revisedMask(entry, points, image);
        if (!crop) return false;
        entry.crop = crop;
        applyCrop(entry, image.text);
        return true;
      });
      if (!updated) return;
      drag.nodeChanged = true;
      drawing.itemSurfaces.get(entry)?.();
      break;
    }
    case 'marquee':
      drag.rect = marqueeBounds(drag.start, at);
      drawing.overlay.replaceChildren(svg('rect', {...drag.rect, class: 'marquee'}));
      return;
    case 'shape':
    case 'text':
    case 'link': {
      const tolerance = state.snapToGrid && drag.columnEdges.length ? 5 / state.editingScale() : 0;
      drag.rect = creationBounds(drag.start, at, state.align, drag.columnEdges, tolerance);
      drawing.overlay.replaceChildren(svg('rect', {...drag.rect, class: 'selection-rect'}));
      return;
    }
    case 'table-divider':
      if (dragTableDivider(drag, at)) reflow.schedule(drag.reflow);
      return;
    case 'gutter':
      dragTextGutter(drag, at);
      reflow.schedule(drag.reflow, event.pointerId);
      return;
    case 'chart-range':
      advanceChartRange(drag, at);
      drawSelection();
      paintChartRange(drawing.overlay, drag);
      return;
    case 'frame':
    case 'resize':
    case 'rotate':
      dragTransform(drag, at, event.altKey, event.shiftKey, state.align);
      if (drag.type !== 'frame') drawing.nodes.get(drag.entry.id)?.outer.setAttribute('transform', transform(drag.entry));
      break;
    case 'move': {
      const drop = transferDrop(event, drag, state);
      if (drop && state.facing) {
        previewArtworkTransfer(drag, state.layers(), drop, drawing, state.facing.model.root, state.facingPaper,
          reflow.prepareTransfer, state.updateFlowOverlay);
        return;
      }
      clearArtworkTransfer(drag, state.facingPaper);
      const guides = previewArtworkDrag(drag, at, drawing.nodes,
        state.snapToGrid ? {tolerance: 5 / state.editingScale(), grid: state.snapToGrid} : undefined);
      reflow.schedule(drag.reflow, event.pointerId);
      drawSelection(guides);
      return;
    }
  }
  reflow.schedule(drag.reflow, event.pointerId);
  drawSelection();
}

type FinishOptions = Options & {
  page: () => ScenePage;
  point: () => DOMPointReadOnly | null;
  layers: () => SceneLayer[];
  layerBounds: () => (entry: SceneLayer) => Rect | null;
  align: (value: number) => number;
  editingScale: () => number;
  activeHeight: () => number;
  transfer: (index: number, selection: Set<string>) => void;
  restore: (snapshot: Snapshot) => void;
  select: (selection: Set<string>) => void;
  useSelectTool: () => void;
  placeText: (start: Point, rect?: Rect, columnX?: number | null) => void;
  addObject: (entry: SceneLayer) => void;
  drawSelection: () => void;
  refreshParagraph: (entry: SceneLayer) => void;
  refreshTables: () => void;
  commit: (before: Snapshot, message: string) => void;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
};

export function finishCanvasDrag(current: CanvasDrag, event: Pointer, state: FinishOptions) {
  switch (current.type) {
    case 'move': {
      const drop = current.changed ? transferDrop(event, current, state) : null;
      const result = finishArtworkDrag(current, drop, state.point, state.page(), state.layoutGuides, state.facingPaper);
      if (result.type === 'transfer') {
        state.transfer(result.pageIndex, result.selection);
        state.commit(current.before, 'Moved to page ' + (result.pageIndex + 1));
      } else if (result.type === 'restore') {
        state.restore(current.before);
        state.feedback('Artwork returned to its page');
      } else if (current.changed) state.commit(current.before, 'Object moved');
      return;
    }
    case 'pen':
      state.drawSelection();
      return;
    case 'chart-range': {
      const highlight = chartRangeHighlight(current);
      if (!highlight) {
        state.drawSelection();
        state.feedback('Choose dates or categories with distinct labels at each end.');
        return;
      }
      state.useSelectTool();
      state.change(() => {
        const style = current.chart.lineStyle ??= {};
        style.highlight = highlight;
      }, 'Chart range highlighted');
      return;
    }
    case 'gradient':
      if (current.changed) {
        state.useSelectTool();
        state.commit(current.before, 'Gradient direction updated');
      }
      return;
    case 'node':
      if (current.nodeChanged) state.commit(current.before, current.entry.vector ? 'Vector point moved' : 'Photo mask point moved');
      return;
    case 'marquee':
      if (current.rect) state.select(marqueeSelection(state.layers(), current.rect, state.layerBounds()));
      else state.drawSelection();
      return;
    case 'text': {
      const columnX = state.snapToGrid && current.columnEdges.length
        ? nearestColumnEdge(current.start.x, current.columnEdges, 5 / state.editingScale()) : null;
      state.placeText(current.start, current.rect, columnX);
      return;
    }
    case 'link': {
      const {align} = state;
      const area = current.rect ?? {x: align(current.start.x), y: align(current.start.y), width: 100, height: 28};
      if (validLink(area)) {
        state.addObject({...newItem('link', 'Link area', []), link: {...area, target: null}});
        state.feedback('Select a destination page');
      }
      return;
    }
    case 'table-divider': {
      if (!current.changed) return;
      const point = state.point();
      if (point) dragTableDivider(current, point);
      if (current.left.weight !== current.weight) state.commit(current.before, 'Table column widths updated');
      else state.refreshTables();
      return;
    }
    case 'gutter':
      if (current.entry.textBlock?.columns?.gutter !== current.columns.gutter) {
        state.refreshParagraph(current.entry);
        state.commit(current.before, 'Column gutter updated');
      }
      return;
    case 'frame':
      if (current.changed) {
        if (current.entry.textBlock) state.refreshParagraph(current.entry);
        state.commit(current.before, current.entry.tableFrame ? 'Table frame resized' : 'Text frame resized');
      }
      return;
    case 'shape':
      if (current.rect) {
        const vector = rectangleVector(current.rect);
        state.addObject({...newItem('shape', 'Rectangle', vectorCommands(vector, state.activeHeight())), vector});
      }
      return;
    case 'resize':
    case 'rotate':
      if (current.changed) state.commit(current.before, current.type === 'resize' ? 'Object resized' : 'Object rotated');
  }
}
