import {alignmentGuideLine, visibleAlignmentGuides} from './alignment-guides.js';
import {unionBounds} from './alignment.js';
import {reanchor, viewCenter, zoomAnchor} from './canvas-navigation.js';
import {facingGeometry, facingPageIndex} from './facing-pages.js';
import {pageView} from './page-layout.js';
import {renderRulerMarkers, renderRulers, updateRulerMargins} from './rulers.js';
import {renderLayoutGuides, renderPage, svg} from './scene.js';
import type {AlignmentGuide, PageLayout, Point, Rect, SceneLayer, ScenePage} from './scene-model.js';
import {transformBounds} from './transform-handles.js';

type Drawing = ReturnType<typeof renderPage>;
type RenderOptions = NonNullable<Parameters<typeof renderPage>[1]>;
type ActiveDrawing = Drawing & {alignmentGuides: SVGGElement};
type FacingDrawing = {index: number; entry: ScenePage; model: Drawing};
type RulerOptions = Parameters<typeof renderRulers>[3];
type CanvasMounts = {
  stage: HTMLElement;
  paper: HTMLElement;
  facingPaper: HTMLElement;
  facingSurface: HTMLElement;
  facingLabel: HTMLElement;
};
type CanvasOptions = {
  pages: readonly ScenePage[];
  pageIndex: number;
  owner: ScenePage;
  canvas: ScenePage;
  scope?: SceneLayer;
  grid: boolean;
  layoutGuides: boolean;
  unit: RulerOptions['unit'];
  facing: boolean;
  linkPreview: RenderOptions['linkPreview'];
  optionsFor: (entry: ScenePage, index: number) => RenderOptions;
};

export function drawCanvasSurfaces(mounts: CanvasMounts, state: CanvasOptions) {
  const {stage, paper, facingPaper, facingSurface, facingLabel} = mounts;
  const {owner, canvas, scope, pageIndex, layoutGuides, unit, linkPreview, grid, pages, optionsFor} = state;
  const shared = {grid, guides: layoutGuides, interactive: true, unit, linkPreview};
  const rendered = renderPage(canvas, {...optionsFor(owner, pageIndex), ...shared, scope});
  const alignmentGuides = svg('g', {'aria-hidden': 'true'});
  rendered.root.insertBefore(alignmentGuides, rendered.overlay);
  const model: ActiveDrawing = {...rendered, alignmentGuides};
  paper.replaceChildren(model.root);

  const index = state.facing ? facingPageIndex(pageIndex, pages.length) : -1;
  if (index === -1) {
    facingSurface.hidden = true;
    facingPaper.replaceChildren();
    stage.classList.remove('with-facing-page', 'active-on-right');
    return {model, facing: null};
  }

  const entry = pages[index];
  const options = optionsFor(entry, index);
  const facingModel = renderPage(entry, {...options, ...shared});
  if (layoutGuides) {
    const guides = svg('g', {'aria-hidden': 'true'});
    const view = pageView(entry, true);
    guides.append(...visibleAlignmentGuides(entry, options.master, view)
      .map(guide => alignmentGuideLine(guide, view, false, false)));
    facingModel.root.insertBefore(guides, facingModel.overlay);
  }
  const facing: FacingDrawing = {index, entry, model: facingModel};
  facingPaper.replaceChildren(facing.model.root);
  facingLabel.textContent = (index + 1) + ' · ' + entry.name;
  facingLabel.setAttribute('aria-label', 'Edit page ' + (index + 1) + ': ' + entry.name);
  facingSurface.hidden = false;
  stage.classList.add('with-facing-page');
  stage.classList.toggle('active-on-right', index < pageIndex);
  return {model, facing};
}

type ScaleMounts = Pick<CanvasMounts, 'stage' | 'facingSurface'> & {
  viewport: HTMLElement;
  activeSurface: HTMLElement;
  zoomLabel: HTMLElement;
};
type ScaleOptions = {
  owner: ScenePage;
  facing?: ScenePage;
  zoom: number;
  unit: RulerOptions['unit'];
  layoutGuides: boolean;
  editableRulers: boolean;
};

function sizePageSurface(surface: HTMLElement, owner: ScenePage, view: Rect, topInset: number,
  options: RulerOptions) {
  const {scale} = options;
  surface.style.setProperty('--paper-width', view.width * scale + 'px');
  surface.style.setProperty('--paper-height', view.height * scale + 'px');
  const frame = surface.querySelector<HTMLElement>('.page-frame');
  if (frame) frame.style.marginTop = topInset * scale + 'px';
  renderRulers(surface, view, owner, options);
}

