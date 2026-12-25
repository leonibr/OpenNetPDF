import {drawMatchHighlight} from './find-highlight.js';
import type {SearchMatch} from './find-text.js';
import {itemMatrix} from './navigation.js';
import {svg, transform, type renderPage} from './scene.js';
import type {Point, Rect, SceneLayer, ScenePage} from './scene-model.js';
import type {Table} from './table-model.js';
import {tableColumnLayout} from './tables.js';
import {textColumns, textFrameBounds} from './text-layout.js';
import {boxPoint, selectionGeometry, transformBounds} from './transform-handles.js';
import {drawTransformControls} from './transform-overlay.js';
import type {VectorAnchor} from './vector-model.js';
import {pathCommands, pathData, transformPoints} from './vectors.js';

type Drawing = Pick<ReturnType<typeof renderPage>, 'nodes' | 'overlay' | 'root' | 'editRoot'>;
type PickedNode = {id: string; index: number};
type Guides = {x: {guide?: number | null}; y: {guide?: number | null}};
type SelectionOverlay = {
  drawing: Drawing;
  page: Pick<ScenePage, 'width' | 'height'>;
  tables: Readonly<Record<string, Table>>;
  entries: readonly SceneLayer[];
  selectionSize: number;
  tool: string;
  scale: number;
  flowVisible: boolean;
  previewLinks: boolean;
  arrangeKey: string | null;
  inspectorPivot: Point | null;
  pickedNode: PickedNode | null;
  match: SearchMatch | null;
  penPoints: readonly VectorAnchor[];
  penHover: Point | null;
  guides?: Guides;
  layerHeight: (entry: SceneLayer) => number;
  maskPoints: (entry: SceneLayer) => VectorAnchor[] | null;
  canResize: (entry: SceneLayer) => boolean;
  repeat?: () => void;
  crop?: () => void;
};

export function localSelectionBounds(drawing: Drawing, entry: SceneLayer, layerHeight: (entry: SceneLayer) => number): Rect | null {
  const node = drawing.nodes.get(entry.id);
  if (!node) return null;
  const block = entry.textBlock;
  if (block?.height != null) return textFrameBounds({...block, height: block.height});
  if (entry.tableFrame) return entry.tableFrame;
  if (entry.contents) return entry.contents;
  const clip = entry.crop?.frame ?? node.clipBounds;
  if (entry.kind === 'image' && clip) {
    const [left, bottom, right, top] = clip;
    return {x: left, y: layerHeight(entry) - top, width: right - left, height: top - bottom};
  }
  return node.outer.getBBox();
}

export function canvasSelectionBounds(drawing: Drawing, id: string, local: Rect,
  inverse = drawing.editRoot.getScreenCTM()?.inverse()): Rect | null {
  const screen = drawing.nodes.get(id)?.outer.getScreenCTM();
  return screen && inverse ? transformBounds(local, inverse.multiply(screen)) : null;
}

export function canvasEditingScale(drawing: Drawing, pageScale: number, screen?: DOMMatrixReadOnly | null) {
  if (drawing.editRoot === drawing.root) return pageScale;
  const matrix = screen === undefined ? drawing.editRoot.getScreenCTM() : screen;
  if (!matrix) return pageScale;
  const {a, b, c, d} = matrix;
  return Math.sqrt(Math.abs(a * d - b * c)) || pageScale;
}

function drawTableDividers(overlay: SVGGElement, entry: SceneLayer, tables: SelectionOverlay['tables']) {
  const frame = entry.tableFrame;
  const table = frame && tables[frame.tableId];
  if (!frame || !table) return;
  const {cells} = tableColumnLayout(table, frame);
  if (cells.length < 2) return;
  const dividers = svg('g', {transform: transform(entry), 'aria-hidden': 'true'});
  for (const {index, left: x} of cells.slice(1)) {
    const line = {x1: x, x2: x, y1: frame.y, y2: frame.y + frame.height};
    dividers.append(svg('line', {...line, class: 'column-guide'}),
      svg('line', {...line, class: 'column-grip table-column-grip', 'data-table-divider': index}));
  }
  overlay.append(dividers);
}

function drawTextDividers(overlay: SVGGElement, entry: SceneLayer, interactive: boolean) {
  const block = entry.textBlock;
  if (!block?.columns || block.height == null) return;
  const {y, height} = textFrameBounds({...block, height: block.height});
  const {count, gutter} = block.columns;
  const dividers = svg('g', {transform: transform(entry), 'aria-hidden': 'true'});
  for (const [index, column] of textColumns({x: block.x, width: block.width, columns: block.columns}).entries()) {
    if (!index) continue;
    const edges = gutter > 0 ? [[column.x - gutter, index / count - 1], [column.x, index / count]]
      : [[column.x, index / count]];
    for (const [x, movement] of edges) {
      const line = {x1: x, x2: x, y1: y, y2: y + height};
      dividers.append(svg('line', {...line, class: 'column-guide'}));
      if (interactive) dividers.append(svg('line', {...line, class: 'column-grip', 'data-gutter': movement}));
    }
  }
  overlay.append(dividers);
}

