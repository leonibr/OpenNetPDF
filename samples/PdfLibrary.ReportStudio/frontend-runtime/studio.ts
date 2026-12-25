import type {EditableProject} from './project-state.js';
import type {AlignmentGuide, PageLayout, Point, Rect, SceneLayer, ScenePage} from './scene-model.js';
import type {DetailCommand} from './inspector-details.js';
import type {SelectionCommand} from './object-arrangement.js';
import type {LayerMove} from './layer-order.js';
import type {LineTypographyCommand} from './line-typography.js';
import type {OutputReport} from './report-output.js';
import type {ProofIssue} from './proof-model.js';
import type {SnapGuide} from './alignment.js';
import type {VectorAnchor} from './vector-model.js';
import {editableLine} from './text-replacement.js';
import {graphicSession} from './graphic-session.js';
import {appearanceSession} from './appearance-session.js';
import {reportColorSession} from './report-color-session.js';
import {editorRender, masterDrawingOrder} from './editor-render.js';
import {editorInspector} from './editor-inspector.js';
import {editorCommands} from './editor-commands.js';
import {editorViewControls} from './editor-view-controls.js';
import {selectionEditActions} from './selection-edit-actions.js';
import {navigatorModel} from './navigator.js';
import {navigatorCommands} from './navigator-commands.js';
import {layerGestures} from './layer-gestures.js';
import {templateAutomation} from './template-project.js';
import {templateDataSession} from './template-data-session.js';
export {inspectTemplate} from './template-project.js';
import {editorDocument} from './editor-document.js';
import {editorNavigation} from './editor-navigation.js';
import {guideGestures} from './guide-gestures.js';
import {guideInspector} from './guide-inspector.js';
import {isRulerUnit, nearestRulerTick} from './rulers.js';
import {pdfReferenceTools, pdfSourceSession, prunePdfReferences as retainPdfReferences} from './pdf-source-session.js';
import {PdfReferences} from './pdf-references.js';
import {artworkPaste} from './artwork-paste-session.js';
import {paintSelectionOverlay} from './selection-overlay.js';
import {canvasHit} from './canvas-drag.js';
import {canvasGestureSession} from './canvas-gesture-session.js';
import {canvasReflow} from './canvas-reflow.js';
import {generateProof} from './report-output.js';
import {recordEditor} from './record-editor.js';
import {repeatGridSession} from './repeat-grid-session.js';
import {validContents} from './contents.js';
import {readingOrderEditor} from './reading-order-editor.js';
import {watermarkEditor} from './watermark-editor.js';
import {planLayerPropertyEdit} from './layer-properties.js';
import {planBasicAppearance, renameDefinition} from './inspector-details.js';
import {captionEditor} from './caption-editor.js';
import {photoAuthoring} from './photo-authoring.js';
import {maxGuides, visibleAlignmentGuides} from './alignment-guides.js';
import {orderLayers} from './layer-order.js';
import {layerMoves, selectionActions} from './object-arrangement.js';
import {arrangementSession} from './arrangement-session.js';
import {canResizeArtwork, objectInspector} from './object-inspector.js';
import {sampleReportEditor} from './sample-report-editor.js';
import {completePenPath, vectorEditor} from './vector-editor.js';
import {convertibleItem, drawingHeight,
  walkItems} from './graphics.js';
import {pageBookmarks} from './navigation.js';
import {chartPanelCommands} from './chart-panels.js';
import {columnGridEdges, columnGridGeometry, pageView, safeArea} from './page-layout.js';
import {pageSetup} from './page-setup.js';
import {paragraphStyleSession} from './paragraph-style-session.js';
import {fontLibrarySession} from './font-library-session.js';
import {canvasTextEditor, refreshCanvasParagraph} from './canvas-text-edit.js';
import {findSession} from './find-session.js';
import {selectionSession} from './selection-session.js';
import {printProof} from './print-proof.js';
import {editorFlow} from './editor-flow.js';
import {editorOutput} from './editor-output.js';
import {frameFlowOverlay, scheduleFrameFlow} from './frame-flow.js';
import {pageProperties} from './page-properties.js';
import {pagePreview} from './page-preview.js';
import {planLineTypography} from './line-typography.js';
import {paragraphEditorCommands, updateParagraphProperty} from './paragraph-commands.js';
import {builtInCount, fontForGlyph} from './fonts.js';
import {tableEditor} from './table-editor.js';
import {reflowTables} from './tables.js';
import {photoEditSession} from './photo-edit-session.js';
import {canvasNavigation} from './canvas-navigation.js';
import {paintCanvasGuides, paintMarginDraft} from './canvas-surface.js';
import {canvasViewport} from './canvas-viewport.js';
import {chartItem} from './authoring.js';
import {textFrameBounds, paragraphCommands, reflowText} from './text-layout.js';
import { renderPage, parseColor, cmd, newItem } from './scene.js';

function one<T extends HTMLElement = HTMLElement>(selector: string): T {
  const element = document.querySelector<T>(selector);
  if (!element) throw Error('Report Studio element is missing: ' + selector);
  return element;
}

function on<Detail>(target: EventTarget, type: string, handle: (detail: Detail) => void) {
  target.addEventListener(type, event => {
    if (event instanceof CustomEvent) handle((event as CustomEvent<Detail>).detail);
  });
}
const paper = one('#paper'), viewport = one('#viewport'), nav = one('#nav-scroll');
const arrangePanel = one('folio-arrange');
const shapeStylePanel = one('folio-shape-style');
const graphicSlotsPanel = one('folio-graphic-slots');
const objectPanel = one('folio-object-transform');
const visibilityPanel = one('folio-layer-visibility');
const pageRepeatPanel = one('folio-page-repeat');
const recordPreviewBar = one('folio-record-preview');
const recordPhotoPanel = one('folio-record-photo');
const columnGridPanel = one('folio-column-grid');
const baselineGridPanel = one('folio-baseline-grid');
const tablePrintPanel = one('folio-table-print-view');
const tableFramePanel = one('folio-table-frame-inspector');
const tableHighlightsPanel = one('folio-table-highlights');
const tableColumnFormatPanel = one('folio-table-column-format');
const chartInspectorPanel = one('folio-chart-inspector');
const chartAppearancePanel = one('folio-chart-appearance');
const chartScalePanel = one('folio-chart-scale');
const chartTablePanel = one('folio-chart-table');
const markPlotPanel = one('folio-mark-plot');
const linePlotPanel = one('folio-line-plot');
const specimenResultsPanel = one('folio-specimen-results');
const specimenInspectorPanel = one('folio-specimen-inspector');
const sampleFigurePanel = one('folio-sample-figure-inspector');
const leasePresentation = one('folio-lease-presentation');
const leaseInspectorPanel = one('folio-lease-inspector');
const captionPanel = one('folio-photo-caption');
const photoInspectorPanel = one('folio-photo-inspector');
const lineTypographyPanel = one('folio-line-typography');
const paragraphInspectorPanel = one('folio-paragraph-inspector');
const textFitPanel = one('folio-text-fit');
const pageBackgroundPanel = one('folio-page-background');
const pageLayoutPanel = one('folio-page-layout');
const pagePropertiesPanel = one('folio-page-properties');
const guideInspectorPanel = one('folio-guide-inspector');
const pathAppearancePanel = one('folio-path-appearance');
const layerPropertiesPanel = one('folio-layer-properties');
const selectionActionsPanel = one('folio-selection-actions');
const inspectorDetailsPanel = one('folio-inspector-details');
const contentsPanel = one('folio-contents');
const preflightPanel = one('folio-preflight');
const preflightDialog = one<HTMLDialogElement>('#export-review');
const stage = one('.stage');
const activeSurface = one('#active-page-surface'), facingSurface = one('#facing-page-surface');
const facingPaper = one('#facing-paper'), facingLabel = one('#facing-page-label');
const lineDialog = one<HTMLDialogElement>('#line-editor');
const pageTextDialog = one<HTMLDialogElement>('#text-editor');
const referenceBar = one('folio-pdf-reference');
const pdfReferences = new PdfReferences();
const searchPanel = one('#text-search');
function refreshTextSearch() {
  if (!searchPanel.hidden) searchPanel.dispatchEvent(new Event('folio-document-search-refresh'));
}
const proof = printProof({
  generate: generateProof, download, review: reviewExport,
  checkPhotos: (snapshot, preview) => photos.openResolution(snapshot, null, !preview)
});
const flowOverlay = frameFlowOverlay({
  mount: one('#flow-overlay'),
  locate: locateFlowFrame,
  begin: frame => { locateFlowFrame(frame); flowCommands.start(frame.item); },
  link: frame => { locateFlowFrame(frame); flowCommands.link(frame.item, page()); },
  continueTable: frame => { locateFlowFrame(frame); flowCommands.nextTable(frame.item); }
});
const refreshFlowOverlay = scheduleFrameFlow(flowOverlay);
const dragReflow = canvasReflow({
  paper,
  current: () => canvasGestures.drag?.reflow && canvas.model ? {
    plan: canvasGestures.drag.reflow, report: currentReport(), active: canvas.model.itemSurfaces, facing: canvas.facing?.model.itemSurfaces
  } : null,
  recordRow: owner => activeDocument.recordRow(owner),
  refreshParagraph,
  drawSelection
});
let selected = new Set<string>();
let rulerUnit: Parameters<typeof nearestRulerTick>[1] = 'in';
let penPoints: VectorAnchor[] = [];
let penHover: Point | null = null;
let pickedNode: {id: string; index: number} | null = null;
export const {prepareAuthoredTemplate, preflightTemplate, renderTemplate} = templateAutomation(() => activeDocument.report?.fonts);

