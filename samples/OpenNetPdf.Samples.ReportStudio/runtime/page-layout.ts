import type {BaselineGrid, ColumnGrid, GridBaselines, GridColumns, Insets, PageGeometry, PageLayout, SceneLayer, ScenePage, Side, Size} from './scene-model.js';

export const sides = ['top', 'right', 'bottom', 'left'] as const;
const zero = {top: 0, right: 0, bottom: 0, left: 0};
const minContentSize = 24;

export const pointsPerUnit = {pt: 1, in: 72, cm: 72 / 2.54, mm: 72 / 25.4, px: .75};

export function defaultMargins(page: Size, preferred = 36) {
  const horizontal = Math.min(preferred, (page.width - minContentSize) / 2);
  const vertical = Math.min(preferred, (page.height - minContentSize) / 2);
  return {top: vertical, right: horizontal, bottom: vertical, left: horizontal};
}

export function pageMargins(page: PageGeometry, preferred?: number) {
  return page.layout?.margins ?? defaultMargins(page, preferred);
}

export function pageBleed(page: PageGeometry) {
  return page.layout?.bleed ?? zero;
}

export function safeArea(page: PageGeometry, preferred?: number) {
  const {top, right, bottom, left} = pageMargins(page, preferred);
  return {x: left, y: top, width: page.width - left - right, height: page.height - top - bottom};
}

export function pageView(page: PageGeometry, showBleed: boolean) {
  const bleed = showBleed ? pageBleed(page) : zero;
  return {x: -bleed.left, y: -bleed.top, width: page.width + bleed.left + bleed.right,
    height: page.height + bleed.top + bleed.bottom};
}

export function validPageLayout(layout: PageLayout | null | undefined, page: Size) {
  if (layout == null) return true;
  const valid = (values: Insets | undefined, max: number) => values == null || (sides.every(side => Number.isFinite(values[side])
    && values[side] >= 0 && values[side] <= max && Math.round(values[side] * 1e6) / 1e6 === values[side]));
  const margin = layout.margins;
  return typeof layout === 'object' && typeof layout.cropMarks === 'boolean'
    && valid(margin, 2880) && valid(layout.bleed, 72)
    && (!margin || (margin.left + margin.right <= page.width - minContentSize &&
      margin.top + margin.bottom <= page.height - minContentSize));
}

export function masterGeometry(page: Size, master: Size) {
  const scale = Math.min(page.width / master.width, page.height / master.height);
  const width = master.width * scale, height = master.height * scale;
  return {x: (page.width - width) / 2, y: (page.height - height) / 2, width, height, scale};
}

export const maxGridColumns = 12;
const minGridColumnWidth = 2;

export function maxColumnGutter(page: PageGeometry, count: number) {
  return count > 1 ? Math.max(0, (safeArea(page).width - count * minGridColumnWidth) / (count - 1)) : 0;
}

export function maxPageMargin(page: PageGeometry, side: Side) {
  const {left, top, right, bottom} = pageMargins(page);
  const horizontal = side === 'left' || side === 'right';
  const other = {left: right, right: left, top: bottom, bottom: top}[side];
  const grid = horizontal ? page.columnGrid : null;
  const gridWidth = grid ? grid.count * minGridColumnWidth + (grid.count - 1) * grid.gutter : 0;
  return Math.max(0, (horizontal ? page.width : page.height) - other - Math.max(minContentSize, gridWidth));
}

export function validColumnGrid(grid: ColumnGrid | undefined, page: PageGeometry) {
  return grid === undefined || (grid && Number.isInteger(grid.count) && grid.count >= 1 && grid.count <= maxGridColumns
    && Number.isFinite(grid.gutter) && grid.gutter >= 0 && grid.gutter <= maxColumnGutter(page, grid.count)
    && Math.round(grid.gutter * 1e6) / 1e6 === grid.gutter);
}

export function columnGridGeometry(page: PageGeometry, master?: PageGeometry): GridColumns | null {
  const inherited = !page.columnGrid && !!master?.columnGrid;
  const grid = page.columnGrid ?? master?.columnGrid;
  if (!grid || grid.count < 2) return null;
  const area = safeArea(page);
  const gutter = inherited && master ? grid.gutter * area.width / safeArea(master).width : grid.gutter;
  const width = (area.width - gutter * (grid.count - 1)) / grid.count;
  return {area, gutter, width, inherited, count: grid.count};
}

export function columnGridEdges(geometry: GridColumns | null) {
  if (!geometry) return [];
  const {area, count, gutter, width} = geometry;
  const edges = [area.x];
  for (let column = 1; column < count; column++) {
    const stop = area.x + column * (width + gutter);
    if (gutter > 0) edges.push(stop - gutter);
    edges.push(stop);
  }
  edges.push(area.x + area.width);
  return edges;
}

export function nearestColumnEdge(position: number, edges: readonly number[], tolerance: number) {
  let match = null;
  let distance = tolerance;
  for (const edge of edges) {
    const candidate = Math.abs(edge - position);
    if (candidate > distance || (match !== null && candidate === distance)) continue;
    match = edge;
    distance = candidate;
  }
  return match;
}

export const minBaselineStep = 4;
export const maxBaselineStep = 144;
export const maxBaselineOffset = 144;

export function validBaselineGrid(grid: BaselineGrid | null | undefined) {
  return grid == null || (typeof grid === 'object' && Number.isFinite(grid.step)
    && grid.step >= minBaselineStep && grid.step <= maxBaselineStep
    && Number.isFinite(grid.offset) && grid.offset >= 0 && grid.offset <= maxBaselineOffset);
}

export function baselineGridGeometry(page: PageGeometry, master?: PageGeometry): GridBaselines | null {
  const inherited = page.baselineGrid === undefined && !!master?.baselineGrid;
  const grid = inherited ? master?.baselineGrid : page.baselineGrid;
  if (!grid) return null;
  const area = safeArea(page);
  return {area, ...grid, origin: area.y + grid.offset, inherited};
}

export function canAlignTextToGrid(entry: SceneLayer, owner: ScenePage) {
  return !!(entry.textBlock && owner.items.includes(entry) && entry.rotation % 360 === 0
    && !entry.basis && entry.scaleY === 1);
}

export function baselineGridForText(entry: SceneLayer, owner: ScenePage, master?: ScenePage) {
  if (!entry.textBlock?.alignToBaselineGrid || !canAlignTextToGrid(entry, owner)) return null;
  const grid = baselineGridGeometry(owner, master);
  return grid && {origin: grid.origin - entry.y, step: grid.step};
}
