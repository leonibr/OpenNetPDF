import {safeArea, sides} from './page-layout.js';
import type {PageGeometry, Rect, Side, VisibleAlignmentGuide} from './scene-model.js';
import {svg, units} from './scene.js';

type RulerUnit = keyof typeof units;
type RulerOptions = {unit: RulerUnit; scale: number; layoutGuides: boolean; editable: boolean};

export function isRulerUnit(value: unknown): value is RulerUnit {
  return typeof value === 'string' && Object.hasOwn(units, value);
}

export function nearestRulerTick(value: number, unit: RulerUnit) {
  const {step, divisions} = units[unit];
  const interval = step / divisions;
  return Number((Math.round(value / interval) * interval).toFixed(6));
}

const horizontalSide = (side: Side) => side === 'top' || side === 'bottom';
const nearSide = (side: Side) => side === 'top' || side === 'left';
const isSide = (side: string | undefined): side is Side => sides.some(candidate => candidate === side);

function* rulerMounts(surface: HTMLElement) {
  for (const mount of surface.querySelectorAll<HTMLElement>('[data-ruler-side]')) {
    const side = mount.dataset.rulerSide;
    if (isSide(side)) yield {mount, side};
  }
}

function rulerTick(side: Side, position: number, length: number) {
  const edge = nearSide(side) ? 18 : 0;
  const offset = nearSide(side) ? -length : length;
  return horizontalSide(side) ? 'M' + position + ' ' + edge + 'v' + offset
    : 'M' + edge + ' ' + position + 'h' + offset;
}

function paintMarginMarks(root: Element, side: Side, owner: PageGeometry, view: Rect, scale: number) {
  const area = safeArea(owner);
  const horizontal = horizontalSide(side);
  const positions = {left: area.x, right: area.x + area.width, top: area.y, bottom: area.y + area.height};
  const edges = horizontal ? ['left', 'right'] as const : ['top', 'bottom'] as const;
  const start = horizontal ? view.x : view.y;
  const shape = (edge: Side) => rulerTick(side, (positions[edge] - start) * scale, 7);
  root.querySelector('.ruler-margin-ticks')?.setAttribute('d', edges.map(shape).join(' '));
  for (const grip of root.querySelectorAll<SVGElement>('[data-margin-side]')) {
    const edge = grip.dataset.marginSide;
    if (isSide(edge)) grip.setAttribute('d', shape(edge));
  }
}

export function updateRulerMargins(surface: HTMLElement, owner: PageGeometry, view: Rect, scale: number) {
  for (const {mount, side} of rulerMounts(surface)) {
    if (mount.firstElementChild) paintMarginMarks(mount.firstElementChild, side, owner, view, scale);
  }
}

export function renderRulers(surface: HTMLElement, view: Rect, owner: PageGeometry,
  {unit, scale, layoutGuides, editable}: RulerOptions) {
  const {step, divisions, label} = units[unit];
  for (const {mount, side} of rulerMounts(surface)) {
    const horizontal = horizontalSide(side);
    const distance = horizontal ? view.width : view.height;
    const start = horizontal ? view.x : view.y;
    const extent = distance * scale;
    const root = svg('svg', {viewBox: horizontal ? '0 0 ' + extent + ' 18' : '0 0 18 ' + extent,
      preserveAspectRatio: 'none', 'aria-hidden': 'true'});
    const ticks: string[] = [];
    const position = (point: number) => (point - start) * scale;
    for (let tick = Math.ceil(start * divisions / step); tick * step / divisions <= start + distance; tick++) {
      const pos = position(tick * step / divisions);
      const major = tick % divisions === 0;
      const length = major ? 7 : tick % (divisions / 2) === 0 ? 5 : 3;
      ticks.push(rulerTick(side, pos, length));
      if (major && (step * scale >= 21 || tick === 0) && extent - pos > 15) {
        const text = svg('text', {x: horizontal ? pos + 3 : 2, y: horizontal ? nearSide(side) ? 8 : 13 : pos + 7,
          'font-size': '8', fill: '#586b84'});
        text.textContent = String(tick / divisions * label);
        root.append(text);
      }
    }
    root.prepend(svg('path', {d: ticks.join(' '), fill: 'none', stroke: '#7d8ca3', 'stroke-width': .7}));
    const trimEnd = horizontal ? owner.width : owner.height;
    if (start < 0 || start + distance > trimEnd)
      root.append(svg('path', {d: [0, trimEnd].map(point => rulerTick(side, position(point), 8)).join(' '),
        class: 'ruler-trim-ticks'}));
    if (layoutGuides) {
      root.append(svg('path', {class: 'ruler-margin-ticks'}));
      if (editable) {
        for (const edge of horizontal ? ['left', 'right'] : ['top', 'bottom'])
          root.append(svg('path', {class: 'ruler-margin-grip', 'data-margin-side': edge}));
      }
      paintMarginMarks(root, side, owner, view, scale);
    }
    root.append(svg('g', {class: 'ruler-guide-markers'}));
    mount.replaceChildren(root);
  }
}

export function renderRulerMarkers(surface: HTMLElement, guides: readonly VisibleAlignmentGuide[], view: Rect,
  scale: number, activeId: string | null) {
  for (const {mount, side} of rulerMounts(surface)) {
    const markers = mount.querySelector('.ruler-guide-markers');
    const axis = horizontalSide(side) ? 'x' : 'y';
    const tip = nearSide(side) ? 17 : 1, base = nearSide(side) ? 10 : 8;
    markers?.replaceChildren(...guides.filter(guide => guide.axis === axis).map(guide => {
      const position = (guide.position - view[axis]) * scale;
      const outline = [[position, tip], [position - 4, base], [position + 4, base]];
      const path = outline.map(([along, cross]) => axis === 'x' ? [along, cross] : [cross, along]);
      const className = 'ruler-guide-marker' + (guide.inherited ? ' inherited' : '')
        + (guide.id === activeId ? ' active' : '');
      return svg('polygon', {points: path.map(point => point.join(',')).join(' '), class: className});
    }));
  }
}