const viewControls = editorViewControls({
  document, paper,
  clearCrop() { if (photoCrop.draft) closePhotoCrop(false); },
  clearPen() { penPoints = []; penHover = null; },
  clearNode() { pickedNode = null; },
  clearGuide() { location.activeGuideId = null; },
  prepareLinkPreview() {
    location.groupTrail = [];
    flowCommands.clear();
    selected.clear();
  },
  render,
  repaintSelection: drawSelection,
  repaintGuides: renderAlignmentGuides,
  revealFacing() { if (canvas.facing) revealActiveInSpread(); },
  feedback: message => feedback(message)
});
const {state: viewState, setTool} = viewControls;

const navigation = editorNavigation({
  report: () => activeDocument.currentReport(), viewport, paper, facing: () => canvas.facing,
  selection: () => selected,
  select: ids => {selected = new Set(ids);},
  render,
  save: () => queueSave(),
  change: (edit, message) => change(edit, message),
  cancelGestures() {
    clearPhotoCrop();
    if (guideGesture.active) guideGesture.cancel();
    if (canvasGestures.drag) canvasGestures.cancel();
    clearTextMatch();
    penPoints = []; penHover = null; pickedNode = null;
  },
  clearLink: () => flowCommands.clear(),
  isLinking: () => Boolean(flowCommands.pending),
  useSelectTool: () => setTool('select'),
  setLinkPreview: on => {viewState.previewLinks = on;},
  feedback: message => feedback(message),
  thumbnail: (entry, index, report) => renderPage(entry, renderOptions(entry, index, report)).root,
  showOrganizer: detail => one('folio-page-organizer').dispatchEvent(new CustomEvent('folio-page-organizer-open', {detail}))
});
const {location, activeMaster, activeGraphic, inGraphic, inMaster, inDefinition, inMasterStack, page, scopedGroups,
  activeGroup, layerContainer, layerItems, activeHeight, layerHeight, item, selectedItems, setLayerItems,
  activatePage, revealActiveInSpread, editMaster, addMaster, returnToPage, deleteMaster, editGroup, exitGroup, addPage,
  openOrganizer: openPageOrganizer} = navigation;

const activeDocument = editorDocument({
  document, navigation,
  selection: () => selected,
  select: ids => { selected = new Set(ids); },
  clearCrop: () => clearPhotoCrop(),
  cancelCanvasEdit,
  clearReferences: () => pdfReferences.clear(),
  clearLink: () => flowCommands.clear(),
  clearTools() { penPoints = []; penHover = null; pickedNode = null; },
  resetStyles: () => styleLibrary.reset(),
  resetLinkPreview() { viewState.previewLinks = false; },
  resetZoom: () => canvas.resetZoom(),
  useSelectTool: () => setTool('select'),
  pruneReferences: prunePdfReferences,
  render, refreshSearch: refreshTextSearch, drawSelection, refreshParagraph,
  renderOptions: (report, entry, index) => renderOptions(entry, index, report),
  openPdf: viewLocalPdf, download,
  feedback: message => feedback(message)
});
const {session, currentReport, previewChoices: recordPreviewChoices, recordRow: editorRecordRow, downloadProject,
  openNewReport, openVersions: openProjectVersions} = activeDocument;
const {history, change, commit, snapshot, restore, queueSave} = session;
const pagePreviews = pagePreview(refreshRecordPhotoPreview);
function renderOptions(entry: ScenePage, index: number, report: OutputReport = currentReport()) {
  return pagePreviews.options(report, entry, index, report === activeDocument.report ? recordPreviewChoices : undefined);
}

function graphicScope(container = layerContainer()) {
  return {owner: page(), items: layerItems(container), trail: location.groupTrail, master: inMasterStack()};
}
const feedback = (message: string) => { one('#feedback').textContent = message; };
const numeric = (value: number | string) => Number(Number(value).toFixed(6));
const displayNumber = (value: number | string) => Number(Number(value).toFixed(2));
const flowCommands = editorFlow({
  current: () => ({report: currentReport(), index: location.pageIndex, owner: page(), inDefinition: inDefinition()}),
  useSelectTool: () => { if (viewState.tool !== 'select') setTool('select'); },
  change,
  showLinks() {
    renderInspector();
    updateFlowOverlay();
  },
  refreshParagraph,
  selectPage(index, entry) {
    location.pageIndex = index;
    location.groupTrail = [];
    selected = new Set([entry.id]);
  },
  select: entry => choose(entry.id, false),
  selectLinked: entry => { selected = new Set([entry.id]); },
  activatePage,
  showLayers: () => { location.tab = 'layers'; },
  selectWithinGroups(trail, entry) {
    location.groupTrail = trail;
    selected = new Set([entry.id]);
    render();
  },
  feedback
});
const canvas = canvasViewport({viewport, stage, paper, activeSurface, facingPaper, facingSurface, facingLabel,
  zoomLabel: one('#zoom-label')}, {
  sizing: () => ({
    owner: page(), unit: rulerUnit, layoutGuides: viewState.layoutGuides,
    editableRulers: !inDefinition() && !location.groupTrail.length && !viewState.previewLinks
  }),
  blocked: () => Boolean(canvasGestures.drag || guideGesture.active),
  item, layerHeight, selection: selectedItems,
  resized() {
    renderAlignmentGuides();
    positionLineEditor();
  },
  repaint: drawSelection
});
const {zoomBy, fitSelection, localBounds, bounds, layerBounds, editingScale} = canvas;

function currentDrawing() {
  const drawing = canvas.model;
  if (!drawing) throw Error('Open a page first.');
  return drawing;
}

const canvasView = canvasNavigation({
  viewport,
  handButton: one('#hand-tool'),
  available: () => Boolean(activeDocument.report && canvas.model && !canvasGestures.drag && !guideGesture.active && !photoCrop.draft?.pan),
  zoomBy
});

const rulerControl = one<HTMLSelectElement>('#ruler-unit');
rulerControl.addEventListener('change', () => {
  const unit = rulerControl.value;
  if (isRulerUnit(unit)) { rulerUnit = unit; render(); }
});
window.addEventListener('resize', () => {
  if (!activeDocument.report) return;
  canvas.resize();
  drawSelection();
});
facingLabel.addEventListener('click', () => {
  if (canvas.facing) activatePage(canvas.facing.index, {focusPage: true});
});
viewport.addEventListener('scroll', positionLineEditor);
stage.addEventListener('pointermove', flowOverlay.move);
const openReadingOrder = readingOrderEditor({
  current: () => activeDocument.report ? {report: currentReport(), owner: page(), revision: history.revision} : null,
  change,
  show: detail => one('folio-reading-order').dispatchEvent(new CustomEvent('folio-reading-order-open', {detail}))
});

const openWatermark = watermarkEditor({
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), container: layerContainer(), layers: layerItems(), height: activeHeight(),
    allowAll: !inDefinition() && !activeGroup(), revision: history.revision
  } : null,
  change,
  select: id => {selected = new Set([id]);},
  show: detail => one('folio-watermark').dispatchEvent(new CustomEvent('folio-watermark-open', {detail}))
});

function render() { repaintEditor(); }

function presentPdfReference() {
  const reference = inDefinition() ? null : pdfReferences.get(page().id);
  if (!inDefinition()) {
    const {root, alignmentGuides} = currentDrawing();
    pdfReferences.paint(page(), root, alignmentGuides);
  }
  if (canvas.facing) pdfReferences.paint(canvas.facing.entry, canvas.facing.model.root, canvas.facing.model.overlay);
  referenceBar.dispatchEvent(new CustomEvent('folio-pdf-reference-state', {
    detail: reference ? {label: reference.label, shown: reference.shown, opacity: reference.opacity} : null
  }));
}

function prunePdfReferences() {
  retainPdfReferences(pdfReferences, currentReport(), history.undoSnapshots);
}

