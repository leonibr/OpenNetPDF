import {editableLine, planTextReplacement} from './text-replacement.js';
import {stageLayerStack} from './graphic-authoring.js';
import {graphicSession} from './graphic-session.js';
import {appearanceSession} from './appearance-session.js';
import {reportColorSession} from './report-color-session.js';
import {commandPaletteButtons, cropViewActions, handleEditorKey} from './editor-shortcuts.js';
import {navigatorModel} from './navigator.js';
import {layerGestures} from './layer-gestures.js';
import {templateAutomation} from './template-project.js';
import {templateDataSession} from './template-data-session.js';
export {inspectTemplate} from './template-project.js';
import {initializeProject, portableProjectSnapshot as saveableSnapshot} from './project-state.js';
import {editorNavigation} from './editor-navigation.js';
import {projectSession, refreshLoadedProject, templateScene} from './project-session.js';
import {guideGestures} from './guide-gestures.js';
import {guideInspector} from './guide-inspector.js';
import {isRulerUnit, nearestRulerTick} from './rulers.js';
import {pdfReferenceTools, pdfSourceSession, prunePdfReferences as retainPdfReferences} from './pdf-source-session.js';
import {PdfReferences} from './pdf-references.js';
import {copyArtwork} from './artwork-copy.js';
import {artworkPaste} from './artwork-paste-session.js';
import {canvasEditingScale, canvasSelectionBounds, localSelectionBounds, paintSelectionOverlay} from './selection-overlay.js';
import {canvasPointerCaptured} from './canvas-geometry.js';
import {advanceCanvasDrag, beginCanvasGesture, cancelCanvasGesture, canvasHit, canvasPoint, finishCanvasDrag} from './canvas-drag.js';
import {canvasReflow} from './canvas-reflow.js';
import {moveArtwork, moveOrigins, nudgeDirection} from './canvas-move.js';
import {generateProof} from './report-output.js';
import {recordEditor} from './record-editor.js';
import {repeatGridSession} from './repeat-grid-session.js';
import {layoutContents, validContents} from './contents.js';
import {readingOrderEditor} from './reading-order-editor.js';
import {watermarkEditor} from './watermark-editor.js';
import {pageImportSession} from './page-import-session.js';
import {resolveDataText} from './data-text.js';
import {layerPropertyState, planLayerPropertyEdit} from './layer-properties.js';
import {inspectorDetails, planBasicAppearance, renameDefinition} from './inspector-details.js';
import {canAnchorCaption, canCaptionPhoto, captionedItems, captionPhotos, maxCaptionGap} from './photo-captions.js';
import {maxGuides, visibleAlignmentGuides} from './alignment-guides.js';
import {masterPlacement, movableLayer, orderLayers} from './layer-order.js';
import {layerMoves, selectionActions} from './object-arrangement.js';
import {arrangementSession} from './arrangement-session.js';
import {planObjectResize, planObjectTransform, resizeGeometry} from './object-transform.js';
import {planSpecimenEdit, specimenInspectorState, specimenResultSource, specimenTextLink} from './specimen-inspector.js';
import {readSpecimenResults, resultsFields, specimenResultsBinding} from './specimen-results.js';
import {leaseInspectorState, leaseParagraphs, linkedLease, planLeaseEdit} from './lease-inspector.js';
import {completePenPath, shapeStylePanelState, vectorEditor} from './vector-editor.js';
import {convertibleItem, drawingHeight, validGraphicGraph,
  walkItems} from './graphics.js';
import {bookmarkTitle, itemMatrix, pageBookmarks} from './navigation.js';
import {paintChartRange} from './chart-range.js';
import {chartPanelCommands, chartPanelStates} from './chart-panels.js';
import {columnGridEdges, columnGridGeometry, pageView, pointsPerUnit, safeArea} from './page-layout.js';
import {pageSetup} from './page-setup.js';
import {minCharacterWidth, maxCharacterWidth, maxParagraphIndent} from './paragraph-styles.js';
import {paragraphStyleSession} from './paragraph-style-session.js';
import {fontLibrarySession} from './font-library-session.js';
import {canvasTextEditor, refreshCanvasParagraph} from './canvas-text-edit.js';
import {findDocuments} from './find-text.js';
import {printProof} from './print-proof.js';
import {editorFlow} from './editor-flow.js';
import {editorOutput} from './editor-output.js';
import {frameFlowOverlay, scheduleFrameFlow} from './frame-flow.js';
import {photoSourcePair, preparePhotoSwap} from './photo-assets.js';
import {openImageLibrary} from './photo-library.js';
import {pageProperties} from './page-properties.js';
import {pagePreview, recordPreviews} from './page-preview.js';
import {lineTypographyState, planLineTypography} from './line-typography.js';
import {paragraphInspectorState} from './paragraph-inspector.js';
import {canGrowParagraph, paragraphEditorCommands, updateParagraphProperty} from './paragraph-commands.js';
import {activateFonts, builtInCount, fontChoices, fontForGlyph, loadFontMetrics} from './fonts.js';
import {tableEditor, tablePanelStates} from './table-editor.js';
import {reflowTables} from './tables.js';
import {beginCrop} from './crop.js';
import {editableCrop} from './photo-crop-edit.js';
import {photoEditSession} from './photo-edit-session.js';
import {conditionResult, layerHidden} from './layer-visibility.js';
import {projectVersions} from './project-versions.js';
import {canvasNavigation} from './canvas-navigation.js';
import {canvasZoom, drawCanvasSurfaces, fitCanvasSelection, paintCanvasGuides, paintMarginDraft, positionCanvasZoom,
  resizeCanvasSurfaces} from './canvas-surface.js';
import {boxPoint} from './transform-handles.js';
import {copyFigureToDataPage, dispatchLink, planFigureEdit, sampleFigureInspector} from './sample-figure-inspector.js';
import {chartItem} from './authoring.js';
import {textFrameBounds, paragraphCommands, fittedTextSize, storySpan, reflowText,
  omittedParagraphText} from './text-layout.js';
import { renderPage, parseColor, cmd, newItem } from './scene.js';

const one = selector => document.querySelector(selector);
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
const inspectorHeading = one('#selection-type');
const contentsPanel = one('folio-contents');
const preflightPanel = one('folio-preflight');
const preflightDialog = one('#export-review');
const template = one('#template'), stage = paper.closest('.stage');
const activeSurface = one('#active-page-surface'), facingSurface = one('#facing-page-surface');
const facingPaper = one('#facing-paper'), facingLabel = one('#facing-page-label');
const styleDialog = one('#paragraph-styles');
const dataFieldDialog = one('#data-field-dialog');
const importPagesDialog = one('#import-pages-dialog');
const lineDialog = one('#line-editor');
const pageTextDialog = one('#text-editor');
const referenceBar = one('folio-pdf-reference');
const pdfReferences = new PdfReferences();
const searchPanel = one('#text-search');
function openTextSearch(toggle = false) {
  searchPanel.dispatchEvent(new CustomEvent('folio-document-search-open', {detail: {
    toggle,
    documents: () => findDocuments(scene, {resolveLinked: (data, literals) => resolveDataText(data, scene.tables, literals),
      editableLine, spanFor: storySpan}),
    reveal: revealTextMatch, clear: clearTextMatch, replace: replaceTextMatches
  }}));
}
function refreshTextSearch() {
  if (!searchPanel.hidden) searchPanel.dispatchEvent(new Event('folio-document-search-refresh'));
}
const proof = printProof({
  generate: generateProof, download, review: reviewExport,
  checkPhotos: (snapshot, preview) => resolution.open(snapshot, null, !preview)
});
const resolution = {
  open(report, index = null, canLocate = true) {
    const authored = scene;
    const locate = canLocate ? (_, placement) => this.locate(authored, report, placement) : null;
    one('folio-photo-resolution').dispatchEvent(new CustomEvent('folio-photo-resolution-open', {
      detail: {scene: report, index, locate}
    }));
  },
  get active() { return one('#photo-resolution').open; },
  locate(authored, snapshot, {index, target}) {
    if (authored !== scene) return;
    const owner = [...scene.pages, ...scene.masters, ...scene.graphics]
      .find(candidate => candidate.id === target.owner.id);
    const entry = owner && [...walkItems(owner.items)].find(candidate => candidate.id === target.entry.id);
    if (!entry) return;
    const printedPage = snapshot.pages[index];
    let authoredIndex = scene.pages.findIndex(page => page.id === printedPage.id);
    if (authoredIndex === -1 && printedPage.masterId)
      authoredIndex = scene.pages.findIndex(page => page.masterId === printedPage.masterId);
    proof.dismiss();
    if (authoredIndex !== -1) activatePage(authoredIndex);
    revealReportObject({...target, owner, entry});
  }
};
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
  current: () => drag?.reflow && model ? {
    plan: drag.reflow, report: scene, active: model.itemSurfaces, facing: facing?.model.itemSurfaces
  } : null,
  recordRow: editorRecordRow,
  refreshParagraph,
  drawSelection
});
const templates = ['the-grid-at-dusk', 'how-a-leaf-learns-summer'];
const names = ['The Grid at Dusk', 'How a Leaf Learns Summer'];
const kinds = {paper: 'Paper', shape: 'Shape', text: 'Text', paragraph: 'Paragraph', group: 'Group', vector: 'Vector path', table: 'Table', chart: 'Chart', image: 'Image', watermark: 'Watermark', specimen: 'Leaf specimen', link: 'Link area', graphic: 'Reusable graphic', contents: 'Table of contents'};
let scene, model, tool = 'select';
let inspectorPivot = null;
let selected = new Set(), grid = false, snap = true, zoom = 0, scale = 1, drag = null;
let layoutGuides = false, previewLinks = false;
let facingPages = false, facing = null;
let showFrameFlow = false;
let activeTextMatch = null;
const recordPreviewChoices = recordPreviews();
let rulerUnit = 'in', penPoints = [], penHover = null, pickedNode = null;
let clipboard = null;
let projectId = '';
export const {prepareAuthoredTemplate, preflightTemplate, renderTemplate} = templateAutomation(() => scene?.fonts);

const navigation = editorNavigation({
  report: () => scene, viewport, paper, facing: () => facing,
  selection: () => selected,
  select: ids => {selected = new Set(ids);},
  render,
  save: () => queueSave(),
  change: (edit, message) => change(edit, message),
  cancelGestures() {
    clearPhotoCrop();
    if (guideGesture.active) guideGesture.cancel();
    if (drag) cancelCanvasDrag();
    clearTextMatch();
    penPoints = []; penHover = null; pickedNode = null;
  },
  clearLink: () => flowCommands.clear(),
  isLinking: () => Boolean(flowCommands.pending),
  useSelectTool: () => setTool('select'),
  setLinkPreview: on => {previewLinks = on;},
  feedback: message => feedback(message),
  thumbnail: (entry, index, report) => renderPage(entry, renderOptions(entry, index, report)).root,
  showOrganizer: detail => one('folio-page-organizer').dispatchEvent(new CustomEvent('folio-page-organizer-open', {detail}))
});
const {location, activeMaster, activeGraphic, inGraphic, inMaster, inDefinition, inMasterStack, page, scopedGroups,
  activeGroup, layerContainer, layerItems, activeHeight, layerHeight, item, selectedItems, setLayerItems,
  activatePage, revealActiveInSpread, editMaster, addMaster, returnToPage, deleteMaster, editGroup, exitGroup, addPage,
  openOrganizer: openPageOrganizer} = navigation;

