import type {editorNavigation} from './editor-navigation.js';
import {activateFonts, loadFontMetrics} from './fonts.js';
import {pageImportSession} from './page-import-session.js';
import {recordPreviews, type pagePreview} from './page-preview.js';
import {projectSession, refreshLoadedProject, templateScene} from './project-session.js';
import {initializeProject, portableProjectSnapshot, type EditableProject} from './project-state.js';
import {validScene, type PortableProject, type ProjectFileSelection} from './project-validation.js';
import {projectVersions} from './project-versions.js';
import {renderPage} from './scene.js';
import type {ScenePage} from './scene-model.js';

type Session = Parameters<typeof projectSession>[0];
type Navigation = ReturnType<typeof editorNavigation>;
type Options = {
  document: Document;
  navigation: Pick<Navigation, 'location' | 'reset' | 'restore' | 'snapshotLocation'>;
  selection: () => Set<string>;
  select: (ids: string[]) => void;
  clearCrop: () => void;
  cancelCanvasEdit: () => void;
  clearReferences: () => void;
  clearLink: () => void;
  clearTools: () => void;
  resetStyles: () => void;
  resetLinkPreview: () => void;
  resetZoom: () => void;
  useSelectTool: () => void;
  pruneReferences: () => void;
  render: () => void;
  refreshSearch: () => void;
  drawSelection: () => void;
  refreshParagraph: Parameters<typeof refreshLoadedProject>[2];
  renderOptions: ReturnType<typeof pagePreview>['options'];
  openPdf: Session['openPdf'];
  download: (blob: Blob, extension: string, title: string) => void;
  feedback: Session['feedback'];
};

const templates = [
  {key: 'the-grid-at-dusk', title: 'The Grid at Dusk'},
  {key: 'how-a-leaf-learns-summer', title: 'How a Leaf Learns Summer'}
] as const;
const templateKeys = [templates[0].key, templates[1].key] as const;

export function editorDocument(options: Options) {
  const {document, navigation, feedback} = options;
  const {location} = navigation;
  const template = document.querySelector<HTMLSelectElement>('#template')!;
  const versions = document.querySelector<HTMLDialogElement>('#project-versions')!;
  const previewChoices = recordPreviews();
  let report: EditableProject | undefined;
  let id = '';

  function currentReport(): EditableProject {
    if (!report) throw Error('Open a report first.');
    return report;
  }

  function replace(next: EditableProject) {
    report = next;
  }

  function recordRow(owner: ScenePage) {
    return previewChoices.row(currentReport(), owner);
  }

  function show(source: PortableProject, key: string, index = 0) {
    options.clearCrop();
    options.cancelCanvasEdit();
    options.clearReferences();
    const next = initializeProject(source);
    replace(next);
    navigation.reset(index);
    id = key;
    previewChoices.clear();
    options.clearLink();
    options.clearTools();
    options.resetStyles();
    options.resetLinkPreview();
    activateFonts(next.fonts);
    refreshLoadedProject(next, recordRow, options.refreshParagraph);
    template.value = key;
    if (template.selectedIndex === -1) {
      template.add(new Option(next.title || 'Untitled report', key));
      template.value = key;
    }
    options.select([]);
    session.history.clear();
    options.resetZoom();
    options.useSelectTool();
    options.render();
    options.refreshSearch();
    feedback(next.title);
  }

  const session = projectSession({
    current: () => ({scene: currentReport(), id, recordPreview: previewChoices.size > 0,
      location: navigation.snapshotLocation(), selection: options.selection()}),
    recordRow, show,
    applySnapshot(state) {
      replace(state.scene);
      activateFonts(state.scene.fonts);
      options.clearLink();
      navigation.restore(state);
      options.select(state.selection);
    },
    clearActiveGuide: () => { location.activeGuideId = null; },
    clearLink: options.clearLink,
    pruneReferences: options.pruneReferences,
    render: options.render,
    refreshSearch: options.refreshSearch,
    updateTitle(key, title) {
      const option = Array.from(template.options).find(choice => choice.value === key);
      if (option) option.textContent = title;
    },
    resetProjectChoice: () => { template.value = id; },
    openPdf: options.openPdf,
    feedback
  });

  const importPages = pageImportSession({
    current: () => ({scene: currentReport(), index: location.pageIndex, revision: session.history.revision}),
    show: detail => document.querySelector('folio-import-pages')!.dispatchEvent(new CustomEvent('folio-import-pages-open', {detail})),
    commit(next, index, message) {
      session.change(() => {
        replace(next);
        activateFonts(next.fonts);
        location.pageIndex = index;
        location.activeGuideId = null;
        options.select([]);
        location.tab = 'pages';
      }, message);
    },
    feedback
  });

  function downloadProject(source: EditableProject, title = source.title) {
    const saved = source === report && previewChoices.size ? portableProjectSnapshot(source, true) : source;
    options.download(new Blob([JSON.stringify(saved)], {type: 'application/json'}), '.folio.json', title);
  }

  function openVersions() {
    if (versions.open || !report) return;
    const detail = projectVersions({
      current: () => ({scene: currentReport(), id, pageIndex: location.pageIndex,
        revision: session.history.revision, recordPreview: previewChoices.size > 0}),
      snapshot: session.snapshot, commit: session.commit, settled: session.settled,
      replace(next, index) {
        replace(next);
        previewChoices.clear();
        activateFonts(next.fonts);
        navigation.reset(index);
        options.select([]);
        options.resetStyles();
        location.tab = 'pages';
        options.useSelectTool();
      },
      thumbnail(source, entry, index) {
        activateFonts(source.fonts);
        try { return renderPage(entry, options.renderOptions(source, entry, index)).root; }
        finally { activateFonts(currentReport().fonts); }
      },
      download: ({scene, details}) => downloadProject(scene, scene.title + ' ' + details.name)
    });
    document.querySelector('folio-project-versions')!.dispatchEvent(new CustomEvent('folio-project-versions-open', {detail}));
  }

  function openNewReport() {
    document.querySelector('folio-new-report')!.dispatchEvent(new CustomEvent('folio-new-report-open', {detail: {
      templates,
      async loadTemplate(key: string, signal: AbortSignal) {
        const source = await templateScene(key, signal);
        if (!validScene(source)) throw Error('This is not a valid Folio project.');
        return source;
      },
      create: session.newProject
    }}));
  }

  async function start(storage: () => Storage) {
    for (const choice of templates) template.add(new Option(choice.title, choice.key));
    template.addEventListener('change', () => {void session.loadProject(template.value);});
    document.addEventListener('folio-project-file', event => {
      const {detail} = event as CustomEvent<ProjectFileSelection>;
      if (detail.destination === 'pages' && report) void importPages(detail);
      else if (detail.destination === 'project') void session.openProject(detail);
    });
    try {
      await loadFontMetrics();
    } catch (error) {
      feedback(error instanceof Error ? error.message : String(error));
      throw error;
    }
    await session.start(templateKeys, storage, records => {
      for (const record of records) template.add(new Option(record.title || 'Untitled report', record.id));
    });
    await document.fonts.ready;
    if (report) options.drawSelection();
  }

  return {
    get report() { return report; },
    get id() { return id; },
    start, session, previewChoices, currentReport, recordRow, replace, openNewReport, openVersions, downloadProject
  };
}