const useReferenceTool = pdfReferenceTools({
  references: pdfReferences,
  current: () => activeDocument.report && !inDefinition() ? {
    report: currentReport(), container: layerContainer(), page: page(), entries: selectedItems()
  } : null,
  openSource: viewLocalPdf,
  layerHeight,
  paragraphColor: (entry, color) => updateParagraphProperty(currentReport(), entry, 'color', color, refreshParagraph),
  change,
  presentReference: presentPdfReference,
  sample: detail => referenceBar.dispatchEvent(new CustomEvent('folio-pdf-sample-color', {detail})),
  focusCanvas: () => viewport.focus(),
  feedback
});
on<Parameters<typeof useReferenceTool>[0]>(referenceBar, 'folio-pdf-reference-command', (detail) => useReferenceTool(detail));

function showMarginDraft(owner: ScenePage, layout?: PageLayout) {
  const master = currentReport().masters.find(candidate => candidate.id === owner.masterId);
  paintMarginDraft(activeSurface, currentDrawing(), owner, layout, master, canvas.scale);
}

function activeGuide() {
  return !location.groupTrail.length && page().guides?.find(guide => guide.id === location.activeGuideId);
}

function pageColumnEdges(owner: ScenePage, master: ScenePage | undefined = currentReport().masters.find(candidate => candidate.id === owner.masterId)) {
  return viewState.layoutGuides ? columnGridEdges(columnGridGeometry(owner, master)) : [];
}

function snapReferences(owner: ScenePage, master: ScenePage | undefined, view: Rect): SnapGuide[] {
  return [...visibleAlignmentGuides(owner, master, view),
    ...pageColumnEdges(owner, master).map(position => ({axis: 'x' as const, position}))];
}

function renderAlignmentGuides() {
  if (!canvas.model?.alignmentGuides) return;
  const owner = page();
  const master = currentReport().masters.find(candidate => candidate.id === owner.masterId);
  const editable = !location.groupTrail.length && !viewState.previewLinks && viewState.tool === 'select';
  paintCanvasGuides(activeSurface, canvas.model, owner, master, canvas.scale, viewState.layoutGuides, editable, location.activeGuideId, guideGesture.draft);
}

function selectGuide(id: string) {
  location.activeGuideId = id;
  selected.clear();
  renderNav();
  renderInspector();
  drawSelection();
  renderAlignmentGuides();
}

function addGuide(axis: AlignmentGuide['axis'], position: number) {
  const owner = page();
  if ((owner.guides?.length ?? 0) >= maxGuides) {
    feedback('This page or reusable artwork supports up to 64 guides.');
    return;
  }
  const guide = {id: crypto.randomUUID(), axis, position: numeric(position)};
  viewState.layoutGuides = true;
  change(() => {
    (owner.guides ??= []).push(guide);
    location.activeGuideId = guide.id;
    selected.clear();
  }, 'Guide added');
}

function removeGuide(guide: AlignmentGuide) {
  const owner = page();
  change(() => {
    owner.guides = owner.guides?.filter(candidate => candidate.id !== guide.id);
    location.activeGuideId = null;
  }, 'Guide removed');
}

function updateGuide(guide: AlignmentGuide, position: number) {
  if (guide.position === position) {selectGuide(guide.id); return;}
  change(() => {
    guide.position = position;
    location.activeGuideId = guide.id;
    selected.clear();
  }, 'Guide moved');
}

const setup = pageSetup({
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), selection: selectedItems(),
    inGroup: Boolean(activeGroup()), inMaster: inMaster(), inGraphic: inGraphic(),
    blocked: Boolean(photoCrop.draft || activeGuide())
  } : null,
  change,
  unit: () => rulerUnit,
  showGuides: () => {viewState.layoutGuides = true;},
  refreshParagraph,
  clearSelection() {
    location.activeGuideId = null;
    selected.clear();
  },
  marginSelected: () => choose(null, false),
  layoutError: detail => pageLayoutPanel.dispatchEvent(new CustomEvent('folio-page-layout-error', {detail})),
  columnError(message) {
    feedback(message);
    columnGridPanel.dispatchEvent(new CustomEvent('folio-column-grid-state', {detail: setup.columnState()}));
  }
});

const guideGesture = guideGestures({
  stage, paper, activeSurface, page,
  revision: () => history.revision,
  available: () => !!activeDocument.report && !location.groupTrail.length && !viewState.previewLinks && !canvasGestures.drag && !photoCrop.draft,
  screenMatrix: () => currentDrawing().root.getScreenCTM(),
  showGuides: () => viewState.layoutGuides, nearest,
  paintMargin: showMarginDraft, paintGuides: renderAlignmentGuides,
  selectGuide, addGuide, updateGuide, removeGuide, finishMargin: setup.finishMargin
});

on<Parameters<typeof setup.editBackground>[0]>(pageBackgroundPanel, 'folio-page-background-change', (detail) => setup.editBackground(detail));
on<Parameters<typeof setup.editLayout>[0]>(pageLayoutPanel, 'folio-page-layout-edit', (detail) => setup.editLayout(detail));
on<Parameters<typeof setup.editColumns>[0]>(columnGridPanel, 'folio-column-grid-edit', (detail) => setup.editColumns(detail));
on<Parameters<typeof setup.editBaseline>[0]>(baselineGridPanel, 'folio-baseline-grid-edit', (detail) => setup.editBaseline(detail));

const navigator = navigatorModel((entry, index, master) =>
  renderPage(master ? {...entry, items: masterDrawingOrder(entry.items)} : entry, renderOptions(entry, index)).root);

function renderNav() {
  if (!activeDocument.report) return;
  const state = navigator.present(activeDocument.report, {tab: location.tab, pageIndex: location.pageIndex, masterId: location.activeMasterId, inGraphic: inGraphic(),
    inGroup: Boolean(location.groupTrail.length), masterStack: inMasterStack(), items: location.tab === 'layers' ? layerItems() : [], selected});
  one('#folio-navigator').dispatchEvent(new CustomEvent('folio-navigator-state', {detail: state}));
}

const graphicsEditor = graphicSession({
  current: () => ({report: currentReport(), scope: graphicScope(), container: layerContainer(), trail: location.graphicTrail,
    inMaster: location.activeMasterId !== null, revision: history.revision, blocked: Boolean(photoCrop.draft || activeGuide())}),
  selection: selectedItems,
  bounds,
  activeHeight,
  layer: item,
  change,
  replaceLayers: setLayerItems,
  select: entry => { selected = new Set([entry.id]); },
  add: addObject,
  showScope(trail, groups, view, entering) {
    if (entering) location.activeGuideId = null;
    location.graphicTrail = trail;
    location.groupTrail = groups;
    flowCommands.clear();
    location.tab = view;
    selected.clear();
    setTool('select');
    render();
    if (entering) viewport.scrollTo(0, 0);
  },
  preview: graphic => renderPage(graphic, renderOptions(graphic, location.pageIndex)).root,
  openLibrary: detail => one('folio-graphic-library').dispatchEvent(new CustomEvent('folio-graphic-library-open', {detail})),
  closeLibrary: () => one<HTMLDialogElement>('#graphic-library').close(),
  libraryOpen: () => one<HTMLDialogElement>('#graphic-library').open,
  openField: detail => one('folio-data-field').dispatchEvent(new CustomEvent('folio-data-field-open', {detail})),
  useSelectTool: () => setTool('select'),
  feedback
});
on<Parameters<typeof graphicsEditor.importSvg>[0]>(one('folio-svg-import'), 'folio-svg-import', (detail) => { void graphicsEditor.importSvg(detail); });

function addPageField() {
  const {width} = page(), height = activeHeight();
  const inset = Math.min(36, width / 5);
  const entry: SceneLayer = newItem('text', 'Page field', [
    cmd('rgb', parseColor('#192940')), cmd('text', [0, width - inset, Math.min(30, height / 5), 11, 0], '')
  ]);
  entry.pageField = {kind: 'number', alignment: 'right', prefix: '', suffix: ''};
  addObject(entry);
}

function addContents() {
  if (inDefinition() || activeGroup()) return;
  const area = safeArea(page());
  const entry: SceneLayer = newItem('contents', 'Table of contents', []);
  entry.contents = {...area, font: 0, size: 12, leading: 22, maxLevel: 3, color: '#192940', leaders: true};
  addObject(entry);
}

on<{id: string; key: string; value: number | string | boolean}>(contentsPanel, 'folio-contents-edit', ({id, key, value}) => {
  const entry = selectedItems().find(layer => layer.id === id && !layer.locked && layer.contents);
  if (!entry || !['width', 'height', 'font', 'size', 'leading', 'maxLevel', 'color', 'leaders'].includes(key)) return;
  const updated = {...entry.contents, [key]: value};
  if (!validContents(updated, builtInCount + currentReport().fonts.length)) return;
  change(() => { entry.contents = updated; }, 'Table of contents updated');
});

