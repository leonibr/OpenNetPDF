import type {appearanceSession} from './appearance-session.js';
import type {arrangementSession} from './arrangement-session.js';
import type {captionEditor} from './caption-editor.js';
import {chartPanelStates} from './chart-panels.js';
import {layoutContents} from './contents.js';
import {fontChoices} from './fonts.js';
import type {graphicSession} from './graphic-session.js';
import {inspectorDetails} from './inspector-details.js';
import {layerPropertyState} from './layer-properties.js';
import {lineTypographyState} from './line-typography.js';
import {selectionActions} from './object-arrangement.js';
import {canResizeArtwork, type objectInspector} from './object-inspector.js';
import type {pagePreview} from './page-preview.js';
import type {pageSetup} from './page-setup.js';
import {canGrowParagraph} from './paragraph-commands.js';
import {paragraphInspectorState} from './paragraph-inspector.js';
import {minCharacterWidth, maxCharacterWidth, maxParagraphIndent} from './paragraph-styles.js';
import type {photoAuthoring} from './photo-authoring.js';
import type {photoEditSession} from './photo-edit-session.js';
import type {EditableProject} from './project-state.js';
import type {recordEditor} from './record-editor.js';
import type {sampleReportEditor} from './sample-report-editor.js';
import type {SceneLayer, ScenePage, TextBlock} from './scene-model.js';
import {tablePanelStates} from './table-editor.js';
import {fittedTextSize, omittedParagraphText} from './text-layout.js';
import {shapeStylePanelState, type vectorEditor} from './vector-editor.js';

type PhotoEditor = ReturnType<typeof photoEditSession>;
type PathsEditor = ReturnType<typeof vectorEditor>;
type State = {
  report: EditableProject;
  owner: ScenePage;
  entries: SceneLayer[];
  cropping: boolean;
  guiding: boolean;
  inGroup: boolean;
  inMaster: boolean;
  inGraphic: boolean;
  editingNodes: boolean;
  linking: boolean;
  picked: Parameters<PathsEditor['panels']>[2];
};
type Options = {
  document: Document;
  current: () => State | null;
  scope: () => {kind: 'group' | 'master' | 'graphic'; owner: {id?: string; name: string}} | null;
  layerHeight: (entry: SceneLayer) => number;
  activeHeight: () => number;
  presentPageProperties: () => void;
  presentGuideInspector: () => void;
  appearance: Pick<ReturnType<typeof appearanceSession>, 'present'>;
  arrangement: Pick<ReturnType<typeof arrangementSession>, 'select'>;
  transform: Pick<ReturnType<typeof objectInspector>, 'geometry' | 'present'>;
  photos: Pick<ReturnType<typeof photoAuthoring>, 'swapPair'>;
  crop: Pick<PhotoEditor, 'panelState'>;
  paths: Pick<PathsEditor, 'panels'>;
  captions: Pick<ReturnType<typeof captionEditor>, 'state'>;
  graphics: Pick<ReturnType<typeof graphicSession>, 'slots'>;
  previews: Pick<ReturnType<typeof pagePreview>, 'contents'>;
  sample: Pick<ReturnType<typeof sampleReportEditor>, 'panels'>;
  records: Pick<ReturnType<typeof recordEditor>, 'visibilityState' | 'repeatState' | 'photoState'>;
  setup: Pick<ReturnType<typeof pageSetup>, 'pageStates' | 'columnState' | 'baselineState'>;
};

const kinds: Partial<Record<SceneLayer['kind'], string>> = {
  paper: 'Paper', shape: 'Shape', text: 'Text', paragraph: 'Paragraph', group: 'Group', vector: 'Vector path',
  table: 'Table', chart: 'Chart', image: 'Image', watermark: 'Watermark', specimen: 'Leaf specimen',
  link: 'Link area', graphic: 'Reusable graphic', contents: 'Table of contents'
};