const session = projectSession({
  current: () => ({scene, id: projectId, recordPreview: recordPreviewChoices.size > 0, selection: selected,
    location: navigation.snapshotLocation()}),
  recordRow: editorRecordRow,
  show: showScene,
  applySnapshot,
  clearActiveGuide: () => { location.activeGuideId = null; },
  clearLink: () => flowCommands.clear(),
  pruneReferences: prunePdfReferences,
  render,
  refreshSearch: refreshTextSearch,
  updateTitle(id, title) {
    const option = [...template.options].find(option => option.value === id);
    if (option) option.textContent = title;
  },
  resetProjectChoice: () => { template.value = projectId; },
  openPdf: viewLocalPdf,
  feedback: message => feedback(message)
});
const {history, change, commit, snapshot, restore, queueSave, loadProject, openProject} = session;
const masterOrder = items => [...items.filter(item => masterPlacement(item) === 'under'),
  ...items.filter(item => masterPlacement(item) === 'over')];
const pagePreviews = pagePreview(refreshRecordPhotoPreview);
function renderOptions(entry, index, report = scene) {
  return pagePreviews.options(report, entry, index, report === scene ? recordPreviewChoices : undefined);
}

function stageLayerEdit(pages, owner, layers) {
  return stageLayerStack(pages, owner, layers, location.groupTrail);
}