const selection = selectionSession({
  selection: () => selected,
  drawing: () => canvas.model,
  clearCrop() {
    if (photoCrop.draft) closePhotoCrop(false);
  },
  clearGuide() {
    const cleared = location.activeGuideId != null;
    location.activeGuideId = null;
    return cleared;
  },
  reveal: navigation.reveal,
  updateSelection(clearedGuide) {
    if (location.tab === 'layers') renderNav();
    renderInspector();
    drawSelection();
    if (clearedGuide) renderAlignmentGuides();
  },
  render,
  save: queueSave
});
const {choose, clearMatch: clearTextMatch, reveal: revealReportObject} = selection;

const openTextSearch = findSession({
  current: () => activeDocument.report ? {report: currentReport(), revision: history.revision} : null,
  reveal: revealReportObject,
  clear: clearTextMatch,
  change, refreshParagraph,
  show: detail => searchPanel.dispatchEvent(new CustomEvent('folio-document-search-open', {detail}))
});

function locateFlowFrame({index, item: entry}: {index: number; item: SceneLayer}) {
  flowCommands.reveal(index, entry);
  const node = currentDrawing().nodes.get(entry.id)?.outer;
  node?.scrollIntoView({block: 'nearest', inline: 'nearest'});
  paper.tabIndex = -1;
  paper.focus({preventScroll: true});
}

function updateFlowOverlay() {
  const gesture = canvasGestures.drag;
  const visible = (viewState.showFrameFlow || flowCommands.pending) && !inDefinition() && viewState.tool === 'select' && !viewState.previewLinks && !(gesture?.type === 'move' && gesture.transferPreview);
  refreshFlowOverlay(visible ? () => {
    const drawings = new Map<number, ReturnType<typeof renderPage>>([[location.pageIndex, currentDrawing()]]);
    if (canvas.facing) drawings.set(canvas.facing.index, canvas.facing.model);
    return {pages: currentReport().pages, drawings, selected: selectedItems(), source: flowCommands.pending, enabled: viewState.showFrameFlow};
  } : null);
}

function drawSelection(guides?: Parameters<typeof paintSelectionOverlay>[0]['guides'] | null) {
  const drawing = canvas.model;
  if (!drawing) return;
  one<HTMLButtonElement>('[data-action=zoom-selection]').disabled = ![...selected].some(id => drawing.nodes.has(id));
  updateFlowOverlay();
  paintSelectionOverlay({
    drawing, page: page(), tables: currentReport().tables, entries: selectedItems(), selectionSize: selected.size,
    tool: viewState.tool, scale: canvas.scale, flowVisible: viewState.showFrameFlow && !inDefinition() && !viewState.previewLinks && viewState.tool === 'select',
    previewLinks: viewState.previewLinks, arrangeKey: arrangement.key, inspectorPivot: transformInspector.pivot, pickedNode, match: selection.match, penPoints, penHover, guides: guides ?? undefined,
    layerHeight, maskPoints: pathsEditor.maskPoints, canResize: canResizeArtwork,
    repeat: repeatGrid.previewing ? repeatGrid.paint : undefined,
    crop: photoCrop.draft ? photoCrop.paint : undefined
  });
}

function presentPageProperties() {
  const detail = pageProperties({
    current: () => !selected.size && !inDefinition() && !activeGroup() && !photoCrop.draft && !activeGuide()
      ? {report: currentReport(), index: location.pageIndex} : null,
    change,
    selectPage: index => { location.pageIndex = index; },
    clearSelection: () => selected.clear(),
    openStyles: styleLibrary.open,
    openReadingOrder,
    openMaster: editMaster,
    addMaster,
    duplicate: () => addPage(true)
  });
  pagePropertiesPanel.dispatchEvent(new CustomEvent('folio-page-properties-state', {detail}));
}

function presentGuideInspector() {
  const detail = guideInspector(rulerUnit, {
    current: () => !photoCrop.draft && !activeGroup() && (activeGuide() || !selected.size) ? page() : null,
    active: () => activeGuide() || undefined,
    add: addGuide,
    select(id) {
      viewState.layoutGuides = true;
      location.activeGuideId = id;
      selected.clear();
      render();
    },
    update: updateGuide,
    remove: removeGuide
  });
  guideInspectorPanel.dispatchEvent(new CustomEvent('folio-guide-inspector-state', {detail}));
}

const captions = captionEditor({
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), items: layerItems(), selection: selectedItems(),
    trail: location.groupTrail, master: inMasterStack(), blocked: Boolean(photoCrop.draft || activeGuide())
  } : null,
  choose: id => choose(id, false),
  select: id => {selected = new Set([id]);},
  focusCaption: focusParagraphSource,
  change, feedback
});
on<Parameters<typeof captions.edit>[0]>(captionPanel, 'folio-caption-edit', (detail) => captions.edit(detail));

function renderInspector() { repaintInspector(); }

function inspectorScope() {
  const group = activeGroup();
  if (group) return {kind: 'group' as const, owner: group};
  const graphic = activeGraphic();
  if (graphic) return {kind: 'graphic' as const, owner: graphic};
  const master = activeMaster();
  return master ? {kind: 'master' as const, owner: master} : null;
}

on<{id: string; command: DetailCommand}>(inspectorDetailsPanel, 'folio-inspector-details-edit', ({id, command}) => {
  if (photoCrop.draft || activeGuide() || canvasGestures.drag) return;
  const entries = selectedItems();
  if (entries.length === 0) {
    const scope = inspectorScope();
    if (!scope || scope.owner.id !== id) return;
    if (command.type === 'back') {
      if (scope.kind === 'group') exitGroup();
      else if (scope.kind === 'graphic') graphicsEditor.leave();
      else returnToPage();
    } else if (command.type === 'delete-master' && scope.kind === 'master') deleteMaster(scope.owner);
    else if (command.type === 'rename' && scope.kind !== 'group') {
      const name = renameDefinition(currentReport(), {kind: scope.kind, id, name: scope.owner.name}, command.value);
      change(() => { scope.owner.name = name; }, scope.kind === 'graphic' ? 'Graphic renamed' : undefined);
    }
    return;
  }
  const [entry] = entries;
  if (entries.length !== 1 || entry.id !== id || entry.locked) return;
  if (command.type === 'edit-graphic' || command.type === 'detach-graphic') {
    const graphic = currentReport().graphics.find(component => component.id === entry.graphicId);
    if (!graphic) return;
    if (command.type === 'edit-graphic') graphicsEditor.enter(graphic.id);
    else graphicsEditor.detach(entry, graphic);
    return;
  }
  if (command.type === 'rename') return;
  const plan = planBasicAppearance(entry, command, layerHeight(entry));
  if (plan) change(plan.apply, plan.message);
});

on<{ids: string[]; command: SelectionCommand}>(selectionActionsPanel, 'folio-selection-command', ({ids, command}) => {
  const entries = selectedItems();
  if (photoCrop.draft || activeGuide() || canvasGestures.drag || entries.length !== ids.length || entries.some((entry, index) => entry.id !== ids[index])) return;
  const choices = selectionActions(currentReport(), entries, {width: page().width, height: activeHeight()});
  if (!choices) return;
  switch (command.type) {
    case 'group': if (choices.multiple) arrangement.group(); break;
    case 'duplicate': editSelection.duplicate(); break;
    case 'edit-watermark': if (choices.canEditWatermark) openWatermark(entries[0]); break;
    case 'delete': editSelection.remove(); break;
    case 'combine': if (choices.canCombine) arrangement.combine(); break;
    case 'photo-mask': if (choices.canMask) pathsEditor.maskSelection(); break;
    case 'create-graphic': if (choices.canMakeGraphic) graphicsEditor.create(entries); break;
    case 'edit-group': if (choices.canEditGroup) editGroup(entries[0]); break;
    case 'ungroup': if (choices.canUngroup) arrangement.ungroup(entries[0]); break;
    case 'order':
      if (choices.canOrder && layerMoves.some(move => move.move === command.move)) moveLayers(command.move);
      break;
    case 'style':
      if (choices.styles) styleLibrary.applyToSelection(entries, command.id);
      break;
  }
});

on<{id: string; command: Parameters<typeof planLayerPropertyEdit>[2]}>(layerPropertiesPanel, 'folio-layer-properties-edit', ({id, command}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || canvasGestures.drag) return;
  const plan = planLayerPropertyEdit(entry, currentReport().pages, command, () => canvas.model?.nodes.get(id)?.outer.getBBox());
  if (!plan) return;
  if ('error' in plan) feedback(plan.error);
  else change(plan.apply, plan.message);
});

const transformInspector = objectInspector({
  current: () => activeDocument.report ? {
    report: currentReport(), items: layerItems(), selection: selectedItems(), master: inMasterStack(),
    blocked: Boolean(photoCrop.draft || activeGuide())
  } : null,
  localBounds, bounds,
  painted: id => Boolean(canvas.model?.nodes.has(id)),
  change, refreshParagraph,
  present: detail => objectPanel.dispatchEvent(new CustomEvent('folio-object-state', {detail})),
  repaint: drawSelection
});
on<Parameters<typeof transformInspector.setPivot>[0]>(objectPanel, 'folio-object-pivot', (detail) => transformInspector.setPivot(detail));
on<Parameters<typeof transformInspector.edit>[0]>(objectPanel, 'folio-object-edit', (detail) => transformInspector.edit(detail));