function drawNodes(overlay: SVGGElement, entry: SceneLayer, anchors: readonly VectorAnchor[], size: number, picked: PickedNode | null) {
  transformPoints(anchors, itemMatrix(entry)).forEach((anchor, index) => {
    const current = picked?.id === entry.id && picked.index === index;
    const target = {'data-node': index, 'data-node-owner': entry.id};
    if (current) for (const part of ['incoming', 'outgoing'] as const) {
      const handle = anchor[part];
      if (!handle) continue;
      overlay.append(svg('line', {x1: anchor.x, y1: anchor.y, x2: handle.x, y2: handle.y, class: 'node-arm'}),
        svg('circle', {cx: handle.x, cy: handle.y, r: 4 / size, class: 'node-control', ...target, 'data-part': part}));
    }
    overlay.append(svg('circle', {cx: anchor.x, cy: anchor.y, r: 4.5 / size,
      class: current ? 'node-anchor current' : 'node-anchor', ...target, 'data-part': 'anchor'}));
  });
}

function drawScope(drawing: Drawing, screen: DOMMatrixReadOnly | null) {
  const {overlay, root, editRoot} = drawing;
  if (root === editRoot) {
    overlay.removeAttribute('transform');
    return;
  }
  const rootScreen = root.getScreenCTM();
  if (!screen || !rootScreen) return;
  const {a, b, c, d, e, f} = rootScreen.inverse().multiply(screen);
  overlay.setAttribute('transform', 'matrix(' + [a, b, c, d, e, f].join(' ') + ')');
  const {x, y, width, height} = editRoot.getBBox();
  if (width > 0 && height > 0) overlay.append(svg('rect', {x, y, width, height, class: 'group-scope'}));
}

export function paintSelectionOverlay(state: SelectionOverlay) {
  const {drawing, page, guides, tool, penPoints, penHover, selectionSize, inspectorPivot, match} = state;
  const {overlay, editRoot} = drawing;
  const screen = editRoot.getScreenCTM();
  overlay.replaceChildren();
  drawScope(drawing, screen);
  state.repeat?.();
  if (state.crop) {
    state.crop();
    return;
  }

  const size = canvasEditingScale(drawing, state.scale, screen);
  if (tool === 'pen' && penPoints.length) {
    const points = penHover ? [...penPoints, penHover] : penPoints;
    overlay.append(svg('path', {d: pathData(pathCommands(points, false, 0)), transform: 'scale(1 -1)', class: 'pen-preview'}));
    for (const {x, y} of penPoints) overlay.append(svg('circle', {cx: x, cy: y, r: 4 / size, class: 'node-anchor'}));
    return;
  }

  const x = guides?.x.guide, y = guides?.y.guide;
  if (x != null) overlay.append(svg('line', {x1: x, x2: x, y1: 0, y2: page.height, class: 'smart-guide'}));
  if (y != null) overlay.append(svg('line', {x1: 0, x2: page.width, y1: y, y2: y, class: 'smart-guide'}));
  if (!screen) return;

  const inverse = screen.inverse();
  for (const entry of state.entries) {
    const local = localSelectionBounds(drawing, entry, state.layerHeight);
    if (!local) continue;
    const box = canvasSelectionBounds(drawing, entry.id, local, inverse);
    if (!box) continue;
    const path = tool === 'nodes' && !entry.locked && (entry.vector?.points ?? state.maskPoints(entry));
    if (path) {
      drawNodes(overlay, entry, path, size, state.pickedNode);
      continue;
    }

    const controls = tool === 'select' && selectionSize === 1 && !entry.locked && !entry.captionAnchor &&
      selectionGeometry(entry, local);
    if (!controls) {
      const key = entry.id === state.arrangeKey;
      overlay.append(svg('rect', {...box, class: key ? 'selection-rect arrange-key-outline' : 'selection-rect',
        ...(key ? {'data-arrange-key': entry.id} : {})}));
    }
    if (selectionSize === 1) drawTextDividers(overlay, entry, !entry.locked && tool === 'select');
    if ((entry.textBlock?.overflow || entry.tableFrame?.overflow) && !state.flowVisible) {
      const indicator = svg('rect', {x: box.x + box.width - 10 / size, y: box.y - 13 / size,
        width: 11 / size, height: 11 / size, rx: 2 / size, class: 'overflow-port'});
      const title = svg('title');
      title.textContent = entry.tableFrame ? entry.tableFrame.overflow + ' rows are overset'
        : entry.textBlock?.overflow + ' characters are overset';
      indicator.append(title);
      overlay.append(indicator);
    }
    if (controls) {
      if (!state.previewLinks) drawTableDividers(overlay, entry, state.tables);
      const pivot = inspectorPivot ? boxPoint(local, inspectorPivot.x, inspectorPivot.y).matrixTransform(itemMatrix(entry)) : null;
      const handles = drawTransformControls(entry.id, controls, screen, state.canResize(entry), pivot);
      if (handles) overlay.append(handles);
    }
    const node = drawing.nodes.get(entry.id);
    if (tool === 'select' && node && match?.entry === entry) drawMatchHighlight(node.outer, overlay, match);
  }
}
