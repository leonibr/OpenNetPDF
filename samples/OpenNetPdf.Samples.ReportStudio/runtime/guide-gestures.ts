import {withinPageView} from './facing-pages.js';
import {maxPageMargin, pageMargins, pageView, sides, validColumnGrid, validPageLayout} from './page-layout.js';
import type {AlignmentGuide, Insets, PageLayout, Point, ScenePage, Side} from './scene-model.js';

type Axis = keyof Point;
type GestureOwner = {owner: ScenePage; capture: Element; pointer: number; revision: number; start: Point; moved: boolean};
type Margins = PageLayout & {margins: Insets};
type MarginGeometry = {axis: Axis; extent: number; fromEnd: boolean; initial: number; offset: number; original?: PageLayout};
type MarginGesture = GestureOwner & MarginGeometry & {type: 'margin'; margin: Side; layout?: Margins};
type GuideGesture = GestureOwner & {type: 'guide'; existing?: AlignmentGuide; guide: AlignmentGuide; inside: boolean; outsideAxis: boolean};
type GestureOptions = {
  stage: HTMLElement; paper: HTMLElement; activeSurface: HTMLElement; available: () => boolean; page: () => ScenePage;
  revision: () => number; screenMatrix: () => DOMMatrixReadOnly | null; showGuides: () => boolean; nearest: (value: number) => number;
  paintMargin: (owner: ScenePage, layout?: PageLayout) => void; paintGuides: () => void;
  selectGuide: (id: string) => void; addGuide: (axis: Axis, at: number) => void;
  updateGuide: (guide: AlignmentGuide, at: number) => void; removeGuide: (guide: AlignmentGuide) => void;
  finishMargin: (owner: ScenePage, layout: Margins | undefined) => void;
};

function limit(value: number, low: number, high: number) {
  return Math.max(low, Math.min(high, value));
}

const round = (value: number) => Number(value.toFixed(6));

export function marginGeometry(owner: ScenePage, margin: Side, start: Point): MarginGeometry {
  const axis = margin === 'left' || margin === 'right' ? 'x' : 'y';
  const extent = axis === 'x' ? owner.width : owner.height;
  const fromEnd = margin === 'right' || margin === 'bottom';
  const initial = pageMargins(owner)[margin];
  return {axis, extent, fromEnd, initial, offset: (fromEnd ? extent - initial : initial) - start[axis], original: owner.layout};
}

export function marginLayout(owner: ScenePage, margin: Side, geometry: MarginGeometry, point: Point,
  snap: (value: number) => number): Margins | undefined {
  const {extent, fromEnd, axis, offset, original} = geometry;
  const position = snap(point[axis] + offset);
  const maximum = Math.floor((maxPageMargin(owner, margin) + 1e-9) * 1e6) / 1e6;
  const value = round(limit(fromEnd ? extent - position : position, 0, maximum));
  const layout: Margins = {cropMarks: false, ...original, margins: {...pageMargins(owner), [margin]: value}};
  if (validPageLayout(layout, owner) && validColumnGrid(owner.columnGrid, {...owner, layout})) return layout;
}