const records = recordEditor({
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), selection: selectedItems(), inDefinition: inDefinition(), inGroup: Boolean(activeGroup()),
    cropping: Boolean(photoCrop.draft), guiding: Boolean(activeGuide()), dragging: Boolean(canvasGestures.drag), guideDragging: guideGesture.active
  } : null,
  choices: recordPreviewChoices, change, feedback, clearTextMatch, refreshTextSearch, render
});

on<Parameters<typeof records.selectPreview>[0]>(recordPreviewBar, 'folio-record-preview-edit', (detail) => records.selectPreview(detail));
on<Parameters<typeof records.editPhoto>[0]>(recordPhotoPanel, 'folio-record-photo-edit', (detail) => records.editPhoto(detail));
on<Parameters<typeof records.editRepeat>[0]>(pageRepeatPanel, 'folio-page-repeat-edit', (detail) => records.editRepeat(detail));
on<Parameters<typeof records.editVisibility>[0]>(visibilityPanel, 'folio-visibility-edit', (detail) => records.editVisibility(detail));

function refreshRecordPhotoPreview() {
  if (activeDocument.report && !canvasGestures.drag && !guideGesture.active && !photoCrop.draft && !pageTextDialog.open) render();
}

const tablesEditor = tableEditor({
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), layers: layerItems(), selection: selectedItems(),
    blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(canvasGestures.drag)
  } : null,
  change, feedback,
  select: id => {selected = new Set([id]);},
  next: flowCommands.nextTable,
  showSheet: detail => one('folio-table-sheet').dispatchEvent(new CustomEvent('folio-table-sheet-open', {detail})),
  highlightsSaved: () => tableHighlightsPanel.dispatchEvent(new Event('folio-table-highlights-saved'))
});

on<Parameters<typeof tablesEditor.frame>[0]>(tableFramePanel, 'folio-table-frame-edit', (detail) => tablesEditor.frame(detail));
on<Parameters<typeof tablesEditor.print>[0]>(tablePrintPanel, 'folio-table-print-edit', (detail) => tablesEditor.print(detail));
on<Parameters<typeof tablesEditor.highlights>[0]>(tableHighlightsPanel, 'folio-table-highlights-edit', (detail) => tablesEditor.highlights(detail));
on<Parameters<typeof tablesEditor.columnFormat>[0]>(tableColumnFormatPanel, 'folio-table-column-format-edit', (detail) => tablesEditor.columnFormat(detail));

const arrangement = arrangementSession({
  current: () => activeDocument.report && canvas.model ? {
    items: layerItems(), selected, owner: page(), inGroup: Boolean(activeGroup()), master: inMasterStack(),
    blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(canvasGestures.drag)
  } : null,
  painted: id => Boolean(canvas.model?.nodes.has(id)), bounds, geometry: transformInspector.geometry,
  canResize: canResizeArtwork, layerHeight,
  refresh: refreshParagraph,
  replace(items, entries) {
    setLayerItems(items);
    selected = new Set(entries.map(entry => entry.id));
  },
  change, feedback, repaint: drawSelection
});

const repeatGrid = repeatGridSession({
  current: () => activeDocument.report && canvas.model ? {
    report: currentReport(), owner: page(), container: layerContainer(), layers: layerItems(), trail: location.groupTrail,
    selection: selectedItems(), selected, drawing: canvas.model, revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || canvasGestures.drag || guideGesture.active)
  } : null,
  bounds,
  show: detail => one('folio-repeat-grid').dispatchEvent(new CustomEvent('folio-repeat-grid-open', {detail})),
  paste: (items, settings) => paste(items, settings),
  repaint: drawSelection
});

on<Parameters<typeof arrangement.setKey>[0]>(arrangePanel, 'folio-arrange-key', (detail) => arrangement.setKey(detail));
on<{action: Parameters<typeof arrangement.arrange>[0]; reference: Parameters<typeof arrangement.arrange>[1]; key: Parameters<typeof arrangement.arrange>[2]}>(arrangePanel, 'folio-arrange-command', ({action, reference, key}) =>
  arrangement.arrange(action, reference, key));
on<{axis: Parameters<typeof arrangement.match>[0]; key: Parameters<typeof arrangement.match>[1]; proportional: Parameters<typeof arrangement.match>[2]}>(arrangePanel, 'folio-match-size', ({axis, key, proportional}) =>
  arrangement.match(axis, key, proportional));
arrangePanel.addEventListener('folio-arrange-repeat', repeatGrid.open);

function refreshParagraph(entry: SceneLayer, owner: ScenePage = page()) {
  const height = owner === page() && layerItems().includes(entry) ? layerHeight(entry) : drawingHeight(entry, owner);
  refreshCanvasParagraph(currentReport(), entry, owner, height);
}

function presentPhotoCrop(state: ReturnType<ReturnType<typeof photoEditSession>['panelState']>['crop']) {
  one('folio-photo-crop').dispatchEvent(new CustomEvent('folio-photo-crop-state', {detail: state}));
}

const photoCrop = photoEditSession({
  paper,
  current: () => activeDocument.report && canvas.model ? {
    report: currentReport(), owner: page(), selection: selectedItems(), drawing: canvas.model, revision: history.revision,
    inDefinition: inDefinition(), inGroup: Boolean(activeGroup()), previewLinks: viewState.previewLinks,
    dragging: Boolean(canvasGestures.drag), guideActive: guideGesture.active, guideSelected: Boolean(activeGuide())
  } : null,
  layer: item,
  layerHeight,
  recordRow: editorRecordRow,
  refreshPhoto: refreshRecordPhotoPreview,
  prepareCrop() {
    setTool('select');
    if (viewState.previewLinks) {
      viewState.previewLinks = false;
      render();
    }
    flowCommands.clear();
  },
  change,
  render,
  repaintSelection: drawSelection,
  showCropInspector() {
    renderInspector();
    one('#properties').scrollTop = 0;
  },
  presentCrop: presentPhotoCrop,
  showLayoutGuides: () => { viewState.layoutGuides = true; },
  focusViewport: () => viewport.focus({preventScroll: true}),
  feedback
});
const {open: openPhotoCrop, clear: clearPhotoCrop, close: closePhotoCrop,
  beginPan: beginCropPan, endPan: finishCropPan, movePan: moveCropPan} = photoCrop;
on<Parameters<typeof photoCrop.place>[0]>(one('folio-photo-placement'), 'folio-photo-placement-edit', (detail) => photoCrop.place(detail));
on<Parameters<typeof photoCrop.edit>[0]>(one('folio-photo-crop'), 'folio-photo-crop-edit', (detail) => photoCrop.edit(detail));

const styleLibrary = paragraphStyleSession({
  current: () => activeDocument.report, change, refreshParagraph,
  show: detail => one('folio-paragraph-styles').dispatchEvent(new CustomEvent('folio-paragraph-styles-open', {detail}))
});

function focusParagraphSource(id: string) {
  paragraphInspectorPanel.dispatchEvent(new CustomEvent('folio-paragraph-inspector-focus', {detail: id}));
}

const paragraphEditor = paragraphEditorCommands({
  current: () => activeDocument.report ? {report: currentReport(), owner: page(), selection: selectedItems(), revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || canvasGestures.drag), inDefinition: inDefinition()} : null,
  layer: item,
  screen(id) {
    const root = canvas.model?.root.getScreenCTM(), layer = canvas.model?.nodes.get(id)?.outer.getScreenCTM();
    return root && layer ? {root, layer} : null;
  },
  layerHeight,
  refresh: refreshParagraph,
  change,
  recordRow: editorRecordRow,
  openField: detail => one('folio-data-field').dispatchEvent(new CustomEvent('folio-data-field-open', {detail})),
  openTable: tablesEditor.openSheet,
  openPageEditor: editOnPage,
  showStyles: styleLibrary.open,
  saveStyle: styleLibrary.createFrom,
  flow: flowCommands.step,
  focusCanvas: () => paper.focus({preventScroll: true}),
  feedback
});
on<{id: Parameters<typeof paragraphEditor.edit>[0]; command: Parameters<typeof paragraphEditor.edit>[1]}>(paragraphInspectorPanel, 'folio-paragraph-inspector-edit', ({id, command}) => paragraphEditor.edit(id, command));
on<{id: Parameters<typeof paragraphEditor.grow>[0]}>(textFitPanel, 'folio-grow-paragraph', ({id}) => paragraphEditor.grow(id));
on<{id: Parameters<typeof paragraphEditor.fit>[0]; minimum: Parameters<typeof paragraphEditor.fit>[1]}>(textFitPanel, 'folio-text-fit-command', ({id, minimum}) => paragraphEditor.fit(id, minimum));
on<{id: Parameters<typeof paragraphEditor.protect>[0]; enabled: Parameters<typeof paragraphEditor.protect>[1]}>(textFitPanel, 'folio-paragraph-protection-command', ({id, enabled}) => paragraphEditor.protect(id, enabled));
on<{id: Parameters<typeof paragraphEditor.measure>[0]; property: Parameters<typeof paragraphEditor.measure>[1]; value: Parameters<typeof paragraphEditor.measure>[2]}>(textFitPanel, 'folio-typography-measure-command', ({id, property, value}) => paragraphEditor.measure(id, property, value));
on<{id: Parameters<typeof paragraphEditor.toggle>[0]; setting: Parameters<typeof paragraphEditor.toggle>[1]; enabled: Parameters<typeof paragraphEditor.toggle>[2]}>(textFitPanel, 'folio-typography-command', ({id, setting, enabled}) => paragraphEditor.toggle(id, setting, enabled));