function editableParagraph(entry: SceneLayer | null): entry is SceneLayer & {textBlock: TextBlock} {
  return Boolean(entry?.textBlock && !entry.locked);
}

export function editorInspector(options: Options) {
  const panels = new Map<string, Element>();
  function publish(selector: string, event: string, detail: unknown) {
    let panel = panels.get(selector);
    if (!panel) {
      panel = options.document.querySelector(selector)!;
      panels.set(selector, panel);
    }
    panel.dispatchEvent(new CustomEvent(event, {detail}));
  }

  return function renderInspector() {
    const state = options.current();
    if (!state) return;
    const {report, owner, entries, cropping, guiding, inGroup, inMaster, inGraphic, editingNodes, linking, picked} = state;
    const definition = inMaster || inGraphic;
    const canArrange = !cropping && !guiding;
    const entry = entries.length === 1 ? entries[0] : null;
    const editable = canArrange && entry && !entry.locked ? entry : null;
    const active = canArrange ? entry : null;

    publish('folio-selection-actions', 'folio-selection-actions-state', canArrange
      ? selectionActions(report, entries, {width: owner.width, height: options.activeHeight()}) : null);
    options.appearance.present(canArrange ? entries : []);
    const arrangeable = canArrange ? options.arrangement.select() : [];
    const objects = arrangeable.map(item => {
      const geometry = arrangeable.length > 1 ? options.transform.geometry(item) : null;
      return {id: item.id, name: item.name, locked: Boolean(item.locked || item.captionAnchor),
        scalable: canResizeArtwork(item), dimensions: geometry?.dimensions ?? null};
    });
    publish('folio-arrange', 'folio-arrange-state', {objects, page: canArrange && !inGroup, repeat: canArrange && objects.length > 0
      && objects.length === entries.length && arrangeable.every(item => !item.locked),
      swapPhotos: canArrange && Boolean(options.photos.swapPair(entries))});

    const photo = options.crop.panelState(entry, canArrange);
    publish('folio-photo-crop', 'folio-photo-crop-state', photo.crop);
    publish('folio-photo-inspector', 'folio-photo-inspector-state', photo.photo);
    publish('folio-photo-placement', 'folio-photo-placement-state', photo.placement);
    const paths = options.paths.panels(active, editingNodes, picked);
    publish('folio-path-geometry', 'folio-path-geometry-state', paths.geometry);
    publish('folio-path-appearance', 'folio-path-appearance-state', paths.appearance);
    publish('folio-stacked-fade', 'folio-stacked-fade-state', paths.fade);
    publish('folio-photo-caption', 'folio-caption-state', options.captions.state());
    publish('folio-shape-style', 'folio-shape-style-state', shapeStylePanelState(report, canArrange ? entries : []));
    publish('folio-layer-properties', 'folio-layer-properties-state', editable ? layerPropertyState(editable, report.pages) : null);
    publish('folio-graphic-slots', 'folio-graphic-slots-state', options.graphics.slots(editable));
    options.transform.present(active);

    const table = tablePanelStates(report, active);
    publish('folio-table-frame-inspector', 'folio-table-frame-state', table.frame);
    publish('folio-table-print-view', 'folio-table-print-state', table.print);
    publish('folio-table-highlights', 'folio-table-highlights-state', table.highlights);
    publish('folio-table-column-format', 'folio-table-column-format-state', table.columns);
    const contents = editable?.contents;
    const contentsState = contents ? layoutContents(contents, options.previews.contents(report, owner), options.layerHeight(editable)) : null;
    publish('folio-contents', 'folio-contents-state', contents && contentsState ? {
      id: editable.id, frame: contents, fonts: fontChoices(), shown: contentsState.shown, overflow: contentsState.overflow
    } : null);

    const chart = chartPanelStates(active, report.tables);
    publish('folio-chart-inspector', 'folio-chart-inspector-state', chart.inspector);
    publish('folio-chart-appearance', 'folio-chart-appearance-state', chart.appearance);
    publish('folio-chart-scale', 'folio-chart-scale-state', chart.scale);
    publish('folio-line-plot', 'folio-line-plot-state', chart.line);
    publish('folio-chart-table', 'folio-chart-table-state', chart.table);
    publish('folio-mark-plot', 'folio-mark-plot-state', chart.marks);
    const sample = options.sample.panels();
    publish('folio-specimen-inspector', 'folio-specimen-inspector-state', sample.specimen);
    publish('folio-specimen-results', 'folio-specimen-results-state', sample.results);
    publish('folio-sample-figure-inspector', 'folio-sample-figure-state', sample.figure);
    publish('folio-lease-inspector', 'folio-lease-inspector-state', sample.lease);
    publish('folio-lease-presentation', 'folio-lease-state', sample.presentation);

    const pageSubject = !entries.length && !definition && !inGroup;
    publish('folio-layer-visibility', 'folio-visibility-state',
      options.records.visibilityState(canArrange ? entry ?? (pageSubject ? owner : null) : null, pageSubject ? 'page' : 'layer'));
    publish('folio-page-repeat', 'folio-page-repeat-state', options.records.repeatState(pageSubject && canArrange ? owner : null));
    publish('folio-record-photo', 'folio-record-photo-state', options.records.photoState(active));
    const pageControls = options.setup.pageStates();
    publish('folio-page-background', 'folio-page-background-state', pageControls.background);
    publish('folio-page-layout', 'folio-page-layout-state', pageControls.layout);
    options.presentPageProperties();
    options.presentGuideInspector();
    publish('folio-column-grid', 'folio-column-grid-state', options.setup.columnState());
    publish('folio-baseline-grid', 'folio-baseline-grid-state', options.setup.baselineState());

    const paragraph = editableParagraph(editable) ? editable : null;
    const block = paragraph?.textBlock;
    publish('folio-line-typography', 'folio-line-typography-state', active ? lineTypographyState(active) : null);
    publish('folio-paragraph-inspector', 'folio-paragraph-inspector-state',
      paragraph ? paragraphInspectorState(report, paragraph, definition, linking) : null);
    publish('folio-text-fit', 'folio-text-fit-state', {
      omittedText: omittedParagraphText(entry ?? undefined, report),
      canGrow: paragraph && canGrowParagraph(report, paragraph) ? paragraph.id : null,
      frame: paragraph && block && !block.thread ? {id: paragraph.id, size: block.size, minimum: block.fitMinSize,
        rendered: fittedTextSize(block), overflow: block.overflow ?? 0} : null,
      typography: paragraph && block ? {id: paragraph.id, fixedLeading: block.fixedLeading === true,
        glyphFallback: block.glyphFallback === true, characterWidth: block.characterWidth ?? 100,
        minCharacterWidth, maxCharacterWidth, firstLineIndent: block.firstLineIndent ?? 0,
        hangingIndent: block.hangingIndent ?? 0, maxIndent: maxParagraphIndent} : null,
      flow: paragraph && block && (block.columns || block.thread)
        ? {id: paragraph.id, keepParagraphLines: block.keepParagraphLines === true} : null
    });

    const heading = cropping ? 'Editing crop' : guiding ? 'Guide' : entry ? kinds[entry.kind] ?? entry.kind
      : entries.length > 1 ? entries.length + ' selected' : inGraphic ? 'Reusable graphic' : inMaster ? 'Master' : 'Page';
    publish('#selection-type', 'folio-inspector-heading', heading);
    const scope = canArrange && !entries.length ? options.scope() : null;
    publish('folio-inspector-details', 'folio-inspector-details-state', {
      scope: scope && {kind: scope.kind, id: scope.owner.id, name: scope.owner.name},
      object: active ? inspectorDetails(report, active, options.layerHeight(active)) : null
    });
  };
}