export function guideGestures(options: GestureOptions) {
  const {stage, paper, activeSurface, page, available, showGuides, nearest} = options;
  let drag: MarginGesture | GuideGesture | null = null;

  function point(event: PointerEvent) {
    const screen = options.screenMatrix();
    return screen ? new DOMPoint(event.clientX, event.clientY).matrixTransform(screen.inverse()) : null;
  }

  function cancel() {
    if (!drag) return;
    const current = drag;
    drag = null;
    if (current.capture.hasPointerCapture(current.pointer)) current.capture.releasePointerCapture(current.pointer);
    if (current.type === 'margin' && current.owner === page()) options.paintMargin(current.owner, current.owner.layout);
    else options.paintGuides();
  }

  function isCurrent(gesture: GestureOwner) {
    return gesture.owner === page() && gesture.revision === options.revision();
  }

  function previewMargin(current: MarginGesture, position: Point, snapToTicks: boolean) {
    const layout = marginLayout(current.owner, current.margin, current, position, snapToTicks ? nearest : value => value);
    if (!layout) return;
    current.moved = true;
    if (current.layout?.margins[current.margin] === layout.margins[current.margin]) return;
    current.layout = layout;
    options.paintMargin(current.owner, layout);
  }

  stage.addEventListener('pointerdown', event => {
    if (!available() || event.button !== 0 || event.altKey || drag || !(event.target instanceof Element)) return;
    const ruler = event.target.closest('.ruler');
    if (ruler && !activeSurface.contains(ruler)) return;
    const edge = ruler && event.target.closest('[data-margin-side]')?.getAttribute('data-margin-side');
    const margin = sides.find(side => side === edge);
    const id = event.target.closest('[data-guide]')?.getAttribute('data-guide');
    const owner = page();
    const existing = owner.guides?.find(guide => guide.id === id);
    if (!ruler && !existing) return;
    const capture = ruler || paper;
    const common = {owner, capture, pointer: event.pointerId, revision: options.revision(),
      start: {x: event.clientX, y: event.clientY}, moved: false};
    if (margin) {
      const start = point(event);
      if (!start) return;
      drag = {...common, ...marginGeometry(owner, margin, start), type: 'margin', margin};
    } else {
      const axis = existing?.axis ?? (ruler?.classList.contains('horizontal') ? 'y' : 'x');
      drag = {...common, type: 'guide', existing, guide: {axis, id: existing?.id ?? 'draft', position: 0},
        inside: false, outsideAxis: false};
    }
    event.preventDefault();
    event.stopPropagation();
    capture.setPointerCapture(event.pointerId);
  }, true);

  stage.addEventListener('pointermove', event => {
    if (!drag || event.pointerId !== drag.pointer) return;
    if (!isCurrent(drag)) { cancel(); return; }
    if (!drag.moved && Math.hypot(event.clientX - drag.start.x, event.clientY - drag.start.y) < 3) return;
    const at = point(event);
    if (!at) return;
    if (drag.type === 'margin') {
      previewMargin(drag, at, event.shiftKey);
      return;
    }
    const view = pageView(drag.owner, showGuides());
    const axis = drag.guide.axis;
    const last = view[axis] + (axis === 'x' ? view.width : view.height);
    drag.moved = true;
    drag.inside = withinPageView(at, view);
    drag.outsideAxis = at[axis] < view[axis] || at[axis] > last;
    drag.guide.position = round(limit(event.shiftKey ? nearest(at[axis]) : at[axis], view[axis], last));
    options.paintGuides();
  });

  stage.addEventListener('pointerup', event => {
    if (!drag || event.pointerId !== drag.pointer) return;
    const current = drag;
    if (!isCurrent(current)) { cancel(); return; }
    if (current.type === 'margin') {
      if (current.moved) {
        const end = point(event);
        if (end) previewMargin(current, end, event.shiftKey);
      }
      cancel();
      const layout = current.layout;
      options.finishMargin(current.owner, layout && layout.margins[current.margin] !== current.initial ? layout : undefined);
      return;
    }
    const {existing, guide, inside, outsideAxis, moved} = current;
    cancel();
    if (!moved && existing) options.selectGuide(existing.id);
    else if (moved && inside) {
      if (existing) options.updateGuide(existing, guide.position);
      else options.addGuide(guide.axis, guide.position);
    } else if (moved && existing && outsideAxis) options.removeGuide(existing);
  });

  for (const name of ['pointercancel', 'lostpointercapture'] as const) {
    stage.addEventListener(name, event => { if (drag?.pointer === event.pointerId) cancel(); });
  }

  return {
    get active() { return drag !== null; },
    get draft() { return drag?.type === 'guide' && drag.moved && drag.inside ? drag.guide : undefined; },
    cancel
  };
}