on<{id: string; command: LineTypographyCommand}>(lineTypographyPanel, 'folio-line-typography-edit', ({id, command}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || canvasGestures.drag) return;
  if (command.type === 'edit-on-page') {
    if (editableLine(entry)) editLineOnPage(entry);
    return;
  }
  const plan = planLineTypography(entry, command, layerHeight(entry), page().width);
  if (!plan) return;
  if ('error' in plan) feedback(plan.error);
  else change(plan.apply, plan.message);
});

const textEditor = canvasTextEditor({
  current: () => ({report: currentReport(), revision: history.revision}),
  snapshot,
  refreshParagraph,
  preview() {
    reflowText(currentReport(), editorRecordRow);
    render();
  },
  restore(before) {
    activeDocument.replace(before.scene);
    reflowText(currentReport(), editorRecordRow);
    refreshTextSearch();
    render();
  },
  render, change, commit, feedback
});

function editLineOnPage(entry: SceneLayer) {
  const detail = textEditor.line(entry, currentDrawing().nodes.get(entry.id)?.outer);
  if (!detail) return;
  currentDrawing().overlay.replaceChildren();
  one('folio-line-editor').dispatchEvent(new CustomEvent('folio-line-editor-open', {detail}));
}

function positionLineEditor() {
  if (lineDialog.open) one('folio-line-editor').dispatchEvent(new Event('folio-line-editor-position'));
}

function editOnPage(entry: SceneLayer) {
  const detail = textEditor.paragraph(entry, currentDrawing().nodes.get(entry.id)?.outer, localBounds(entry.id));
  if (detail) one('folio-page-text-editor').dispatchEvent(new CustomEvent('folio-page-text-editor-open', {detail}));
}

const chartPanels = chartPanelCommands({
  selection: selectedItems,
  tables: () => currentReport().tables,
  blocked: includeDrag => Boolean(activeGuide() || photoCrop.draft || (includeDrag && canvasGestures.drag)),
  change,
  openTable: tablesEditor.openSheet,
  drawRange() {
    flowCommands.clear();
    setTool('chart-range');
    feedback('Drag across the dates or categories to highlight them.');
  },
  feedback
});
on<{id: Parameters<typeof chartPanels.table>[0]; table: Parameters<typeof chartPanels.table>[1]}>(chartTablePanel, 'folio-chart-table-edit', ({id, table}) => chartPanels.table(id, table));
on<{id: Parameters<typeof chartPanels.marks>[0]; plot: Parameters<typeof chartPanels.marks>[1]; total: Parameters<typeof chartPanels.marks>[2]}>(markPlotPanel, 'folio-mark-plot-edit', ({id, plot, total}) => chartPanels.marks(id, plot, total));
on<{id: string} & Parameters<typeof chartPanels.line>[1]>(linePlotPanel, 'folio-line-plot-edit', ({id, ...edit}) => chartPanels.line(id, edit));
on<{id: Parameters<typeof chartPanels.legend>[0]; placement: Parameters<typeof chartPanels.legend>[1]}>(chartScalePanel, 'folio-chart-legend-edit', ({id, placement}) => chartPanels.legend(id, placement));
on<{id: string} & Parameters<typeof chartPanels.scale>[1]>(chartScalePanel, 'folio-chart-scale-edit', ({id, ...edit}) => chartPanels.scale(id, edit));
on<{id: Parameters<typeof chartPanels.inspector>[0]; command: Parameters<typeof chartPanels.inspector>[1]}>(chartInspectorPanel, 'folio-chart-inspector-edit', ({id, command}) => chartPanels.inspector(id, command));
on<{id: Parameters<typeof chartPanels.appearance>[0]; command: Parameters<typeof chartPanels.appearance>[1]}>(chartAppearancePanel, 'folio-chart-appearance-edit', ({id, command}) => chartPanels.appearance(id, command));

const sampleEditor = sampleReportEditor({
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), pageIndex: location.pageIndex, items: layerItems(), selection: selectedItems(),
    trail: location.groupTrail, inDefinition: inDefinition(),
    blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(canvasGestures.drag)
  } : null,
  select: entry => {selected = new Set([entry.id]);},
  selectPage: index => {location.pageIndex = index;},
  add: addObject,
  change, feedback, bounds, layerHeight,
  openTable: tablesEditor.openSheet,
  reveal: flowCommands.reveal
});
on<Parameters<typeof sampleEditor.results>[0]>(specimenResultsPanel, 'folio-specimen-results-edit', (detail) => sampleEditor.results(detail));
on<Parameters<typeof sampleEditor.specimen>[0]>(specimenInspectorPanel, 'folio-specimen-inspector-edit', (detail) => sampleEditor.specimen(detail));
on<Parameters<typeof sampleEditor.lease>[0]>(leaseInspectorPanel, 'folio-lease-inspector-edit', (detail) => sampleEditor.lease(detail));
on<Parameters<typeof sampleEditor.presentation>[0]>(leasePresentation, 'folio-lease-presentation', (detail) => sampleEditor.presentation(detail));
on<Parameters<typeof sampleEditor.figure>[0]>(sampleFigurePanel, 'folio-sample-figure-edit', (detail) => sampleEditor.figure(detail));

function finishPen(closed: boolean) {
  const entry = completePenPath(penPoints, closed, activeHeight());
  if (!entry) {
    feedback(closed ? 'Place at least three points for a closed shape.' : 'Place at least two points.');
    return;
  }
  penPoints = []; penHover = null;
  addObject(entry);
}
on<{entryId: string} & Parameters<typeof graphicsEditor.editSlot>[1]>(graphicSlotsPanel, 'folio-graphic-slots-edit', ({entryId, ...edit}) => graphicsEditor.editSlot(entryId, edit));

const appearanceClipboard = appearanceSession({
  current: () => activeDocument.report ? {
    report: currentReport(), container: layerContainer(), selection: selectedItems(), revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || canvasGestures.drag || guideGesture.active)
  } : null,
  change, feedback, layerHeight, refreshParagraph,
  present: detail => one('folio-appearance-clipboard').dispatchEvent(new CustomEvent('folio-appearance-state', {detail}))
});

const pathsEditor = vectorEditor({
  current: () => ({report: currentReport(), owner: page(), selection: selectedItems(), root: currentDrawing().root,
    tool: viewState.tool, picked: pickedNode, blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(canvasGestures.drag)}),
  layerHeight,
  layerItems,
  replaceLayers(items, entry) {
    setLayerItems(items);
    selected = new Set([entry.id]);
  },
  useTool: setTool,
  pick: point => { pickedNode = point; },
  repaintInspector() {
    renderInspector();
    drawSelection();
  },
  change,
  feedback
});
on<{command: Parameters<typeof pathsEditor.shapeStyle>[0]; value: Parameters<typeof pathsEditor.shapeStyle>[1]}>(shapeStylePanel, 'folio-shape-style-edit', ({command, value}) => pathsEditor.shapeStyle(command, value));
on<{id: Parameters<typeof pathsEditor.editFade>[0]; changes: Parameters<typeof pathsEditor.editFade>[1]}>(one('folio-stacked-fade'), 'folio-stacked-fade-edit', ({id, changes}) => pathsEditor.editFade(id, changes));
on<{id: Parameters<typeof pathsEditor.editAppearance>[0]; command: Parameters<typeof pathsEditor.editAppearance>[1]}>(pathAppearancePanel, 'folio-path-appearance-edit', ({id, command}) => pathsEditor.editAppearance(id, command));
on<{id: Parameters<typeof pathsEditor.editGeometry>[0]; command: Parameters<typeof pathsEditor.editGeometry>[1]}>(one('folio-path-geometry'), 'folio-path-geometry-edit', ({id, command}) => pathsEditor.editGeometry(id, command));