function graphicScope(container = layerContainer()) {
  return {owner: page(), items: layerItems(container), trail: location.groupTrail, master: inMasterStack()};
}
const feedback = message => { one('#feedback').textContent = message; };
const numeric = value => Number(Number(value).toFixed(6));
const displayNumber = value => Number(Number(value).toFixed(2));
const bounded = (value, min, max) => Math.max(min, Math.min(max, value));
const flowCommands = editorFlow({
  current: () => ({report: scene, index: location.pageIndex, owner: page(), inDefinition: inDefinition()}),
  useSelectTool: () => { if (tool !== 'select') setTool('select'); },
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
const canvasView = canvasNavigation({
  viewport,
  handButton: one('#hand-tool'),
  available: () => Boolean(scene && model && !drag && !guideGesture.active && !photoCrop.draft?.pan),
  zoomBy
});

templates.forEach((key, index) => template.add(new Option(names[index], key)));
template.addEventListener('change', () => loadProject(template.value));
one('#ruler-unit').addEventListener('change', event => {
  const unit = event.target.value;
  if (isRulerUnit(unit)) { rulerUnit = unit; render(); }
});
document.addEventListener('folio-editor-control', ({detail}) => {
  if (detail.action) action(detail.action);
  else if (detail.tool) setTool(detail.tool);
});
window.addEventListener('resize', () => {
  if (!scene) return;
  setScale();
  drawSelection();
});
facingLabel.addEventListener('click', () => {
  if (facing) activatePage(facing.index, {focusPage: true});
});
viewport.addEventListener('scroll', positionLineEditor);
stage.addEventListener('pointermove', flowOverlay.move);
const chooseImportPages = pageImportSession({
  current: () => ({scene, index: location.pageIndex, revision: history.revision}),
  show: detail => one('folio-import-pages').dispatchEvent(new CustomEvent('folio-import-pages-open', {detail})),
  commit(report, index, message) {
    change(() => {
      scene = report;
      activateFonts(scene.fonts);
      location.pageIndex = index;
      location.activeGuideId = null;
      selected.clear();
      location.tab = 'pages';
    }, message);
  },
  feedback
});
document.addEventListener('folio-project-file', ({detail}) => {
  if (detail.destination === 'pages') void chooseImportPages(detail);
  else if (detail.destination === 'project') void openProject(detail);
});
function showScene(document, key, restoredPage = 0) {
  clearPhotoCrop();
  pdfReferences.clear();
  scene = initializeProject(document);
  navigation.reset(restoredPage);
  projectId = key;
  recordPreviewChoices.clear();
  flowCommands.clear();
  penPoints = []; penHover = null; pickedNode = null;
  styleLibrary.reset();
  previewLinks = false;
  activateFonts(scene.fonts);
  refreshLoadedProject(scene, editorRecordRow, refreshParagraph);
  template.value = key;
  if (template.selectedIndex === -1) {
    template.add(new Option(scene.title || 'Untitled report', key));
    template.value = key;
  }
  selected.clear();
  history.clear();
  zoom = 0;
  setTool('select');
  render();
  refreshTextSearch();
  feedback(scene.title);
}

const openReadingOrder = readingOrderEditor({
  current: () => scene ? {report: scene, owner: page(), revision: history.revision} : null,
  change,
  show: detail => one('folio-reading-order').dispatchEvent(new CustomEvent('folio-reading-order-open', {detail}))
});

const openWatermark = watermarkEditor({
  current: () => scene ? {
    report: scene, owner: page(), container: layerContainer(), layers: layerItems(), height: activeHeight(),
    allowAll: !inDefinition() && !activeGroup(), revision: history.revision
  } : null,
  change,
  select: id => {selected = new Set([id]);},
  show: detail => one('folio-watermark').dispatchEvent(new CustomEvent('folio-watermark-open', {detail}))
});

function openNewReport() {
  one('folio-new-report').dispatchEvent(new CustomEvent('folio-new-report-open', {detail: {
    templates: templates.map((key, index) => ({key, title: names[index]})),
    loadTemplate: templateScene,
    create: session.newProject
  }}));
}

function portableProjectSnapshot(report) {
  return saveableSnapshot(report, report === scene && recordPreviewChoices.size > 0);
}

function editorRecordRow(owner) {
  return recordPreviewChoices.row(scene, owner);
}

function applySnapshot(state) {
  scene = state.scene;
  activateFonts(scene.fonts);
  flowCommands.clear();
  navigation.restore(state);
  selected = new Set(state.selection);
}

function openProjectVersions() {
  if (one('#project-versions').open) return;
  const detail = projectVersions({
    current: () => ({scene, id: projectId, pageIndex: location.pageIndex, revision: history.revision, recordPreview: recordPreviewChoices.size > 0}),
    snapshot, commit, settled: session.settled,
    replace(report, index) {
      scene = report;
      recordPreviewChoices.clear();
      activateFonts(scene.fonts);
      navigation.reset(index);
      selected.clear();
      styleLibrary.reset();
      location.tab = 'pages';
      setTool('select');
    },
    thumbnail(report, entry, index) {
      activateFonts(report.fonts);
      try { return renderPage(entry, renderOptions(entry, index, report)).root; }
      finally { activateFonts(scene.fonts); }
    },
    download: ({scene: report, details}) => downloadProject(report, report.title + ' ' + details.name)
  });
  one('folio-project-versions').dispatchEvent(new CustomEvent('folio-project-versions-open', {detail}));
}

function render() {
  if (!scene) return;
  navigator.invalidate();
  pagePreviews.invalidate();
  const current = page();
  recordPreviewBar.dispatchEvent(new CustomEvent('folio-record-preview-state', {
    detail: records.previewState(inDefinition() ? null : current)
  }));
  photoCrop.reconcile();
  const path = scopedGroups();
  if (path.length !== location.groupTrail.length) location.groupTrail = path.map(entry => entry.id);
  const scope = path.at(-1);
  const canvas = inMaster() ? {...current, items: masterOrder(current.items)} : current;
  const linkPreview = previewLinks ? {
    title: id => {
      const index = scene.pages.findIndex(entry => entry.id === id);
      return index === -1 ? null : bookmarkTitle(scene.pages[index], index);
    },
    follow: id => {
      const index = scene.pages.findIndex(entry => entry.id === id);
      if (index !== -1) activatePage(index);
    }
  } : null;
  const drawings = drawCanvasSurfaces({stage, paper, facingPaper, facingSurface, facingLabel}, {
    pages: scene.pages, pageIndex: location.pageIndex, owner: current, canvas, scope, grid, layoutGuides, unit: rulerUnit,
    facing: facingPages && !inDefinition(), linkPreview, optionsFor: renderOptions
  });
  model = drawings.model;
  facing = drawings.facing;
  presentPdfReference();
  const label = inGraphic() ? 'Graphic / ' + current.name
    : inMaster() ? 'Master / ' + current.name : current.name + '  /  ' + (location.pageIndex + 1);
  const breadcrumb = one('#page-label');
  breadcrumb.textContent = [label, ...path.map(entry => entry.name)].join(' / ');
  breadcrumb.title = breadcrumb.textContent;
  const pageInfo = inDefinition() ? 'Previewing fields for ' + scene.pages[location.pageIndex].name
    : (location.pageIndex + 1) + ' of ' + scene.pages.length;
  one('#page-meta').textContent = current.width + ' × ' + current.height + ' pt  ·  ' + pageInfo;
  one('[data-action=table]').disabled = inDefinition();
  one('[data-action=specimen-results]').disabled = inDefinition();
  one('[data-tool=specimen]').disabled = inDefinition();
  one('[data-tool=reserve]').disabled = inDefinition();
  one('[data-action=layout-guides]').setAttribute('aria-pressed', String(layoutGuides));
  one('[data-action=preview-links]').setAttribute('aria-pressed', String(previewLinks));
  const facingControl = one('[data-action=facing-pages]');
  facingControl.setAttribute('aria-pressed', String(facingPages && !inDefinition()));
  facingControl.disabled = inDefinition();
  const flowControl = one('[data-action=show-flow]');
  flowControl.setAttribute('aria-pressed', String(showFrameFlow && !inDefinition()));
  flowControl.disabled = inDefinition();
  one('#zoom-label').title = facing ? 'Fit spread (0)' : 'Fit page (0)';
  one('[data-action=undo]').disabled = !history.canUndo;
  one('[data-action=redo]').disabled = !history.canRedo;
  setScale();
  renderNav();
  renderInspector();
  drawSelection();
}

function presentPdfReference() {
  const reference = inDefinition() ? null : pdfReferences.get(page().id);
  if (!inDefinition()) pdfReferences.paint(page(), model.root, model.alignmentGuides);
  if (facing) pdfReferences.paint(facing.entry, facing.model.root, facing.model.overlay);
  referenceBar.dispatchEvent(new CustomEvent('folio-pdf-reference-state', {
    detail: reference ? {label: reference.label, shown: reference.shown, opacity: reference.opacity} : null
  }));
}

function prunePdfReferences() {
  retainPdfReferences(pdfReferences, scene, history.undoSnapshots);
}

const useReferenceTool = pdfReferenceTools({
  references: pdfReferences,
  current: () => scene && !inDefinition() ? {
    report: scene, container: layerContainer(), page: page(), entries: selectedItems()
  } : null,
  openSource: viewLocalPdf,
  layerHeight,
  paragraphColor: (entry, color) => updateParagraphProperty(scene, entry, 'color', color, refreshParagraph),
  change,
  presentReference: presentPdfReference,
  sample: detail => referenceBar.dispatchEvent(new CustomEvent('folio-pdf-sample-color', {detail})),
  focusCanvas: () => viewport.focus(),
  feedback
});
referenceBar.addEventListener('folio-pdf-reference-command', ({detail}) => useReferenceTool(detail));

function setScale() {
  scale = resizeCanvasSurfaces({viewport, stage, activeSurface, facingSurface, zoomLabel: one('#zoom-label')}, {
    owner: page(), facing: facing?.entry, zoom, unit: rulerUnit, layoutGuides,
    editableRulers: !inDefinition() && !location.groupTrail.length && !previewLinks
  });
  renderAlignmentGuides();
  positionLineEditor();
}

function zoomCanvas(value, anchor, destination) {
  if (value === zoom && value !== 0 && !destination) return;
  zoom = value;
  setScale();
  positionCanvasZoom(viewport, value, anchor, destination);
  drawSelection();
}

function zoomBy(factor, position) {
  if (drag || guideGesture.active) return;
  const target = canvasZoom(viewport, scale, factor, facing ? [paper, facingPaper] : [paper], position);
  if (target) zoomCanvas(target.value, target.anchor);
}

function fitSelection() {
  if (drag || guideGesture.active) return;
  const target = fitCanvasSelection(viewport, paper, scale, model, selectedItems(), localBounds);
  if (target) zoomCanvas(target.value, target.anchor, target.destination);
}

function showMarginDraft(owner, layout) {
  const master = scene.masters.find(candidate => candidate.id === owner.masterId);
  paintMarginDraft(activeSurface, model, owner, layout, master, scale);
}

function activeGuide() {
  return !location.groupTrail.length && page().guides?.find(guide => guide.id === location.activeGuideId);
}

function pageColumnEdges(owner, master = scene.masters.find(candidate => candidate.id === owner.masterId)) {
  return layoutGuides ? columnGridEdges(columnGridGeometry(owner, master)) : [];
}

function snapReferences(owner, master, view) {
  return [...visibleAlignmentGuides(owner, master, view),
    ...pageColumnEdges(owner, master).map(position => ({axis: 'x', position}))];
}

function renderAlignmentGuides() {
  if (!model?.alignmentGuides) return;
  const owner = page();
  const master = scene.masters.find(candidate => candidate.id === owner.masterId);
  const editable = !location.groupTrail.length && !previewLinks && tool === 'select';
  paintCanvasGuides(activeSurface, model, owner, master, scale, layoutGuides, editable, location.activeGuideId, guideGesture.draft);
}

function selectGuide(id) {
  location.activeGuideId = id;
  selected.clear();
  renderNav();
  renderInspector();
  drawSelection();
  renderAlignmentGuides();
}

function addGuide(axis, position) {
  const owner = page();
  if ((owner.guides?.length ?? 0) >= maxGuides) {
    feedback('This page or reusable artwork supports up to 64 guides.');
    return;
  }
  const guide = {id: crypto.randomUUID(), axis, position: numeric(position)};
  layoutGuides = true;
  change(() => {
    (owner.guides ??= []).push(guide);
    location.activeGuideId = guide.id;
    selected.clear();
  }, 'Guide added');
}

function removeGuide(guide) {
  const owner = page();
  change(() => {
    owner.guides = owner.guides.filter(candidate => candidate.id !== guide.id);
    location.activeGuideId = null;
  }, 'Guide removed');
}

function updateGuide(guide, position) {
  if (guide.position === position) {selectGuide(guide.id); return;}
  change(() => {
    guide.position = position;
    location.activeGuideId = guide.id;
    selected.clear();
  }, 'Guide moved');
}

const setup = pageSetup({
  current: () => scene ? {
    report: scene, owner: page(), selection: selectedItems(),
    inGroup: Boolean(activeGroup()), inMaster: inMaster(), inGraphic: inGraphic(),
    blocked: Boolean(photoCrop.draft || activeGuide())
  } : null,
  change,
  unit: () => rulerUnit,
  showGuides: () => {layoutGuides = true;},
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
  available: () => !!scene && !location.groupTrail.length && !previewLinks && !drag && !photoCrop.draft,
  screenMatrix: () => model.root.getScreenCTM(),
  showGuides: () => layoutGuides, nearest,
  paintMargin: showMarginDraft, paintGuides: renderAlignmentGuides,
  selectGuide, addGuide, updateGuide, removeGuide, finishMargin: setup.finishMargin
});

pageBackgroundPanel.addEventListener('folio-page-background-change', ({detail}) => setup.editBackground(detail));
pageLayoutPanel.addEventListener('folio-page-layout-edit', ({detail}) => setup.editLayout(detail));
columnGridPanel.addEventListener('folio-column-grid-edit', ({detail}) => setup.editColumns(detail));
baselineGridPanel.addEventListener('folio-baseline-grid-edit', ({detail}) => setup.editBaseline(detail));

const navigator = navigatorModel((entry, index, master) =>
  renderPage(master ? {...entry, items: masterOrder(entry.items)} : entry, renderOptions(entry, index)).root);

function renderNav() {
  if (!scene) return;
  const state = navigator.present(scene, {tab: location.tab, pageIndex: location.pageIndex, masterId: location.activeMasterId, inGraphic: inGraphic(),
    inGroup: Boolean(location.groupTrail.length), masterStack: inMasterStack(), items: location.tab === 'layers' ? layerItems() : [], selected});
  one('#folio-navigator').dispatchEvent(new CustomEvent('folio-navigator-state', {detail: state}));
}

const graphicsEditor = graphicSession({
  current: () => ({report: scene, scope: graphicScope(), container: layerContainer(), trail: location.graphicTrail,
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
  closeLibrary: () => one('#graphic-library').close(),
  libraryOpen: () => one('#graphic-library').open,
  openField: detail => one('folio-data-field').dispatchEvent(new CustomEvent('folio-data-field-open', {detail})),
  useSelectTool: () => setTool('select'),
  feedback
});
one('folio-svg-import').addEventListener('folio-svg-import', ({detail}) => { void graphicsEditor.importSvg(detail); });

function addPageField() {
  const {width} = page(), height = activeHeight();
  const inset = Math.min(36, width / 5);
  const entry = newItem('text', 'Page field', [
    cmd('rgb', parseColor('#192940')), cmd('text', [0, width - inset, Math.min(30, height / 5), 11, 0], '')
  ]);
  entry.pageField = {kind: 'number', alignment: 'right', prefix: '', suffix: ''};
  addObject(entry);
}

function addContents() {
  if (inDefinition() || activeGroup()) return;
  const area = safeArea(page());
  const entry = newItem('contents', 'Table of contents', []);
  entry.contents = {...area, font: 0, size: 12, leading: 22, maxLevel: 3, color: '#192940', leaders: true};
  addObject(entry);
}

contentsPanel.addEventListener('folio-contents-edit', ({detail: {id, key, value}}) => {
  const entry = selectedItems().find(layer => layer.id === id && !layer.locked && layer.contents);
  if (!entry || !['width', 'height', 'font', 'size', 'leading', 'maxLevel', 'color', 'leaders'].includes(key)) return;
  const updated = {...entry.contents, [key]: value};
  if (!validContents(updated, builtInCount + scene.fonts.length)) return;
  change(() => { entry.contents = updated; }, 'Table of contents updated');
});

function clearTextMatch() {
  activeTextMatch = null;
  model?.overlay.querySelectorAll('.find-highlight').forEach(mark => mark.remove());
}

function revealTextMatch(match) {
  revealReportObject(match.target, match);
}

function revealReportObject({entry, trail, owner}, match = null) {
  if (!navigation.reveal({entry, trail, owner})) return;
  activeTextMatch = match;
  render();
  const subject = model.overlay.querySelector('.find-highlight') ?? model.nodes.get(entry.id)?.outer;
  subject?.scrollIntoView({block: 'nearest', inline: 'nearest'});
  queueSave();
}

function choose(id, extend) {
  if (photoCrop.draft) closePhotoCrop(false);
  clearTextMatch();
  const clearedGuide = location.activeGuideId != null;
  location.activeGuideId = null;
  if (!extend) selected.clear();
  if (id) {
    if (extend && selected.has(id)) selected.delete(id);
    else selected.add(id);
  }
  if (location.tab === 'layers') renderNav();
  renderInspector();
  drawSelection();
  if (clearedGuide) renderAlignmentGuides();
}

function localBounds(id) {
  const entry = item(id);
  return entry ? localSelectionBounds(model, entry, layerHeight) : null;
}

function bounds(id) {
  const local = localBounds(id);
  return local ? canvasSelectionBounds(model, id, local) : null;
}

function layerBounds() {
  const drawing = model;
  const inverse = drawing.editRoot.getScreenCTM()?.inverse();
  return entry => {
    const local = localSelectionBounds(drawing, entry, layerHeight);
    return local && inverse ? canvasSelectionBounds(drawing, entry.id, local, inverse) : null;
  };
}

function editingScale() {
  return canvasEditingScale(model, scale);
}

function locateFlowFrame({index, item: entry}) {
  flowCommands.reveal(index, entry);
  const node = model.nodes.get(entry.id)?.outer;
  node?.scrollIntoView({block: 'nearest', inline: 'nearest'});
  paper.tabIndex = -1;
  paper.focus({preventScroll: true});
}

function updateFlowOverlay() {
  const visible = (showFrameFlow || flowCommands.pending) && !inDefinition() && tool === 'select' && !previewLinks && !drag?.transferPreview;
  refreshFlowOverlay(visible ? () => {
    const drawings = new Map([[location.pageIndex, model]]);
    if (facing) drawings.set(facing.index, facing.model);
    return {pages: scene.pages, drawings, selected: selectedItems(), source: flowCommands.pending, enabled: showFrameFlow};
  } : null);
}

function drawSelection(guides) {
  if (!model) return;
  one('[data-action=zoom-selection]').disabled = ![...selected].some(id => model.nodes.has(id));
  updateFlowOverlay();
  paintSelectionOverlay({
    drawing: model, page: page(), tables: scene.tables, entries: selectedItems(), selectionSize: selected.size,
    tool, scale, flowVisible: showFrameFlow && !inDefinition() && !previewLinks && tool === 'select',
    previewLinks, arrangeKey: arrangement.key, inspectorPivot, pickedNode, match: activeTextMatch, penPoints, penHover, guides,
    layerHeight, maskPoints: pathsEditor.maskPoints, canResize: entry => !containsSpecimen(entry),
    repeat: repeatGrid.previewing ? repeatGrid.paint : undefined,
    crop: photoCrop.draft ? photoCrop.paint : undefined
  });
}

function presentPageProperties() {
  const detail = pageProperties({
    current: () => !selected.size && !inDefinition() && !activeGroup() && !photoCrop.draft && !activeGuide()
      ? {report: scene, index: location.pageIndex} : null,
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
      layoutGuides = true;
      location.activeGuideId = id;
      selected.clear();
      render();
    },
    update: updateGuide,
    remove: removeGuide
  });
  guideInspectorPanel.dispatchEvent(new CustomEvent('folio-guide-inspector-state', {detail}));
}

function withPhotoCaptions(entries) {
  return captionedItems(layerItems(), entries);
}

function photoCaptionState(entries) {
  const items = layerItems();
  const photos = captionPhotos(items);
  const [first] = entries;
  if (entries.length === 1 && first.captionAnchor) {
    const photo = photos.get(first);
    return photo && !first.locked ? {kind: 'caption', captionId: first.id, photoId: photo.id,
      photoName: photo.name, position: first.captionAnchor.position, gap: first.captionAnchor.gap,
      maxGap: maxCaptionGap} : null;
  }
  const photo = entries.find(canCaptionPhoto);
  if (!photo) return null;
  const caption = items.find(entry => photos.get(entry) === photo);
  if (entries.length === 1)
    return caption ? {kind: 'select', photoId: photo.id, captionId: caption.id}
      : photo.locked ? null : {kind: 'add', photoId: photo.id};
  if (entries.length !== 2 || photo.locked || caption) return null;
  const text = entries.find(entry => entry !== photo);
  return canAnchorCaption(text) && !text.locked && !text.captionAnchor
    ? {kind: 'attach', photoId: photo.id, captionId: text.id} : null;
}

captionPanel.addEventListener('folio-caption-edit', ({detail: {photoId, captionId, edit}}) => {
  if (!scene || photoCrop.draft || activeGuide()) return;
  const state = photoCaptionState(selectedItems());
  if (!state || state.photoId !== photoId || state.captionId !== captionId) return;
  if (state.kind === 'select' && edit.kind === 'select') {choose(captionId, false); return;}
  if (state.kind === 'caption' && edit.kind === 'selectPhoto') {choose(photoId, false); return;}
  if ((state.kind === 'add' || state.kind === 'attach') && edit.kind === state.kind) {
    const items = layerItems(), photo = item(photoId);
    const caption = captionId ? item(captionId) : newItem('paragraph', 'Photo caption', []);
    if (!captionId) {
      caption.textBlock = {text: 'Photo caption', x: 0, baseline: 0, width: 100,
        height: 40, size: 10, leading: 13, font: 0, color: 0x192940};
      const append = owners => stageLayerEdit(owners, page(), [...items, caption]);
      if (!validGraphicGraph(append(scene.pages), append(scene.masters), append(scene.graphics))) {
        feedback('Adding a caption would exceed the report drawing limit.');
        return;
      }
    }
    change(() => {
      caption.captionAnchor = {photoId, gap: 6, position: 'below'};
      delete caption.textBlock.alignToBaselineGrid;
      if (inMasterStack()) caption.masterLayer = masterPlacement(photo);
      if (!captionId) items.splice(items.indexOf(photo) + 1, 0, caption);
      selected = new Set([caption.id]);
    }, 'Caption attached');
    if (!captionId) focusParagraphSource(caption.id);
    return;
  }
  if (state.kind !== 'caption') return;
  const caption = item(captionId);
  if (edit.kind === 'detach') change(() => {delete caption.captionAnchor;}, 'Caption detached');
  else if (edit.kind === 'position' && ['above', 'below'].includes(edit.value))
    change(() => {caption.captionAnchor.position = edit.value;}, 'Caption placement updated');
  else if (edit.kind === 'gap' && Number.isFinite(edit.value) && edit.value >= 0 && edit.value <= maxCaptionGap)
    change(() => {caption.captionAnchor.gap = numeric(edit.value);}, 'Caption gap updated');
});

function renderInspector() {
  if (!scene) return;
  const guide = activeGuide();
  const canArrange = !photoCrop.draft && !guide;
  const entries = selectedItems();
  selectionActionsPanel.dispatchEvent(new CustomEvent('folio-selection-actions-state', {detail:
    canArrange ? selectionActions(scene, entries, {width: page().width, height: activeHeight()}) : null
  }));
  appearanceClipboard.present(canArrange ? entries : []);
  const arrangeable = canArrange ? arrangement.select() : [];
  const objects = arrangeable.map(entry => {
    const geometry = arrangeable.length > 1 && objectResizeGeometry(entry);
    return {id: entry.id, name: entry.name, locked: Boolean(entry.locked || entry.captionAnchor),
      scalable: !containsSpecimen(entry), dimensions: geometry ? geometry.dimensions : null};
  });
  arrangePanel.dispatchEvent(new CustomEvent('folio-arrange-state', {
    detail: {objects, page: canArrange && !activeGroup(), repeat: canArrange && objects.length > 0
      && objects.length === entries.length && arrangeable.every(entry => !entry.locked),
    swapPhotos: canArrange && Boolean(swapPhotoPair(entries))}
  }));
  const entry = entries.length === 1 ? entries[0] : null;
  const photo = photoCrop.panelState(entry, canArrange);
  presentPhotoCrop(photo.crop);
  photoInspectorPanel.dispatchEvent(new CustomEvent('folio-photo-inspector-state', {detail: photo.photo}));
  one('folio-photo-placement').dispatchEvent(new CustomEvent('folio-photo-placement-state', {detail: photo.placement}));
  const paths = pathsEditor.panels(canArrange ? entry : null, tool === 'nodes', pickedNode);
  one('folio-path-geometry').dispatchEvent(new CustomEvent('folio-path-geometry-state', {detail: paths.geometry}));
  pathAppearancePanel.dispatchEvent(new CustomEvent('folio-path-appearance-state', {detail: paths.appearance}));
  one('folio-stacked-fade').dispatchEvent(new CustomEvent('folio-stacked-fade-state', {detail: paths.fade}));
  captionPanel.dispatchEvent(new CustomEvent('folio-caption-state', {detail: canArrange ? photoCaptionState(entries) : null}));
  shapeStylePanel.dispatchEvent(new CustomEvent('folio-shape-style-state', {detail:
    shapeStylePanelState(scene, canArrange ? entries : [])}));
  layerPropertiesPanel.dispatchEvent(new CustomEvent('folio-layer-properties-state', {detail:
    canArrange && entry && !entry.locked ? layerPropertyState(entry, scene.pages) : null
  }));
  presentGraphicSlots(canArrange && !entry?.locked ? entry : null);
  presentObject(canArrange ? entry : null);
  const table = tablePanelStates(scene, canArrange ? entry : null);
  tableFramePanel.dispatchEvent(new CustomEvent('folio-table-frame-state', {detail: table.frame}));
  tablePrintPanel.dispatchEvent(new CustomEvent('folio-table-print-state', {detail: table.print}));
  tableHighlightsPanel.dispatchEvent(new CustomEvent('folio-table-highlights-state', {detail: table.highlights}));
  tableColumnFormatPanel.dispatchEvent(new CustomEvent('folio-table-column-format-state', {detail: table.columns}));
  const contents = canArrange && !entry?.locked && entry?.contents;
  const contentsState = contents && layoutContents(contents, pagePreviews.contents(scene, page()), layerHeight(entry));
  contentsPanel.dispatchEvent(new CustomEvent('folio-contents-state', {detail: contents ? {
    id: entry.id, frame: contents, fonts: fontChoices(), shown: contentsState.shown, overflow: contentsState.overflow
  } : null}));
  const chart = chartPanelStates(canArrange ? entry : null, scene.tables);
  chartInspectorPanel.dispatchEvent(new CustomEvent('folio-chart-inspector-state', {detail: chart.inspector}));
  chartAppearancePanel.dispatchEvent(new CustomEvent('folio-chart-appearance-state', {detail: chart.appearance}));
  chartScalePanel.dispatchEvent(new CustomEvent('folio-chart-scale-state', {detail: chart.scale}));
  linePlotPanel.dispatchEvent(new CustomEvent('folio-line-plot-state', {detail: chart.line}));
  chartTablePanel.dispatchEvent(new CustomEvent('folio-chart-table-state', {detail: chart.table}));
  markPlotPanel.dispatchEvent(new CustomEvent('folio-mark-plot-state', {detail: chart.marks}));
  specimenInspectorPanel.dispatchEvent(new CustomEvent('folio-specimen-inspector-state', {detail:
    canArrange && entry && !entry.locked ? specimenInspectorState(entry, scene.pages, scene.tables) : null
  }));
  presentSpecimenResults(canArrange ? entry : null);
  sampleFigurePanel.dispatchEvent(new CustomEvent('folio-sample-figure-state', {detail:
    canArrange && entry && !entry.locked ? sampleFigureInspector(scene, entry, inDefinition()) : null
  }));
  leaseInspectorPanel.dispatchEvent(new CustomEvent('folio-lease-inspector-state', {detail:
    canArrange && entry && !entry.locked ? leaseInspectorState(entry, scene.pages, scene.tables) : null
  }));
  presentLeasePlacement(canArrange ? entry : null);
  const pageSubject = !entry && !entries.length && !inDefinition() && !activeGroup();
  visibilityPanel.dispatchEvent(new CustomEvent('folio-visibility-state', {
    detail: records.visibilityState(canArrange ? entry ?? (pageSubject ? page() : null) : null, pageSubject ? 'page' : 'layer')
  }));
  pageRepeatPanel.dispatchEvent(new CustomEvent('folio-page-repeat-state', {
    detail: records.repeatState(pageSubject && canArrange ? page() : null)
  }));
  recordPhotoPanel.dispatchEvent(new CustomEvent('folio-record-photo-state', {detail: records.photoState(canArrange ? entry : null)}));
  const pageControls = setup.pageStates();
  pageBackgroundPanel.dispatchEvent(new CustomEvent('folio-page-background-state', {detail: pageControls.background}));
  pageLayoutPanel.dispatchEvent(new CustomEvent('folio-page-layout-state', {detail: pageControls.layout}));
  presentPageProperties();
  presentGuideInspector();
  columnGridPanel.dispatchEvent(new CustomEvent('folio-column-grid-state', {detail: setup.columnState()}));
  baselineGridPanel.dispatchEvent(new CustomEvent('folio-baseline-grid-state', {detail: setup.baselineState()}));
  const block = canArrange && !entry?.locked && entry?.textBlock;
  lineTypographyPanel.dispatchEvent(new CustomEvent('folio-line-typography-state', {detail:
    canArrange && entry ? lineTypographyState(entry) : null
  }));
  paragraphInspectorPanel.dispatchEvent(new CustomEvent('folio-paragraph-inspector-state', {detail:
    block ? paragraphInspectorState(scene, entry, inDefinition(), !!flowCommands.pending) : null
  }));
  textFitPanel.dispatchEvent(new CustomEvent('folio-text-fit-state', {
    detail: {
      omittedText: omittedParagraphText(entry, scene),
      canGrow: block && canGrowParagraph(scene, entry) ? entry.id : null,
      frame: block && !block.thread ? {id: entry.id, size: block.size, minimum: block.fitMinSize,
        rendered: fittedTextSize(block), overflow: block.overflow ?? 0} : null,
      typography: block ? {id: entry.id, fixedLeading: block.fixedLeading === true,
        glyphFallback: block.glyphFallback === true, characterWidth: block.characterWidth ?? 100,
        minCharacterWidth, maxCharacterWidth, firstLineIndent: block.firstLineIndent ?? 0,
        hangingIndent: block.hangingIndent ?? 0, maxIndent: maxParagraphIndent} : null,
      flow: block && (block.columns || block.thread)
        ? {id: entry.id, keepParagraphLines: block.keepParagraphLines === true} : null
    }
  }));
  const heading = photoCrop.draft ? 'Editing crop' : guide ? 'Guide' : entry ? kinds[entry.kind] || entry.kind
    : entries.length > 1 ? entries.length + ' selected' : inGraphic() ? 'Reusable graphic' : inMaster() ? 'Master' : 'Page';
  inspectorHeading.dispatchEvent(new CustomEvent('folio-inspector-heading', {detail: heading}));
  const scope = canArrange && !entries.length ? inspectorScope() : null;
  const object = canArrange && entry ? inspectorDetails(scene, entry, layerHeight(entry)) : null;
  inspectorDetailsPanel.dispatchEvent(new CustomEvent('folio-inspector-details-state', {detail: {
    scope: scope && {kind: scope.kind, id: scope.owner.id, name: scope.owner.name}, object
  }}));
}

function inspectorScope() {
  const group = activeGroup();
  if (group) return {kind: 'group', owner: group};
  const graphic = activeGraphic();
  if (graphic) return {kind: 'graphic', owner: graphic};
  const master = activeMaster();
  return master ? {kind: 'master', owner: master} : null;
}

inspectorDetailsPanel.addEventListener('folio-inspector-details-edit', ({detail: {id, command}}) => {
  if (photoCrop.draft || activeGuide() || drag) return;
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
      const name = renameDefinition(scene, {kind: scope.kind, id, name: scope.owner.name}, command.value);
      change(() => { scope.owner.name = name; }, scope.kind === 'graphic' ? 'Graphic renamed' : undefined);
    }
    return;
  }
  const [entry] = entries;
  if (entries.length !== 1 || entry.id !== id || entry.locked) return;
  if (command.type === 'edit-graphic' || command.type === 'detach-graphic') {
    const graphic = scene.graphics.find(component => component.id === entry.graphicId);
    if (!graphic) return;
    if (command.type === 'edit-graphic') graphicsEditor.enter(graphic.id);
    else graphicsEditor.detach(entry, graphic);
    return;
  }
  const plan = planBasicAppearance(entry, command, layerHeight(entry));
  if (plan) change(plan.apply, plan.message);
});

selectionActionsPanel.addEventListener('folio-selection-command', ({detail: {ids, command}}) => {
  const entries = selectedItems();
  if (photoCrop.draft || activeGuide() || drag || entries.length !== ids.length || entries.some((entry, index) => entry.id !== ids[index])) return;
  const choices = selectionActions(scene, entries, {width: page().width, height: activeHeight()});
  if (!choices) return;
  switch (command.type) {
    case 'group': if (choices.multiple) arrangement.group(); break;
    case 'duplicate': duplicateSelection(); break;
    case 'edit-watermark': if (choices.canEditWatermark) openWatermark(entries[0]); break;
    case 'delete': removeSelection(); break;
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

layerPropertiesPanel.addEventListener('folio-layer-properties-edit', ({detail: {id, command}}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || drag) return;
  const plan = planLayerPropertyEdit(entry, scene.pages, command, () => model.nodes.get(id)?.outer.getBBox());
  if (!plan) return;
  if (plan.error) feedback(plan.error);
  else change(plan.apply, plan.message);
});

function inspectorAnchor(entry, box = localBounds(entry.id)) {
  return box ? boxPoint(box, inspectorPivot?.x ?? 0, inspectorPivot?.y ?? 0) : new DOMPoint();
}

function inspectorPosition(entry, local) {
  if (inspectorPivot && model?.nodes.has(entry.id)) return inspectorAnchor(entry, local).matrixTransform(matrixOf(entry));
  return bounds(entry.id) ?? {x: entry.x, y: entry.y};
}

function objectResizeGeometry(entry, local = localBounds(entry.id)) {
  return resizeGeometry(entry, local);
}

function presentObject(entry) {
  const local = entry && !entry.locked && model ? localBounds(entry.id) : null;
  const scalable = entry && !containsSpecimen(entry);
  const geometry = local && scalable ? objectResizeGeometry(entry, local) : null;
  objectPanel.dispatchEvent(new CustomEvent('folio-object-state', {detail: entry ? {
    id: entry.id, name: entry.name, locked: !!entry.locked,
    layer: inMasterStack() ? masterPlacement(entry) : undefined,
    position: local ? inspectorPosition(entry, local) : {x: entry.x, y: entry.y},
    scaleX: entry.scaleX * 100, scaleY: entry.scaleY * 100,
    rotation: bounded(entry.rotation, -360, 360), scalable, captionAttached: !!entry.captionAnchor,
    conditionHidden: conditionResult(entry.visibilityRule, scene.tables) === 'hidden',
    dimensions: geometry ? {
      width: geometry.dimensions.width || null, height: geometry.dimensions.height || null
    } : null,
    hasBounds: !!local && (local.width > 0 || local.height > 0), units: pointsPerUnit
  } : null}));
}

objectPanel.addEventListener('folio-object-pivot', ({detail}) => {
  if (detail !== null && (![-1, 0, 1].includes(detail?.x) || ![-1, 0, 1].includes(detail?.y))) return;
  inspectorPivot = detail;
  const entries = selectedItems();
  presentObject(entries.length === 1 ? entries[0] : null);
  drawSelection();
});

objectPanel.addEventListener('folio-object-edit', ({detail: {id, edit}}) => {
  const entries = selectedItems();
  const entry = entries.length === 1 && entries[0].id === id ? entries[0] : null;
  if (!entry || photoCrop.draft || activeGuide()) return;
  if (edit.kind === 'name') {
    if (typeof edit.value === 'string') change(() => {entry.name = edit.value;});
    return;
  }
  if (edit.kind === 'unlock') {
    if (entry.locked) change(() => {entry.locked = false;});
    return;
  }
  if (entry.locked || entry.captionAnchor) return;
  if (edit.kind === 'layer') {
    if (inMasterStack() && ['under', 'over'].includes(edit.value))
      change(() => {
        for (const layer of withPhotoCaptions([entry])) layer.masterLayer = edit.value;
      });
    return;
  }
  if (edit.kind !== 'number') return;
  const local = localBounds(entry.id);
  const plan = planObjectTransform(entry, edit, local, inspectorPosition(entry, local), inspectorPivot, !containsSpecimen(entry));
  if (plan) change(() => {
    plan.apply();
    if (plan.reflow) refreshParagraph(entry);
  }, plan.message);
});

const records = recordEditor({
  current: () => scene ? {
    report: scene, owner: page(), selection: selectedItems(), inDefinition: inDefinition(), inGroup: Boolean(activeGroup()),
    cropping: Boolean(photoCrop.draft), guiding: Boolean(activeGuide()), dragging: Boolean(drag), guideDragging: guideGesture.active
  } : null,
  choices: recordPreviewChoices, change, feedback, clearTextMatch, refreshTextSearch, render
});

recordPreviewBar.addEventListener('folio-record-preview-edit', ({detail}) => records.selectPreview(detail));
recordPhotoPanel.addEventListener('folio-record-photo-edit', ({detail}) => records.editPhoto(detail));
pageRepeatPanel.addEventListener('folio-page-repeat-edit', ({detail}) => records.editRepeat(detail));
visibilityPanel.addEventListener('folio-visibility-edit', ({detail}) => records.editVisibility(detail));

function refreshRecordPhotoPreview() {
  if (scene && !drag && !guideGesture.active && !photoCrop.draft && !pageTextDialog.open) render();
}

const tablesEditor = tableEditor({
  current: () => scene ? {
    report: scene, owner: page(), layers: layerItems(), selection: selectedItems(),
    blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(drag)
  } : null,
  change, feedback,
  select: id => {selected = new Set([id]);},
  next: flowCommands.nextTable,
  showSheet: detail => one('folio-table-sheet').dispatchEvent(new CustomEvent('folio-table-sheet-open', {detail})),
  highlightsSaved: () => tableHighlightsPanel.dispatchEvent(new Event('folio-table-highlights-saved'))
});

tableFramePanel.addEventListener('folio-table-frame-edit', ({detail}) => tablesEditor.frame(detail));
tablePrintPanel.addEventListener('folio-table-print-edit', ({detail}) => tablesEditor.print(detail));
tableHighlightsPanel.addEventListener('folio-table-highlights-edit', ({detail}) => tablesEditor.highlights(detail));
tableColumnFormatPanel.addEventListener('folio-table-column-format-edit', ({detail}) => tablesEditor.columnFormat(detail));

const arrangement = arrangementSession({
  current: () => scene && model ? {
    items: layerItems(), selected, owner: page(), inGroup: Boolean(activeGroup()), master: inMasterStack(),
    blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(drag)
  } : null,
  painted: id => model.nodes.has(id), bounds, geometry: objectResizeGeometry,
  canResize: entry => !containsSpecimen(entry), layerHeight,
  refresh: refreshParagraph,
  replace(items, entries) {
    setLayerItems(items);
    selected = new Set(entries.map(entry => entry.id));
  },
  change, feedback, repaint: drawSelection
});

const repeatGrid = repeatGridSession({
  current: () => scene && model ? {
    report: scene, owner: page(), container: layerContainer(), layers: layerItems(), trail: location.groupTrail,
    selection: selectedItems(), selected, drawing: model, revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || drag || guideGesture.active)
  } : null,
  bounds,
  show: detail => one('folio-repeat-grid').dispatchEvent(new CustomEvent('folio-repeat-grid-open', {detail})),
  paste: (items, settings) => paste(items, settings),
  repaint: drawSelection
});

arrangePanel.addEventListener('folio-arrange-key', ({detail}) => arrangement.setKey(detail));
arrangePanel.addEventListener('folio-arrange-command', ({detail: {action, reference, key}}) =>
  arrangement.arrange(action, reference, key));
arrangePanel.addEventListener('folio-match-size', ({detail: {axis, key, proportional}}) =>
  arrangement.match(axis, key, proportional));
arrangePanel.addEventListener('folio-arrange-repeat', repeatGrid.open);

function matrixOf(entry) { return itemMatrix(entry); }

function refreshParagraph(entry, owner = page()) {
  const height = owner === page() && layerItems().includes(entry) ? layerHeight(entry) : drawingHeight(entry, owner);
  refreshCanvasParagraph(scene, entry, owner, height);
}

function presentPhotoCrop(state) {
  one('folio-photo-crop').dispatchEvent(new CustomEvent('folio-photo-crop-state', {detail: state}));
}

const photoCrop = photoEditSession({
  paper,
  current: () => scene && model ? {
    report: scene, owner: page(), selection: selectedItems(), drawing: model, revision: history.revision,
    inDefinition: inDefinition(), inGroup: Boolean(activeGroup()), previewLinks,
    dragging: Boolean(drag), guideActive: guideGesture.active, guideSelected: Boolean(activeGuide())
  } : null,
  layer: item,
  layerHeight,
  recordRow: editorRecordRow,
  refreshPhoto: refreshRecordPhotoPreview,
  prepareCrop() {
    setTool('select');
    if (previewLinks) {
      previewLinks = false;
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
  showLayoutGuides: () => { layoutGuides = true; },
  focusViewport: () => viewport.focus({preventScroll: true}),
  feedback
});
const {open: openPhotoCrop, clear: clearPhotoCrop, close: closePhotoCrop,
  beginPan: beginCropPan, endPan: finishCropPan, movePan: moveCropPan} = photoCrop;
one('folio-photo-placement').addEventListener('folio-photo-placement-edit', ({detail}) => photoCrop.place(detail));
one('folio-photo-crop').addEventListener('folio-photo-crop-edit', ({detail}) => photoCrop.edit(detail));

const styleLibrary = paragraphStyleSession({
  current: () => scene, change, refreshParagraph,
  show: detail => one('folio-paragraph-styles').dispatchEvent(new CustomEvent('folio-paragraph-styles-open', {detail}))
});

function focusParagraphSource(id) {
  paragraphInspectorPanel.dispatchEvent(new CustomEvent('folio-paragraph-inspector-focus', {detail: id}));
}

const paragraphEditor = paragraphEditorCommands({
  current: () => scene ? {report: scene, owner: page(), selection: selectedItems(), revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || drag), inDefinition: inDefinition()} : null,
  layer: item,
  screen(id) {
    const root = model?.root.getScreenCTM(), layer = model?.nodes.get(id)?.outer.getScreenCTM();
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
paragraphInspectorPanel.addEventListener('folio-paragraph-inspector-edit', ({detail: {id, command}}) => paragraphEditor.edit(id, command));
textFitPanel.addEventListener('folio-grow-paragraph', ({detail: {id}}) => paragraphEditor.grow(id));
textFitPanel.addEventListener('folio-text-fit-command', ({detail: {id, minimum}}) => paragraphEditor.fit(id, minimum));
textFitPanel.addEventListener('folio-paragraph-protection-command', ({detail: {id, enabled}}) => paragraphEditor.protect(id, enabled));
textFitPanel.addEventListener('folio-typography-measure-command', ({detail: {id, property, value}}) => paragraphEditor.measure(id, property, value));
textFitPanel.addEventListener('folio-typography-command', ({detail: {id, setting, enabled}}) => paragraphEditor.toggle(id, setting, enabled));

function replaceTextMatches(matches, replacement) {
  const plan = planTextReplacement(scene, matches, replacement);
  if (plan.count) change(() => {
    for (const {entry, owner} of plan.apply()) refreshParagraph(entry, owner);
  }, plan.count === 1 ? 'Text replaced' : plan.count + ' matches replaced');
  return plan.count;
}

lineTypographyPanel.addEventListener('folio-line-typography-edit', ({detail: {id, command}}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || drag) return;
  if (command.type === 'edit-on-page') {
    if (editableLine(entry)) editLineOnPage(entry);
    return;
  }
  const plan = planLineTypography(entry, command, layerHeight(entry), page().width);
  if (!plan) return;
  if (plan.error) feedback(plan.error);
  else change(plan.apply, plan.message);
});

const textEditor = canvasTextEditor({
  current: () => ({report: scene, revision: history.revision}),
  snapshot,
  refreshParagraph,
  preview() {
    reflowText(scene, editorRecordRow);
    render();
  },
  restore(before) {
    scene = before.scene;
    reflowText(scene, editorRecordRow);
    refreshTextSearch();
    render();
  },
  render, change, commit, feedback
});

function editLineOnPage(entry) {
  const detail = textEditor.line(entry, model.nodes.get(entry.id)?.outer);
  if (!detail) return;
  model.overlay.replaceChildren();
  one('folio-line-editor').dispatchEvent(new CustomEvent('folio-line-editor-open', {detail}));
}

function positionLineEditor() {
  if (lineDialog.open) one('folio-line-editor').dispatchEvent(new Event('folio-line-editor-position'));
}

function editOnPage(entry) {
  const detail = textEditor.paragraph(entry, model.nodes.get(entry.id)?.outer, localBounds(entry.id));
  if (detail) one('folio-page-text-editor').dispatchEvent(new CustomEvent('folio-page-text-editor-open', {detail}));
}

const chartPanels = chartPanelCommands({
  selection: selectedItems,
  tables: () => scene.tables,
  blocked: includeDrag => Boolean(activeGuide() || photoCrop.draft || (includeDrag && drag)),
  change,
  openTable: tablesEditor.openSheet,
  drawRange() {
    flowCommands.clear();
    setTool('chart-range');
    feedback('Drag across the dates or categories to highlight them.');
  },
  feedback
});
chartTablePanel.addEventListener('folio-chart-table-edit', ({detail: {id, table}}) => chartPanels.table(id, table));
markPlotPanel.addEventListener('folio-mark-plot-edit', ({detail: {id, plot, total}}) => chartPanels.marks(id, plot, total));
linePlotPanel.addEventListener('folio-line-plot-edit', ({detail: {id, ...edit}}) => chartPanels.line(id, edit));
chartScalePanel.addEventListener('folio-chart-legend-edit', ({detail: {id, placement}}) => chartPanels.legend(id, placement));
chartScalePanel.addEventListener('folio-chart-scale-edit', ({detail: {id, ...edit}}) => chartPanels.scale(id, edit));
chartInspectorPanel.addEventListener('folio-chart-inspector-edit', ({detail: {id, command}}) => chartPanels.inspector(id, command));
chartAppearancePanel.addEventListener('folio-chart-appearance-edit', ({detail: {id, command}}) => chartPanels.appearance(id, command));

function containsSpecimen(entry) {
  return [...walkItems([entry])].some(item => item.leafSpecimen);
}

function presentSpecimenResults(entry) {
  const config = entry?.specimenResults;
  const binding = config?.binding;
  const table = binding && scene.tables[binding.tableId];
  const detail = config && !entry.locked ? {
    id: entry.id, tableId: binding?.tableId ?? '', issue: readSpecimenResults(config, scene.tables).issue,
    tables: Object.entries(scene.tables).filter(([id, table]) => table.columns.length >= resultsFields.length
      || id === binding?.tableId).map(([id, table]) => ({id, label: table.name})),
    columns: (table?.columns ?? []).map(({id, label}) => ({id, label})),
    fields: resultsFields.map(([key, label]) => ({key, label, value: binding?.columns[key] ?? ''}))
  } : null;
  specimenResultsPanel.dispatchEvent(new CustomEvent('folio-specimen-results-state', {detail}));
}

specimenResultsPanel.addEventListener('folio-specimen-results-edit', ({detail: {id, key, value}}) => {
  const entries = selectedItems(), entry = entries[0], config = entry?.specimenResults;
  if (!config || entries.length !== 1 || entry.id !== id || entry.locked || photoCrop.draft || activeGuide()) return;
  const binding = config.binding, table = binding && scene.tables[binding.tableId];
  if (key === 'edit' && table) {
    tablesEditor.openSheet(binding.tableId);
  } else if (key === 'source' && (!value || Object.hasOwn(scene.tables, value))) {
    change(() => {config.binding = value ? specimenResultsBinding(value, scene.tables[value]) : null;},
      'Specimen results source updated');
  } else if (table && resultsFields.some(([field]) => field === key) &&
    (!value || table.columns.some(column => column.id === value))) {
    change(() => {binding.columns[key] = value;}, 'Specimen results mapping updated');
  }
});

specimenInspectorPanel.addEventListener('folio-specimen-inspector-edit', ({detail: {id, command}}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || drag) return;
  if (command.type === 'detach-text') {
    const link = specimenTextLink(entry);
    if (link) change(link.detach, link.specimen ? 'Specimen text detached' : 'Paragraph detached');
    return;
  }
  const specimen = entry.leafSpecimen;
  if (!specimen) return;
  if (command.type === 'open-source') {
    if (specimen.tableBinding) tablesEditor.openSheet(specimen.tableBinding.tableId);
    return;
  }
  if (command.type === 'open-results') {
    const source = specimenResultSource(scene.pages, specimen.resultsSource);
    if (source && !specimen.tableBinding) flowCommands.reveal(source.index, source.entry);
    return;
  }
  const plan = planSpecimenEdit(specimen, command, scene.pages, scene.tables);
  if (!plan) return;
  if (plan.error) feedback(plan.error);
  else change(() => {entry.leafSpecimen = plan.specimen;}, plan.message);
});

leaseInspectorPanel.addEventListener('folio-lease-inspector-edit', ({detail: {id, command}}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || drag) return;
  if (command.type === 'open-lease' || command.type === 'detach-lease') {
    const link = linkedLease(entry, scene.pages);
    if (!link) return;
    if (command.type === 'detach-lease') change(link.detach, 'Lease scenario text detached');
    else if (link.target) flowCommands.reveal(link.index, link.target);
    return;
  }
  const study = entry.reserveStudy;
  if (!study) return;
  if (command.type === 'summary') {
    if (study.terms) insertReserveParagraphs(entry, 'summary');
    return;
  }
  if (command.type === 'open-table') {
    if (study.tableBinding) tablesEditor.openSheet(study.tableBinding.tableId);
    return;
  }
  const plan = planLeaseEdit(study, scene.tables, command);
  if (!plan) return;
  if (plan.error) feedback(plan.error);
  else change(() => { entry.reserveStudy = plan.study; }, plan.message);
});

function presentLeasePlacement(entry) {
  const study = entry?.reserveStudy;
  leasePresentation.dispatchEvent(new CustomEvent('folio-lease-state', {detail:
    study?.terms && !entry.locked ? {id: entry.id, legend: study.presentation?.legend !== false,
      assumptions: study.presentation?.assumptions !== false} : null}));
}

leasePresentation.addEventListener('folio-lease-presentation', ({detail: {id, choice, enabled}}) => {
  if (photoCrop.draft || activeGuide()) return;
  const entries = selectedItems(), entry = entries[0];
  if (entries.length !== 1 || entry.id !== id || entry.locked || !entry.reserveStudy?.terms) return;
  const study = entry.reserveStudy;
  if ((choice === 'legend' || choice === 'assumptions') && typeof enabled === 'boolean') {
    change(() => {
      study.presentation = {legend: true, assumptions: true, ...study.presentation, [choice]: enabled};
    }, 'Lease presentation updated');
    return;
  }
  if (choice === 'alternatives' || choice === 'method') insertReserveParagraphs(entry, choice);
});

function insertReserveParagraphs(entry, choice) {
  const {reserveSource, entries, message} = leaseParagraphs(page(), entry.reserveStudy, choice,
    choice === 'summary' ? bounds(entry.id) : null);
  change(() => {
    entry.reserveStudy.id = reserveSource;
    layerItems().push(...entries);
    selected = new Set([entries.at(-1).id]);
  }, message);
}

sampleFigurePanel.addEventListener('folio-sample-figure-edit', ({detail: {id, command}}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || drag) return;
  if (command.type === 'open-dispatch' || command.type === 'detach-dispatch') {
    const link = dispatchLink(scene, entry);
    if (!link) return;
    if (command.type === 'detach-dispatch') change(link.detach, 'Dispatch data detached');
    else if (link.source) flowCommands.reveal(link.source.index, link.source.entry);
    return;
  }
  if (!entry.figure) return;
  if (command.type === 'copy-page') {
    if (inDefinition() || scene.pages.length >= 30) return;
    const {page: copy, tableId, table, frame} = copyFigureToDataPage(page(), entry);
    change(() => {
      scene.tables[tableId] = table;
      scene.pages.splice(++location.pageIndex, 0, copy);
      selected = new Set([frame.id]);
    }, 'Figure values copied');
    return;
  }
  const plan = planFigureEdit(scene, entry, layerHeight(entry), command);
  if (!plan) return;
  if (plan.error) feedback(plan.error);
  else change(plan.apply, plan.message);
});

function finishPen(closed) {
  const entry = completePenPath(penPoints, closed, activeHeight());
  if (!entry) {
    feedback(closed ? 'Place at least three points for a closed shape.' : 'Place at least two points.');
    return;
  }
  penPoints = []; penHover = null;
  addObject(entry);
}
function presentGraphicSlots(entry) {
  graphicSlotsPanel.dispatchEvent(new CustomEvent('folio-graphic-slots-state', {detail: graphicsEditor.slots(entry)}));
}

graphicSlotsPanel.addEventListener('folio-graphic-slots-edit', ({detail: {entryId, ...edit}}) => graphicsEditor.editSlot(entryId, edit));

const appearanceClipboard = appearanceSession({
  current: () => scene ? {
    report: scene, container: layerContainer(), selection: selectedItems(), revision: history.revision,
    blocked: Boolean(photoCrop.draft || activeGuide() || drag || guideGesture.active)
  } : null,
  change, feedback, layerHeight, refreshParagraph,
  present: detail => one('folio-appearance-clipboard').dispatchEvent(new CustomEvent('folio-appearance-state', {detail}))
});

const pathsEditor = vectorEditor({
  current: () => ({report: scene, owner: page(), selection: selectedItems(), root: model.root,
    tool, picked: pickedNode, blocked: Boolean(photoCrop.draft || activeGuide()), dragging: Boolean(drag)}),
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
shapeStylePanel.addEventListener('folio-shape-style-edit', ({detail: {command, value}}) => pathsEditor.shapeStyle(command, value));
one('folio-stacked-fade').addEventListener('folio-stacked-fade-edit', ({detail: {id, changes}}) => pathsEditor.editFade(id, changes));
pathAppearancePanel.addEventListener('folio-path-appearance-edit', ({detail: {id, command}}) => pathsEditor.editAppearance(id, command));
one('folio-path-geometry').addEventListener('folio-path-geometry-edit', ({detail: {id, command}}) => pathsEditor.editGeometry(id, command));

function point(event) {
  return canvasPoint(event, model.editRoot);
}
function setTool(next) {
  if (photoCrop.draft) closePhotoCrop(false);
  if (next !== 'pen') {penPoints = []; penHover = null;}
  const leavePreview = next !== 'select' && previewLinks;
  if (leavePreview) previewLinks = false;
  if (next !== 'nodes') pickedNode = null;
  tool = next;
  document.querySelectorAll('[data-tool]').forEach(button => button.classList.toggle('active', button.dataset.tool === tool));
  paper.style.cursor = tool === 'select' ? '' : 'crosshair';
  if (model) renderAlignmentGuides();
  if (tool === 'pen') feedback('Click points or drag curve handles. Click the first point to close, or press Enter for an open path.');
  if (tool === 'nodes') feedback('Select a vector path, then drag an anchor or its handle.');
  if (tool === 'gradient') feedback('Drag on the page from the start color toward the end color.');
  if (tool === 'link') feedback('Draw an area on the page, then choose its destination.');
  if (tool === 'specimen') feedback('Click where the base of the leaf blade should sit.');
  if (tool === 'reserve') feedback('Click where the lease comparison should start.');
  if (leavePreview) render();
  else if (model) drawSelection();
}

facingPaper.addEventListener('pointerdown', event => {
  if (!facing || event.button !== 0 || drag || guideGesture.active) return;
  const hit = canvasHit(event);
  const index = facing.index;
  activatePage(index);
  if (!previewLinks) beginCanvasDrag(event, hit);
});

paper.addEventListener('pointerdown', event => beginCanvasDrag(event, canvasHit(event)));

function beginCanvasDrag(event, hit) {
  if (!scene || event.button !== 0 || drag) return;
  if (photoCrop.draft) {beginCropPan(event); return;}
  const at = point(event);
  if (!at) return;
  drag = beginCanvasGesture(event, hit, at, {
    paper, tool, align, editingScale, page, scoped: !!location.groupTrail.length, inDefinition: inDefinition(),
    graphics: scene.graphics, tables: scene.tables, layoutGuides,
    snapReferences: canvasSnapReferences,
    columnEdges: pageColumnEdges, layers: layerItems, layerBounds, localBounds, layer: item, selectedItems,
    selection: () => selected, choose, linkExistingFrame: flowCommands.link, snapshot, penPoints, finishPen, inspectorPivot,
    editableMaskPoints: pathsEditor.maskPoints, addObject, useSelectTool: () => setTool('select'), feedback
  });
  if (drag?.type === 'pen') {
    penPoints.push(drag.anchor);
    penHover = null;
    drawSelection();
  } else if (drag?.type === 'node') {
    pickedNode = {id: drag.entry.id, index: drag.index};
    renderInspector();
    drawSelection();
  } else if (drag?.type === 'chart-range') {
    drawSelection();
    paintChartRange(model.overlay, drag);
  }
}
function nearest(value) { return nearestRulerTick(value, rulerUnit); }
const align = n => snap && !location.groupTrail.length ? nearest(n) : n;

function canvasSnapReferences(owner, view) {
  return snapReferences(owner, scene.masters.find(entry => entry.id === owner.masterId), view);
}

function canvasDragOptions() {
  return {
    layoutGuides, scale, facing: previewLinks || location.groupTrail.length ? null : facing, facingPaper,
    snapToGrid: snap ? (grid && !location.groupTrail.length ? nearest : value => value) : null,
    snapReferences: layoutGuides ? canvasSnapReferences : null
  };
}

paper.addEventListener('pointermove', event => {
  if (photoCrop.draft) {moveCropPan(event); return;}
  if (!drag) {
    if (tool === 'pen' && penPoints.length) {
      penHover = point(event);
      drawSelection();
    }
    return;
  }
  if (drag.pointer.id !== event.pointerId) return;
  const at = point(event);
  if (!at) return;
  advanceCanvasDrag(drag, event, at, {
    ...canvasDragOptions(), drawing: model, reflow: dragReflow, align, editingScale, layerHeight,
    layers: layerItems, revisedMask: pathsEditor.reviseMask, drawSelection, updateFlowOverlay
  });
});

paper.addEventListener('pointerup', event => {
  if (photoCrop.draft?.pan?.id === event.pointerId) {finishCropPan(); return;}
  if (drag?.pointer.id !== event.pointerId) return;
  const current = drag; drag = null;
  dragReflow.cancel();
  finishCanvasDrag(current, event, {
    ...canvasDragOptions(), page, point: () => point(event), layers: layerItems, layerBounds, align, editingScale, activeHeight,
    transfer(index, selection) {
      location.pageIndex = index;
      selected = selection;
    },
    restore(before) {
      scene = before.scene;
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
      reflowTables(scene);
      render();
    },
    commit, change, feedback
  });
});
function cancelCanvasDrag() {
  if (!drag) return;
  const current = drag;
  drag = null;
  cancelCanvasGesture(current, paper, facingPaper, dragReflow, penPoints, before => { scene = before.scene; });
  render();
  refreshTextSearch();
}
paper.addEventListener('pointercancel', event => {
  if (photoCrop.draft?.pan?.id === event.pointerId) finishCropPan(true);
  else if (drag?.pointer.id === event.pointerId) cancelCanvasDrag();
});
paper.addEventListener('lostpointercapture', event => {
  if (photoCrop.draft?.pan?.id === event.pointerId) finishCropPan(true);
  else if (drag?.pointer.id === event.pointerId && !canvasPointerCaptured(paper, drag.pointer)) cancelCanvasDrag();
});
paper.addEventListener('dblclick', event => {
  if (photoCrop.draft) return;
  const id = canvasHit(event);
  if (id) choose(id, false);
  const entry = id && item(id);
  if (entry?.tableFrame && !entry.locked) tablesEditor.openSheet(entry.tableFrame.tableId);
  else if (entry?.textBlock && !entry.locked) editOnPage(entry);
  else if (editableLine(entry)) editLineOnPage(entry);
  else if (entry?.children) editGroup(entry);
  else if (entry?.kind === 'image') openPhotoCrop(entry);
  else one('#properties').querySelector('textarea')?.focus();
});

function placeText(at, rect, columnX) {
  const block = {text: 'New text', x: rect?.x ?? columnX ?? align(at.x), baseline: align(at.y), width: rect?.width ?? 250,
    height: rect?.height ?? 105, size: 24, leading: 30, font: 0, color: 0x192940};
  if (rect) block.baseline = numeric(rect.y + block.baseline - textFrameBounds(block).y);
  const entry = newItem('paragraph', 'New text', paragraphCommands(block, activeHeight()));
  entry.textBlock = block;
  addObject(entry);
  focusParagraphSource(entry.id);
}

function addObject(entry) {
  change(() => {layerItems().push(entry); selected = new Set([entry.id]);}, 'Object added');
  setTool('select');
}

const openReportColors = reportColorSession({
  current: () => scene ? {report: scene, pageIndex: location.pageIndex, revision: history.revision} : null,
  thumbnail: (entry, index, colorOverrides) => renderPage(entry, {...renderOptions(entry, index), colorOverrides}).root,
  show: detail => one('folio-report-colors').dispatchEvent(new CustomEvent('folio-report-colors-open', {detail})),
  change
});

function removeSelection() {
  if (!selectedItems().some(entry => !entry.locked)) return;
  change(() => {
    setLayerItems(layerItems().filter(entry => entry.locked || !selected.has(entry.id)));
    selected.clear();
  }, 'Selection deleted');
}

const paste = artworkPaste({
  current: () => scene ? {
    report: scene, projectId, owner: page(), container: layerContainer(), layers: layerItems(), trail: location.groupTrail,
    scope: inGraphic() ? 'graphic' : inMaster() ? 'master' : 'page'
  } : null,
  change,
  select: ids => {selected = new Set(ids);},
  feedback
});

function duplicateSelection() { paste(withPhotoCaptions(selectedItems())); }

function applyLayerOrder(next, selection = selected) {
  const owner = layerContainer();
  if (!next || next.every((entry, index) => entry === layerItems(owner)[index])) return;
  change(() => {
    setLayerItems(next, owner);
    selected = new Set(selection);
  }, 'Layer order changed');
}

function moveLayers(move, selection = selected) {
  applyLayerOrder(orderLayers(layerItems(), selection, move, inMasterStack()), selection);
}

const layerGesture = layerGestures({
  nav,
  scope: () => scene && location.tab === 'layers' ? {owner: layerContainer(), items: layerItems(), selected, master: inMasterStack()} : null,
  move: moveLayers,
  apply: applyLayerOrder
});

one('#folio-navigator').addEventListener('folio-navigator-command', ({detail: {command, id, event}}) => {
  if (!scene) return;
  if (command === 'tab') {layerGesture.clear(); location.tab = id; renderNav(); return;}
  if (command === 'page') {activatePage(id); return;}
  if (command === 'master') {editMaster(id); return;}
  if (command === 'dragover') {layerGesture.over(event); return;}
  if (command === 'dragleave') {layerGesture.leave(event); return;}
  if (command === 'drop') {layerGesture.drop(event); return;}
  if (command === 'dragend') {layerGesture.clear(); return;}
  const layer = item(id);
  if (!layer) return;
  switch (command) {
    case 'select':
      if (!flowCommands.link(layer, page())) choose(layer.id, event.shiftKey);
      break;
    case 'key':
      if (layer.children && !layer.locked && !layer.hidden && event.key === 'Enter' && event.ctrlKey) {
        event.preventDefault();
        event.stopPropagation();
        editGroup(layer);
      } else if (movableLayer(layer)) layerGesture.key(event, layer);
      break;
    case 'visibility':
      change(() => {layer.hidden = !layer.hidden;});
      break;
    case 'lock':
      change(() => {layer.locked = !layer.locked;});
      break;
    case 'dragstart':
      if (movableLayer(layer)) layerGesture.begin(event, layer);
      break;
  }
});

photoInspectorPanel.addEventListener('folio-photo-inspector-action', ({detail: {id, action}}) => {
  const [entry, ...others] = selectedItems();
  if (others.length || entry?.id !== id || entry.locked || photoCrop.draft || activeGuide() || drag) return;
  const image = entry.commands.find(command => command.op === 'image');
  if (!image) return;
  switch (action) {
    case 'replace': showImages(image); break;
    case 'resolution': resolution.open(scene, inDefinition() ? null : location.pageIndex); break;
    case 'edit-crop':
      if (editableCrop(entry, model.nodes.get(id))) openPhotoCrop(entry);
      break;
    case 'add-crop':
      if (!entry.crop && entry.kind === 'image') change(() => {
        entry.crop = beginCrop(entry, image, model.nodes.get(id)?.clipBounds);
      }, 'Crop controls ready');
      break;
  }
});

function showImages(command) {
  const detail = openImageLibrary({
    location: () => ({report: scene, container: layerContainer(), layers: layerItems(), height: activeHeight()}),
    change,
    select: entry => { selected = new Set([entry.id]); },
    finishPlacement: () => setTool('select'),
    locate: revealReportObject
  }, command);
  one('folio-image-library').dispatchEvent(new CustomEvent('folio-image-library-open', {detail}));
}

function swapPhotoPair(entries) {
  if (entries.some(entry => layerHidden(entry, scene.tables))) return null;
  return photoSourcePair(entries);
}

arrangePanel.addEventListener('folio-swap-photos', async () => {
  if (!scene || photoCrop.draft || activeGuide() || drag) return;
  const pair = swapPhotoPair(selectedItems());
  if (!pair) return;
  const owner = scene, container = layerContainer(), revision = history.revision;
  const active = () => scene === owner && layerContainer() === container && history.revision === revision
    && !photoCrop.draft && !activeGuide() && !drag
    && pair.every(({entry, command, key}) =>
      selected.has(entry.id) && entry.commands.includes(command) && command.text === key)
    && selected.size === pair.length;
  feedback('Opening photo sources…');
  try {
    const swaps = await preparePhotoSwap(pair, owner.images);
    if (!active()) return;
    change(() => {
      pair.forEach(({entry}, index) => {
        const {commands, crop} = swaps[index];
        entry.commands = commands;
        if (crop) entry.crop = crop;
      });
    }, 'Photo sources swapped');
  } catch {
    if (active()) feedback('A photo source could not be opened. Both frames kept their current photos.');
  }
});

function moveByKey(x, y) {
  const edit = model.editRoot.getScreenCTM(), root = model.root.getScreenCTM();
  if (!edit || !root) return;
  const delta = nudgeDirection(x, y, edit, root);
  const entries = moveOrigins(selectedItems());
  if (entries.length) change(() => moveArtwork(entries, delta.x, delta.y), 'Selection nudged');
}

document.addEventListener('keydown', event => {
  if (!scene || repeatGrid.active || proof.active || resolution.active || templateData.active) return;
  handleEditorKey(event, {
    viewport, tool, dragType: drag?.type, cropping: !!photoCrop.draft, cropPan: !!photoCrop.draft?.pan, panning: canvasView.panning,
    linking: !!flowCommands.pending, guideDrag: guideGesture.active, guideSelected: !!activeGuide(), selected: selected.size > 0
  }, runKeyboardCommand);
});

function runKeyboardCommand(command) {
  switch (command.type) {
    case 'cancel-pan': return canvasView.cancel();
    case 'palette': return openCommandPalette();
    case 'cancel-crop-pan': finishCropPan(true); break;
    case 'close-crop': closePhotoCrop(command.apply); break;
    case 'nudge-crop':
      photoCrop.nudge(command.x, command.y);
      break;
    case 'find': openTextSearch(); break;
    case 'appearance': return command.paste ? appearanceClipboard.paste() : appearanceClipboard.copy();
    case 'cancel-link': flowCommands.cancel(); break;
    case 'cancel-guide': guideGesture.cancel(); break;
    case 'cancel-drag': cancelCanvasDrag(); break;
    case 'cancel-chart-range':
      if (drag?.type === 'chart-range') {
        cancelCanvasDrag();
      }
      setTool('select');
      break;
    case 'remove-guide': removeGuide(activeGuide()); break;
    case 'action': action(command.name); break;
    case 'duplicate': duplicateSelection(); break;
    case 'group': {
      const [entry] = selectedItems();
      if (command.expand && entry) arrangement.ungroup(entry);
      else arrangement.group();
      break;
    }
    case 'copy': clipboard = copyArtwork(withPhotoCaptions(selectedItems()), scene, projectId); break;
    case 'paste':
      if (!clipboard?.items.length) return false;
      paste(clipboard.items, {source: clipboard.resources, sourceProject: clipboard.projectId});
      return true;
    case 'hand': return canvasView.startTemporary();
    case 'fit-selection': fitSelection(); break;
    case 'finish-pen': finishPen(false); break;
    case 'edit-line': {
      const [entry] = selectedItems();
      if (selected.size !== 1 || !editableLine(entry)) return false;
      editLineOnPage(entry);
      return true;
    }
    case 'remove-pen-point': penPoints.pop(); drawSelection(); break;
    case 'delete': removeSelection(); break;
    case 'clear-selection':
      if (location.groupTrail.length && tool === 'select' && !flowCommands.pending) {exitGroup(); break;}
      flowCommands.clear();
      choose(null, false);
      setTool('select');
      break;
    case 'tool': setTool(command.name); break;
    case 'nudge': moveByKey(command.x, command.y); break;
  }
}

const openPdfSource = pdfSourceSession({
  current: () => scene ? {report: scene, id: projectId, page: page(), pageIndex: location.pageIndex,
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

function viewLocalPdf(file, sourceIndex) {
  return openPdfSource(file, sourceIndex);
}

function download(blob, extension, title = scene.title, originalName) {
  const anchor = document.createElement('a');
  const url = URL.createObjectURL(blob);
  anchor.href = url;
  anchor.download = originalName ?? ((title.toLowerCase().replace(/[^a-z0-9]+/g, '-').replace(/^-|-$/g, '') || 'report') + extension);
  anchor.click();
  setTimeout(() => URL.revokeObjectURL(url), 1500);
}

function downloadProject(report, title = report.title) {
  const source = report === scene && recordPreviewChoices.size ? portableProjectSnapshot(report) : report;
  download(new Blob([JSON.stringify(source)], {type: 'application/json'}), '.folio.json', title);
}

const reportOutput = editorOutput({
  current: () => ({report: scene, pageIndex: location.pageIndex}),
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
  exportBusy: busy => { one('[data-action=export]').disabled = busy; },
  download,
  feedback
});
const {show: showPreflight, run: runPreflight, openProof: openReportProof} = reportOutput;

function reviewExport(issues, output) {
  showPreflight('export', output, issues);
}

preflightPanel.addEventListener('folio-preflight-action', ({detail}) => reportOutput.respond(detail));
preflightDialog.addEventListener('close', () => {
  if (!preflightDialog.open) reportOutput.close();
});

const templateConnection = templateDataSession({
  current: () => ({report: scene, page: page(), pageIndex: location.pageIndex, revision: history.revision, canPlace: !inDefinition() && !activeGroup()}),
  activatePage,
  revealObject: revealReportObject,
  replaceReport: report => { scene = report; },
  select: entry => { selected = new Set([entry.id]); },
  useSelectTool: () => setTool('select'),
  recordKey: owner => records.previewed(owner)?.key,
  change,
  openProof: proof.open,
  showPreflight,
  download
});
const templateData = {
  open(report) {
    one('folio-template-data').dispatchEvent(new CustomEvent('folio-template-open', {detail: templateConnection(report)}));
  },
  get active() { return one('#template-data').open; }
};

const showFontLibrary = fontLibrarySession({
  current: () => scene, change,
  show: detail => one('folio-font-library').dispatchEvent(new CustomEvent('folio-font-library-open', {detail}))
});

function openCommandPalette() {
  if (!scene || drag || guideGesture.active || photoCrop.draft?.pan || canvasView.panning || document.querySelector('dialog[open]')) return false;
  const commands = commandPaletteButtons(document, () => Boolean(photoCrop.draft));
  one('folio-command-palette').dispatchEvent(new CustomEvent('folio-command-palette-open', {detail: commands}));
  return true;
}

function action(name) {
  if (name === 'commands') {openCommandPalette(); return;}
  if (photoCrop.draft && !cropViewActions.has(name)) {
    feedback('Apply or cancel the photo crop first.');
    return;
  }
  if (name === 'open') { one('#open-file').click(); return; }
  if (name === 'new') { openNewReport(); return; }
  if (!scene) return;
  switch (name) {
    case 'copy-appearance': appearanceClipboard.copy(); break;
    case 'paste-appearance': appearanceClipboard.paste(); break;
    case 'undo': restore('undo'); break;
    case 'redo': restore('redo'); break;
    case 'find': openTextSearch(true); break;
    case 'save':
      downloadProject(scene);
      feedback('Editable project saved');
      break;
    case 'versions': openProjectVersions(); break;
    case 'template-data': templateData.open(scene); break;
    case 'organize-pages': openPageOrganizer(); break;
    case 'colors': openReportColors(); break;
    case 'preflight': runPreflight('check'); break;
    case 'proof': openReportProof(); break;
    case 'export': runPreflight('export'); break;
    case 'add-page':
      if (location.groupTrail.length) exitGroup();
      else if (inGraphic()) graphicsEditor.leave();
      else if (location.tab === 'masters') addMaster();
      else if (inMaster()) returnToPage();
      else addPage(false);
      break;
    case 'import-pages': one('#import-pages-file').click(); break;
    case 'page-field': addPageField(); break;
    case 'insert-contents': addContents(); break;
    case 'grid':
      grid = !grid;
      one('[data-action=grid]').setAttribute('aria-pressed', String(grid)); render(); break;
    case 'layout-guides':
      layoutGuides = !layoutGuides;
      if (!layoutGuides) location.activeGuideId = null;
      render();
      break;
    case 'preview-links':
      previewLinks = !previewLinks;
      if (previewLinks) { location.groupTrail = []; flowCommands.clear(); selected.clear(); setTool('select'); }
      render();
      if (previewLinks) feedback('Click a page link to test its destination.');
      break;
    case 'show-flow':
      showFrameFlow = !showFrameFlow;
      one('[data-action=show-flow]').setAttribute('aria-pressed', String(showFrameFlow));
      drawSelection();
      break;
    case 'facing-pages':
      facingPages = !facingPages;
      render();
      if (facing) revealActiveInSpread();
      break;
    case 'snap':
      snap = !snap;
      one('[data-action=snap]').setAttribute('aria-pressed', String(snap)); break;
    case 'fit': if (!drag && !guideGesture.active) zoomCanvas(0); break;
    case 'zoom-in': zoomBy(1.2); break;
    case 'zoom-out': zoomBy(1 / 1.2); break;
    case 'zoom-selection': fitSelection(); break;
    case 'table':
      if (inDefinition()) break;
      one('folio-insert-table').dispatchEvent(new CustomEvent('folio-insert-table-open', {detail: settings => {
        if (tablesEditor.insert(settings)) setTool('select');
      }}));
      break;
    case 'fonts':
      showFontLibrary();
      break;
    case 'chart': addObject(chartItem({...page(), height: activeHeight()})); break;
    case 'specimen-results': {
      if (inDefinition()) break;
      const entry = newItem('table', 'Specimen results matrix', []);
      entry.specimenResults = {binding: null};
      addObject(entry);
      break;
    }
    case 'watermark':
      openWatermark();
      break;
    case 'image': showImages(); break;
    case 'graphics': graphicsEditor.showLibrary(); break;
  }
}

try {
  await loadFontMetrics();
} catch (error) {
  feedback(error.message);
  throw error;
}

await session.start(templates, () => localStorage, records => {
  for (const record of records) template.add(new Option(record.title || 'Untitled report', record.id));
});
await document.fonts.ready;
if (scene) drawSelection();
