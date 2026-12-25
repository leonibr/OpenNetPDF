import type {AlignmentGuide, PageGeometry, VisibleAlignmentGuide, Rect} from './scene-model.js';

import {validPageId} from './navigation.js';
import {masterGeometry} from './page-layout.js';
import {svg} from './scene.js';

export const maxGuides = 64;

export function validGuidePosition(position: unknown, axis: unknown, owner: PageGeometry) {
  return (axis === 'x' || axis === 'y') && typeof position === 'number' && Number.isFinite(position)
    && position >= -72 && position <= (axis === 'x' ? owner.width : owner.height) + 72;
}

export function validAlignmentGuides(owner: PageGeometry & {guides?: unknown}) {
  const {guides} = owner;
  return guides == null || (Array.isArray(guides) && guides.length <= maxGuides
    && guides.every((guide: AlignmentGuide | null) => guide && validPageId(guide.id) && validGuidePosition(guide.position, guide.axis, owner))
    && new Set(guides.map(guide => guide.id)).size === guides.length);
}

export function visibleAlignmentGuides(owner: PageGeometry, master: PageGeometry | undefined, view: Rect) {
  const guides: VisibleAlignmentGuide[] = [...owner.guides ?? []];
  if (master?.guides?.length) {
    const geometry = masterGeometry(owner, master);
    guides.unshift(...master.guides.map(({axis, position}) => ({
      axis, position: geometry[axis] + position * geometry.scale, inherited: true as const
    })));
  }
  return guides.filter(({axis, position}) => position >= view[axis]
    && position <= view[axis] + (axis === 'x' ? view.width : view.height));
}

export function alignmentGuideLine(guide: VisibleAlignmentGuide, view: Rect, active: boolean, editable: boolean) {
  const {axis, position} = guide;
  const vertical = axis === 'x';
  const coords = vertical ? {x1: position, y1: view.y, x2: position, y2: view.y + view.height}
    : {x1: view.x, y1: position, x2: view.x + view.width, y2: position};
  const layer = svg('g', {class: 'alignment-guide' + (guide.inherited ? ' inherited' : '') + (active ? ' active' : '')});
  const line = svg('line', {...coords, class: 'alignment-guide-line'});
  layer.append(line);
  if (editable && !guide.inherited && guide.id) {
    const hit = svg('line', {...coords, class: 'alignment-guide-hit ' + (vertical ? 'vertical' : 'horizontal')});
    hit.dataset.guide = guide.id;
    layer.append(hit);
  }
  return layer;
}