function nearest(value: number) { return nearestRulerTick(value, rulerUnit); }
const align = (n: number) => viewState.snap && !location.groupTrail.length ? nearest(n) : n;

function canvasSnapReferences(owner: ScenePage, view: Rect) {
  return snapReferences(owner, currentReport().masters.find(entry => entry.id === owner.masterId), view);
}

function canvasDragOptions() {
  return {
    layoutGuides: viewState.layoutGuides, scale: canvas.scale, facing: viewState.previewLinks || location.groupTrail.length ? null : canvas.facing, facingPaper,
    snapToGrid: viewState.snap ? (viewState.grid && !location.groupTrail.length ? nearest : (value: number) => value) : null,
    snapReferences: viewState.layoutGuides ? canvasSnapReferences : null
  };
}

const canvasGestures = canvasGestureSession({
  paper, facingPaper, reflow: dragReflow, activatePage, drawSelection,
  available: () => Boolean(activeDocument.report),
  editRoot: () => currentDrawing().editRoot,
  facingPage: () => guideGesture.active ? undefined : canvas.facing?.index,
  previewLinks: () => viewState.previewLinks,
  crop: {
    active: () => Boolean(photoCrop.draft),
    pointerId: () => photoCrop.draft?.pan?.id,
    begin: beginCropPan, move: moveCropPan, end: finishCropPan
  },
  pen: {
    active: () => viewState.tool === 'pen',
    points: () => penPoints,
    hover: at => { penHover = at; }
  },
  pickNode(id, index) {
    pickedNode = {id, index};
    renderInspector();
  },
  overlay: () => currentDrawing().overlay,
  start: () => ({
    tool: viewState.tool, align, editingScale, page, scoped: !!location.groupTrail.length, inDefinition: inDefinition(),
    graphics: currentReport().graphics, tables: currentReport().tables, layoutGuides: viewState.layoutGuides,
    snapReferences: canvasSnapReferences,
    columnEdges: pageColumnEdges, layers: layerItems, layerBounds, localBounds, layer: item, selectedItems,
    selection: () => selected, choose, linkExistingFrame: flowCommands.link, snapshot, finishPen, inspectorPivot: transformInspector.pivot,
    editableMaskPoints: pathsEditor.maskPoints, addObject, useSelectTool: () => setTool('select'), feedback
  }),
  advance: () => ({
    ...canvasDragOptions(), drawing: currentDrawing(), align, editingScale, layerHeight,
    layers: layerItems, revisedMask: pathsEditor.reviseMask, drawSelection, updateFlowOverlay
  }),
  restoreScene(before) { activeDocument.replace(before.scene); },
  redraw() {
    render();
    refreshTextSearch();
  },
  finish: () => ({
    ...canvasDragOptions(), page, layers: layerItems, layerBounds, align, editingScale, activeHeight,
    transfer(index, selection) {
      location.pageIndex = index;
      selected = selection;
    },
    restore(before) {
      activeDocument.replace(before.scene);
      render();
      refreshTextSearch();
    },
    select(selection) {
      selected = selection;
      if (location.tab === 'layers') renderNav();
      renderInspector();
      drawSelection();
    },
    useSelectTool: () => setTool('select'), placeText, addObject, drawSelection, refreshParagraph,
    refreshTables() {
      reflowTables(currentReport());
      render();
    },
    commit, change, feedback
  })
});
paper.addEventListener('dblclick', event => {
  if (photoCrop.draft) return;
  const id = canvasHit(event);
  if (id) choose(id, false);
  const entry = id ? item(id) : undefined;
  if (entry?.tableFrame && !entry.locked) tablesEditor.openSheet(entry.tableFrame.tableId);
  else if (entry?.textBlock && !entry.locked) editOnPage(entry);
  else if (entry && editableLine(entry)) editLineOnPage(entry);
  else if (entry?.children) editGroup(entry);
  else if (entry?.kind === 'image') openPhotoCrop(entry);
  else one('#properties').querySelector('textarea')?.focus();
});

function placeText(at: Point, rect?: Rect, columnX?: number | null) {
  const block = {text: 'New text', x: rect?.x ?? columnX ?? align(at.x), baseline: align(at.y), width: rect?.width ?? 250,
    height: rect?.height ?? 105, size: 24, leading: 30, font: 0, color: 0x192940};
  if (rect) block.baseline = numeric(rect.y + block.baseline - textFrameBounds(block).y);
  const entry: SceneLayer = newItem('paragraph', 'New text', paragraphCommands(block, activeHeight()));
  entry.textBlock = block;
  addObject(entry);
  focusParagraphSource(entry.id);
}

function addObject(entry: SceneLayer) {
  change(() => {layerItems().push(entry); selected = new Set([entry.id]);}, 'Object added');
  setTool('select');
}

const openReportColors = reportColorSession({
  current: () => activeDocument.report ? {report: currentReport(), pageIndex: location.pageIndex, revision: history.revision} : null,
  thumbnail: (entry, index, colorOverrides) => renderPage(entry, {...renderOptions(entry, index), colorOverrides}).root,
  show: detail => one('folio-report-colors').dispatchEvent(new CustomEvent('folio-report-colors-open', {detail})),
  change
});

const paste = artworkPaste({
  current: () => activeDocument.report ? {
    report: currentReport(), projectId: activeDocument.id, owner: page(), container: layerContainer(), layers: layerItems(), trail: location.groupTrail,
    scope: inGraphic() ? 'graphic' : inMaster() ? 'master' : 'page'
  } : null,
  change,
  select: ids => {selected = new Set(ids);},
  feedback
});

const editSelection = selectionEditActions({
  current: () => activeDocument.report ? {report: currentReport(), projectId: activeDocument.id, items: layerItems(), selection: selectedItems(), selected} : null,
  paste, setLayers: setLayerItems, change,
  matrices: () => ({edit: canvas.model?.editRoot.getScreenCTM() ?? null, root: canvas.model?.root.getScreenCTM() ?? null})
});

function applyLayerOrder(next: SceneLayer[] | null, selection: ReadonlySet<string> = selected) {
  const owner = layerContainer();
  if (!next || next.every((entry, index) => entry === layerItems(owner)[index])) return;
  change(() => {
    setLayerItems(next, owner);
    selected = new Set(selection);
  }, 'Layer order changed');
}

function moveLayers(move: LayerMove, selection: ReadonlySet<string> = selected) {
  applyLayerOrder(orderLayers(layerItems(), selection, move, inMasterStack()), selection);
}

const layerGesture = layerGestures({
  nav,
  scope: () => activeDocument.report && location.tab === 'layers' ? {owner: layerContainer(), items: layerItems(), selected, master: inMasterStack()} : null,
  move: moveLayers,
  apply: applyLayerOrder
});

const navigate = navigatorCommands({
  available: () => Boolean(activeDocument.report),
  tab(tab) {
    location.tab = tab;
    renderNav();
  },
  page: activatePage,
  master: editMaster,
  layer: item,
  editGroup,
  choose(layer, extend) {
    if (!flowCommands.link(layer, page())) choose(layer.id, extend);
  },
  change,
  gesture: layerGesture
});
on<Parameters<typeof navigate>[0]>(one('#folio-navigator'), 'folio-navigator-command', (detail) => navigate(detail));

const photos = photoAuthoring({
  current: () => activeDocument.report ? {
    report: currentReport(), container: layerContainer(), layers: layerItems(), selection: selectedItems(),
    height: activeHeight(), resolutionIndex: inDefinition() ? null : location.pageIndex, revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || canvasGestures.drag)
  } : null,
  node: id => canvas.model?.nodes.get(id),
  crop: openPhotoCrop,
  change, feedback,
  select: entry => {selected = new Set([entry.id]);},
  finishPlacement: () => setTool('select'),
  locateLibraryUse: revealReportObject,
  showLibrary: detail => one('folio-image-library').dispatchEvent(new CustomEvent('folio-image-library-open', {detail})),
  showResolution: detail => one('folio-photo-resolution').dispatchEvent(new CustomEvent('folio-photo-resolution-open', {detail})),
  dismissProof: proof.dismiss,
  activatePage,
  selectRecord: records.setPreview,
  reveal: revealReportObject
});
on<Parameters<typeof photos.edit>[0]>(photoInspectorPanel, 'folio-photo-inspector-action', (detail) => photos.edit(detail));
arrangePanel.addEventListener('folio-swap-photos', () => {void photos.swap();});

const openPdfSource = pdfSourceSession({
  current: () => activeDocument.report ? {report: currentReport(), id: activeDocument.id, page: page(), pageIndex: location.pageIndex,
    inDefinition: inDefinition(), inGroup: location.groupTrail.length > 0} : null,
  references: pdfReferences,
  openFile: proof.openFile,
  change,
  selectGroup(entry) {
    selected = new Set([entry.id]);
    location.tab = 'layers';
  },
  useSelectTool: () => setTool('select'),
  showTracingPage(index) {
    location.pageIndex = index;
    selected.clear();
    location.groupTrail = [];
    location.activeGuideId = null;
    location.tab = 'pages';
  },
  presentReference: presentPdfReference,
  feedback
});

