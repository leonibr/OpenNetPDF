import type {canvasViewport} from './canvas-viewport.js';
import type {editorNavigation} from './editor-navigation.js';
import type {editorViewControls} from './editor-view-controls.js';
import {masterPlacement} from './layer-order.js';
import {bookmarkTitle} from './navigation.js';
import type {EditableProject} from './project-state.js';
import type {recordEditor} from './record-editor.js';
import type {SceneLayer} from './scene-model.js';

type Canvas = ReturnType<typeof canvasViewport>;
type Navigation = ReturnType<typeof editorNavigation>;
type Render = Parameters<Canvas['render']>[0];
type Options = {
  document: Document;
  report: () => EditableProject | undefined;
  unit: () => Render['unit'];
  view: ReturnType<typeof editorViewControls>['state'];
  navigation: Pick<Navigation, 'page' | 'location' | 'scopedGroups' | 'inDefinition' | 'inMaster' | 'inGraphic' | 'activatePage'>;
  canvas: Pick<Canvas, 'facing' | 'render' | 'resize'>;
  preview: ReturnType<typeof recordEditor>['previewState'];
  history: {readonly canUndo: boolean; readonly canRedo: boolean};
  renderOptions: Render['optionsFor'];
  invalidate: () => void;
  reconcileCrop: () => void;
  presentPdfReference: () => void;
  renderNav: () => void;
  renderInspector: () => void;
  drawSelection: () => void;
};

export function masterDrawingOrder(items: SceneLayer[]) {
  return [...items.filter(item => masterPlacement(item) === 'under'),
    ...items.filter(item => masterPlacement(item) === 'over')];
}

export function editorRender(options: Options) {
  const {document, navigation, view, canvas, history} = options;
  const {page, location, scopedGroups, inDefinition, inMaster, inGraphic, activatePage} = navigation;
  const preview = document.querySelector('folio-record-preview')!;
  const breadcrumb = document.querySelector<HTMLElement>('#page-label')!;
  const pageMeta = document.querySelector('#page-meta')!;
  const zoomLabel = document.querySelector<HTMLElement>('#zoom-label')!;
  const table = document.querySelector<HTMLButtonElement>('[data-action=table]')!;
  const specimenResults = document.querySelector<HTMLButtonElement>('[data-action=specimen-results]')!;
  const specimen = document.querySelector<HTMLButtonElement>('[data-tool=specimen]')!;
  const reserve = document.querySelector<HTMLButtonElement>('[data-tool=reserve]')!;
  const guides = document.querySelector<HTMLButtonElement>('[data-action=layout-guides]')!;
  const links = document.querySelector<HTMLButtonElement>('[data-action=preview-links]')!;
  const facing = document.querySelector<HTMLButtonElement>('[data-action=facing-pages]')!;
  const flow = document.querySelector<HTMLButtonElement>('[data-action=show-flow]')!;
  const undo = document.querySelector<HTMLButtonElement>('[data-action=undo]')!;
  const redo = document.querySelector<HTMLButtonElement>('[data-action=redo]')!;

  return function render() {
    const report = options.report();
    if (!report) return;
    options.invalidate();
    const current = page();
    const definition = inDefinition();
    preview.dispatchEvent(new CustomEvent('folio-record-preview-state', {detail: options.preview(definition ? null : current)}));
    options.reconcileCrop();
    const path = scopedGroups();
    if (path.length !== location.groupTrail.length) location.groupTrail = path.map(entry => entry.id);
    const artwork = inMaster() ? {...current, items: masterDrawingOrder(current.items)} : current;
    const linkPreview: Render['linkPreview'] = view.previewLinks ? {
      title(id) {
        const index = report.pages.findIndex(entry => entry.id === id);
        return index === -1 ? null : bookmarkTitle(report.pages[index], index);
      },
      follow(id) {
        const index = report.pages.findIndex(entry => entry.id === id);
        if (index !== -1) activatePage(index);
      }
    } : null;
    canvas.render({pages: report.pages, pageIndex: location.pageIndex, owner: current, canvas: artwork, scope: path.at(-1),
      grid: view.grid, layoutGuides: view.layoutGuides, unit: options.unit(), facing: view.facingPages && !definition,
      linkPreview, optionsFor: options.renderOptions});
    options.presentPdfReference();

    const label = inGraphic() ? 'Graphic / ' + current.name
      : inMaster() ? 'Master / ' + current.name : current.name + '  /  ' + (location.pageIndex + 1);
    breadcrumb.textContent = [label, ...path.map(entry => entry.name)].join(' / ');
    breadcrumb.title = breadcrumb.textContent;
    const pageInfo = definition ? 'Previewing fields for ' + report.pages[location.pageIndex].name
      : (location.pageIndex + 1) + ' of ' + report.pages.length;
    pageMeta.textContent = current.width + ' × ' + current.height + ' pt  ·  ' + pageInfo;
    table.disabled = specimenResults.disabled = specimen.disabled = reserve.disabled = definition;
    guides.setAttribute('aria-pressed', String(view.layoutGuides));
    links.setAttribute('aria-pressed', String(view.previewLinks));
    facing.setAttribute('aria-pressed', String(view.facingPages && !definition));
    flow.setAttribute('aria-pressed', String(view.showFrameFlow && !definition));
    facing.disabled = flow.disabled = definition;
    zoomLabel.title = canvas.facing ? 'Fit spread (0)' : 'Fit page (0)';
    undo.disabled = !history.canUndo;
    redo.disabled = !history.canRedo;
    canvas.resize();
    options.renderNav();
    options.renderInspector();
    options.drawSelection();
  };
}