export function resizeCanvasSurfaces({viewport, stage, activeSurface, facingSurface, zoomLabel}: ScaleMounts, state: ScaleOptions) {
  const {owner, facing, zoom, unit, layoutGuides, editableRulers} = state;
  const view = pageView(owner, layoutGuides);
  const other = facing && pageView(facing, layoutGuides);
  const spread = other && facingGeometry(view, other);
  const {width, height} = spread ?? view;
  let available = viewport.clientWidth - (document.documentElement.clientWidth < 950 ? 45 : 85);
  if (spread) {
    const style = getComputedStyle(stage);
    const frame = activeSurface.querySelector('.page-frame');
    const rails = frame ? parseFloat(getComputedStyle(frame).gridTemplateColumns) || 0 : 0;
    available = viewport.clientWidth - (parseFloat(style.paddingLeft) || 0) - (parseFloat(style.paddingRight) || 0)
      - 4 * rails - (parseFloat(style.columnGap) || 0);
  }
  const fit = Math.min(1.35, available / width, (viewport.clientHeight - 120) / height);
  const scale = zoom || Math.max(.1, fit);
  const options = {unit, scale, layoutGuides};
  sizePageSurface(activeSurface, owner, view, spread?.activeInset ?? 0, {...options, editable: editableRulers});
  if (facing && other && spread)
    sizePageSurface(facingSurface, facing, other, spread.facingInset, {...options, editable: false});
  const display = Math.round(scale * 100) + '%';
  zoomLabel.textContent = display;
  zoomLabel.setAttribute('aria-label', display + ' zoom. ' + (facing ? 'Fit spread' : 'Fit page'));
  return scale;
}

const clampZoom = (scale: number) => Math.max(.1, Math.min(8, scale));

export function canvasZoom(viewport: HTMLElement, scale: number, factor: number, papers: readonly [Element, ...Element[]],
  position = viewCenter(viewport)) {
  const value = clampZoom(scale * factor);
  return value === scale ? null : {value, anchor: zoomAnchor(position, papers)};
}

export function fitCanvasSelection(viewport: HTMLElement, paper: Element, scale: number, model: Drawing,
  selection: readonly SceneLayer[], localBounds: (id: string) => Rect | null) {
  const boxes: Rect[] = [];
  for (const {id} of selection) {
    const box = localBounds(id), screen = model.nodes.get(id)?.outer.getScreenCTM();
    if (box && screen) boxes.push(transformBounds(box, screen));
  }
  if (!boxes.length) return null;
  const {x, y, width, height} = unionBounds(boxes);
  const fit = Math.min((viewport.clientWidth - 92) / Math.max(width, 1), (viewport.clientHeight - 92) / Math.max(height, 1));
  return {value: clampZoom(scale * fit), anchor: {paper, rect: paper.getBoundingClientRect(), x: x + width / 2, y: y + height / 2},
    destination: viewCenter(viewport)};
}

export function positionCanvasZoom(viewport: HTMLElement, value: number, anchor?: ReturnType<typeof zoomAnchor>, destination?: Point) {
  if (anchor) reanchor(viewport, anchor, destination);
  else if (!value) viewport.scrollTo(0, 0);
}

export function paintCanvasGuides(surface: HTMLElement, model: ActiveDrawing, owner: ScenePage, master: ScenePage | undefined,
  scale: number, layoutGuides: boolean, editable: boolean, active: string | null, draft?: AlignmentGuide | null) {
  const view = pageView(owner, layoutGuides);
  let guides = layoutGuides ? visibleAlignmentGuides(owner, master, view) : [];
  if (draft) {
    guides = guides.filter(guide => guide.id !== draft.id);
    guides.push(draft);
  }
  const current = draft?.id ?? active ?? '';
  model.alignmentGuides.replaceChildren(...guides.map(guide =>
    alignmentGuideLine(guide, view, guide.id === current, editable)));
  renderRulerMarkers(surface, guides, view, scale, current);
}

export function paintMarginDraft(surface: HTMLElement, model: Drawing, owner: ScenePage, layout: PageLayout | undefined,
  master: ScenePage | undefined, scale: number) {
  const guide = model.root.querySelector('.layout-guides');
  if (!guide) return;
  const draft = {...owner, layout};
  const view = pageView(owner, true);
  guide.replaceWith(renderLayoutGuides(draft, view, master));
  updateRulerMargins(surface, draft, view, scale);
}