function viewLocalPdf(file: File, sourceIndex?: number) {
  return openPdfSource(file, sourceIndex);
}

function download(blob: Blob, extension: string, title = currentReport().title, originalName?: string) {
  const anchor = document.createElement('a');
  const url = URL.createObjectURL(blob);
  anchor.href = url;
  anchor.download = originalName ?? ((title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'report') + extension);
  anchor.click();
  setTimeout(() => URL.revokeObjectURL(url), 1500);
}

const reportOutput = editorOutput({
  current: () => ({report: currentReport(), pageIndex: location.pageIndex}),
  openProof: proof.open,
  previewedRecord: records.previewed,
  setRecordPreview: records.setPreview,
  activatePage,
  revealObject: revealReportObject,
  focusCanvas() {
    paper.tabIndex = -1;
    paper.focus({preventScroll: true});
  },
  change,
  showReview: detail => preflightPanel.dispatchEvent(new CustomEvent('folio-preflight-open', {detail})),
  exportBusy: busy => { one<HTMLButtonElement>('[data-action=export]').disabled = busy; },
  download,
  feedback
});
const {show: showPreflight, run: runPreflight, openProof: openReportProof} = reportOutput;

function reviewExport(issues: ProofIssue[], output: OutputReport) {
  showPreflight('export', output, issues);
}

on<Parameters<typeof reportOutput.respond>[0]>(preflightPanel, 'folio-preflight-action', (detail) => reportOutput.respond(detail));
preflightDialog.addEventListener('close', () => {
  if (!preflightDialog.open) reportOutput.close();
});

const templateConnection = templateDataSession({
  current: () => ({report: currentReport(), page: page(), pageIndex: location.pageIndex, revision: history.revision, canPlace: !inDefinition() && !activeGroup()}),
  activatePage,
  revealObject: revealReportObject,
  replaceReport: activeDocument.replace,
  select: entry => { selected = new Set([entry.id]); },
  useSelectTool: () => setTool('select'),
  recordKey: owner => records.previewed(owner)?.key,
  change,
  openProof: proof.open,
  showPreflight,
  download
});
const templateData = {
  open(report: EditableProject) {
    one('folio-template-data').dispatchEvent(new CustomEvent('folio-template-open', {detail: templateConnection(report)}));
  },
  get active() { return one<HTMLDialogElement>('#template-data').open; }
};

const showFontLibrary = fontLibrarySession({
  current: () => activeDocument.report, change,
  show: detail => one('folio-font-library').dispatchEvent(new CustomEvent('folio-font-library-open', {detail}))
});

function cancelCanvasEdit() {
  canvasGestures.cancel();
  guideGesture.cancel();
}

function restoreHistory(direction: Parameters<typeof restore>[0]) {
  cancelCanvasEdit();
  restore(direction);
}

const repaintInspector = editorInspector({
  document,
  current: () => activeDocument.report ? {
    report: currentReport(), owner: page(), entries: selectedItems(), cropping: Boolean(photoCrop.draft),
    guiding: Boolean(activeGuide()), inGroup: Boolean(activeGroup()), inMaster: inMaster(), inGraphic: inGraphic(),
    editingNodes: viewState.tool === 'nodes', linking: Boolean(flowCommands.pending), picked: pickedNode
  } : null,
  scope: inspectorScope, layerHeight, activeHeight, presentPageProperties, presentGuideInspector,
  appearance: appearanceClipboard, arrangement, transform: transformInspector, photos,
  crop: photoCrop, paths: pathsEditor, captions, graphics: graphicsEditor, previews: pagePreviews,
  sample: sampleEditor, records, setup
});

const repaintEditor = editorRender({
  document, report: () => activeDocument.report, unit: () => rulerUnit, view: viewState, navigation, canvas, history,
  preview: records.previewState, renderOptions,
  invalidate() {
    navigator.invalidate();
    pagePreviews.invalidate();
  },
  reconcileCrop: photoCrop.reconcile, presentPdfReference, renderNav, renderInspector, drawSelection
});

const commands = editorCommands({
  document,
  view: viewControls,
  available: () => Boolean(activeDocument.report),
  cropping: () => Boolean(photoCrop.draft),
  canShowPalette: () => Boolean(activeDocument.report && !canvasGestures.drag && !guideGesture.active && !photoCrop.draft?.pan && !canvasView.panning),
  showPalette: detail => one('folio-command-palette').dispatchEvent(new CustomEvent('folio-command-palette-open', {detail})),
  open: () => one('#open-file').click(),
  newReport: openNewReport,
  action: {
    'copy-appearance': appearanceClipboard.copy,
    'paste-appearance': appearanceClipboard.paste,
    undo: () => restoreHistory('undo'),
    redo: () => restoreHistory('redo'),
    find: () => openTextSearch(true),
    save() {
      downloadProject(currentReport());
      feedback('Editable project saved');
    },
    versions: openProjectVersions,
    'template-data': () => templateData.open(currentReport()),
    'organize-pages': openPageOrganizer,
    colors: openReportColors,
    preflight: () => runPreflight('check'),
    proof: openReportProof,
    export: () => runPreflight('export'),
    'add-page'() {
      if (location.groupTrail.length) exitGroup();
      else if (inGraphic()) graphicsEditor.leave();
      else if (location.tab === 'masters') addMaster();
      else if (inMaster()) returnToPage();
      else addPage(false);
    },
    'import-pages': () => one('#import-pages-file').click(),
    'page-field': addPageField,
    'insert-contents': addContents,
    grid: () => viewControls.toggle('grid'),
    'layout-guides': () => viewControls.toggle('layout-guides'),
    'preview-links': () => viewControls.toggle('preview-links'),
    'show-flow': () => viewControls.toggle('show-flow'),
    'facing-pages': () => viewControls.toggle('facing-pages'),
    snap: () => viewControls.toggle('snap'),
    fit: canvas.fit,
    'zoom-in': () => zoomBy(1.2),
    'zoom-out': () => zoomBy(1 / 1.2),
    'zoom-selection': fitSelection,
    table() {
      if (inDefinition()) return;
      one('folio-insert-table').dispatchEvent(new CustomEvent('folio-insert-table-open', {detail: (settings: Parameters<typeof tablesEditor.insert>[0]) => {
        if (tablesEditor.insert(settings)) setTool('select');
      }}));
    },
    fonts: showFontLibrary,
    chart: () => addObject(chartItem({...page(), height: activeHeight()})),
    'specimen-results': sampleEditor.addResults,
    watermark: openWatermark,
    image: photos.openLibrary,
    graphics: graphicsEditor.showLibrary
  },
  keyContext: () => activeDocument.report && !repeatGrid.active && !proof.active && !one<HTMLDialogElement>('#photo-resolution').open && !templateData.active ? {
    viewport, tool: viewState.tool, dragType: canvasGestures.drag?.type, cropping: Boolean(photoCrop.draft),
    cropPan: Boolean(photoCrop.draft?.pan), panning: canvasView.panning,
    linking: Boolean(flowCommands.pending), guideDrag: guideGesture.active, guideSelected: Boolean(activeGuide()),
    selected: selected.size > 0
  } : null,
  editSelection,
  selection: selectedItems,
  group: arrangement.group,
  ungroup: arrangement.ungroup,
  editLine: editLineOnPage,
  exitOnEscape() {
    if (!location.groupTrail.length || viewState.tool !== 'select' || flowCommands.pending) return false;
    exitGroup();
    return true;
  },
  find: openTextSearch,
  finishPen: () => finishPen(false),
  removePenPoint() { penPoints.pop(); drawSelection(); },
  closeCrop: closePhotoCrop,
  cancelCropPan: () => finishCropPan(true),
  nudgeCrop: photoCrop.nudge,
  cancelPan: canvasView.cancel,
  startTemporaryPan: canvasView.startTemporary,
  cancelLink: flowCommands.cancel,
  cancelGuide: guideGesture.cancel,
  cancelDrag: canvasGestures.cancel,
  cancelChartRange() {
    if (canvasGestures.drag?.type === 'chart-range') canvasGestures.cancel();
    setTool('select');
  },
  removeGuide() {
    const guide = activeGuide();
    if (guide) removeGuide(guide);
  },
  fitSelection,
  copyAppearance: appearanceClipboard.copy,
  pasteAppearance: appearanceClipboard.paste,
  clearSelection() {
    flowCommands.clear();
    choose(null, false);
    setTool('select');
  },
  feedback
});
on<Parameters<typeof commands.control>[0]>(document, 'folio-editor-control', (detail) => commands.control(detail));
document.addEventListener('keydown', commands.keydown);

await activeDocument.start(() => localStorage);
