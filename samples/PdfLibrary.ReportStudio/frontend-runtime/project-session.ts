import {activeDraft, draftWrites, listDrafts, loadDraft, type DraftDetails} from './drafts.js';
import {prepareFonts} from './fonts.js';
import {walkItems} from './graphics.js';
import {synchronizeParagraph} from './paragraph-styles.js';
import {reflowCharts} from './authoring.js';
import {syncDispatchData, syncLeafSpecimens} from './report-data.js';
import {reflowReport} from './report-output.js';
import {portableProjectSnapshot, projectHistory, snapshotProject, type EditableProject} from './project-state.js';
import {readProjectFile, validScene, type PortableProject, type ProjectFileInput} from './project-validation.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {reflowSpecimenResults} from './specimen-results.js';
import {reflowTables} from './tables.js';
import {reflowText} from './text-layout.js';

type Snapshot = ReturnType<typeof snapshotProject>;
type OpenProject = (project: PortableProject, id: string, pageIndex?: number) => void;
type EditorState = {
  scene: EditableProject;
  id: string;
  location: Parameters<typeof snapshotProject>[1];
  selection: ReadonlySet<string>;
  recordPreview: boolean;
};
type SessionOptions = {
  current: () => EditorState;
  recordRow: (owner: ScenePage) => number;
  show: OpenProject;
  applySnapshot: (state: Snapshot) => void;
  clearActiveGuide: () => void;
  clearLink: () => void;
  pruneReferences: () => void;
  render: () => void;
  refreshSearch: () => void;
  updateTitle: (id: string, title: string) => void;
  resetProjectChoice: () => void;
  openPdf: (file: File) => Promise<unknown>;
  feedback: (message: string) => void;
};

const storageKey = 'folio-report-studio-v1';
const newProjectId = () => 'project-' + crypto.randomUUID();
const messageOf = (error: unknown) => error instanceof Error ? error.message : String(error);

export async function templateScene(key: string, signal?: AbortSignal): Promise<unknown> {
  const response = await fetch('/api/templates/' + encodeURIComponent(key), {signal});
  if (!response.ok) throw Error('Template assets are missing. See the setup instructions.');
  return response.json();
}

function legacyDraft(storage: Storage) {
  const stored = storage.getItem(storageKey);
  if (stored === null) return null;
  const parsed: unknown = JSON.parse(stored);
  if (!parsed || typeof parsed !== 'object' || !('scene' in parsed) || !validScene(parsed.scene)) return null;
  const key = 'key' in parsed && typeof parsed.key === 'string' ? parsed.key : '';
  const pageIndex = 'pageIndex' in parsed && typeof parsed.pageIndex === 'number' ? parsed.pageIndex : 0;
  return {scene: parsed.scene, key, pageIndex};
}

export function refreshLoadedProject(report: EditableProject, recordRow: SessionOptions['recordRow'],
  refreshParagraph: (entry: SceneLayer, owner: ScenePage) => void) {
  for (const owner of [...report.pages, ...report.masters, ...report.graphics]) {
    for (const entry of walkItems(owner.items)) {
      const block = entry.textBlock;
      if (!block?.paragraphStyleId) continue;
      const style = report.paragraphStyles.find(candidate => candidate.id === block.paragraphStyleId);
      if (style && synchronizeParagraph(block, style)) refreshParagraph(entry, owner);
    }
  }
  if (Object.values(report.tables).some(table => table.columns.some(column => column.calculation))) reflowTables(report);
  syncDispatchData(report);
  syncLeafSpecimens(report);
  reflowSpecimenResults(report);
  reflowText(report, recordRow);
  reflowCharts(report);
}

export function projectSession(options: SessionOptions) {
  const history = projectHistory();
  const {current, recordRow, show, feedback} = options;
  const drafts = draftWrites<EditableProject>(({id}) => {
    if (current().id === id) feedback('Autosave is unavailable. Save a project file to keep your changes.');
  });
  let loading: AbortController | null = null;

  function beginLoad() {
    loading?.abort();
    loading = new AbortController();
    return loading.signal;
  }

  function failed(signal: AbortSignal, error: unknown) {
    if (signal.aborted) return;
    options.resetProjectChoice();
    feedback(messageOf(error));
  }

  function queueSave() {
    const {scene, id, location, recordPreview} = current();
    const report = recordPreview ? portableProjectSnapshot(scene, true) : scene;
    const record = {id, scene: report, pageIndex: location.pageIndex, updated: Date.now()};
    options.updateTitle(id, report.title || 'Untitled report');
    drafts.enqueue(record);
  }

  async function loadProject(id: string) {
    const signal = beginLoad();
    feedback('Loading report…');
    try {
      await drafts.settled();
      if (signal.aborted) return;
      const draft = await loadDraft<PortableProject>(id).catch(() => null);
      if (signal.aborted) return;
      const report = draft?.scene ?? await templateScene(id, signal);
      if (signal.aborted) return;
      if (!validScene(report)) throw Error('This is not a valid Folio project.');
      await prepareFonts(report.fonts);
      if (signal.aborted) return;
      show(report, id, draft?.pageIndex ?? 0);
      queueSave();
    } catch (error) {
      failed(signal, error);
    }
  }

  async function openProject(selection: ProjectFileInput) {
    const signal = beginLoad();
    const {file, readBundle} = selection;
    try {
      if (!readBundle && (file.type === 'application/pdf' || /\.pdf$/i.test(file.name))) {
        await options.openPdf(file);
        return;
      }
      feedback(readBundle ? 'Opening template bundle…' : 'Loading report…');
      const report = await readProjectFile(selection);
      if (signal.aborted) return;
      await prepareFonts(report.fonts);
      if (signal.aborted) return;
      show(report, newProjectId());
      queueSave();
      feedback('Project opened');
    } catch (error) {
      failed(signal, error);
    }
  }

  function newProject(report: PortableProject) {
    beginLoad();
    show(report, newProjectId());
    queueSave();
    feedback('New report created');
  }

  async function start(templates: readonly [string, ...string[]], storage: () => Storage, showDrafts: (records: DraftDetails[]) => void) {
    const signal = beginLoad();
    try {
      const records = await listDrafts();
      if (signal.aborted) return;
      showDrafts(records.sort((a, b) => b.updated - a.updated).filter(record => !templates.includes(record.id)));
      const saved = await activeDraft<PortableProject>();
      if (signal.aborted) return;
      if (saved && validScene(saved.scene)) {
        await prepareFonts(saved.scene.fonts);
        if (!signal.aborted) show(saved.scene, saved.id, saved.pageIndex);
        return;
      }
      const legacy = legacyDraft(storage());
      if (legacy) {
        await prepareFonts(legacy.scene.fonts);
        if (signal.aborted) return;
        show(legacy.scene, templates.includes(legacy.key) ? legacy.key : newProjectId(), legacy.pageIndex);
        queueSave();
        return;
      }
    } catch {
      // Storage recovery is optional. A bundled template can still be opened.
    }
    if (!signal.aborted) await loadProject(templates[0]);
  }

  function snapshot() {
    const {scene, location, selection} = current();
    return snapshotProject(scene, location, selection);
  }

  function commit(before: Snapshot, message?: string, {refreshDerived = true} = {}) {
    const {scene, selection} = current();
    if (selection.size) options.clearActiveGuide();
    if (refreshDerived) reflowReport(scene, recordRow);
    options.clearLink();
    history.record(before);
    options.pruneReferences();
    queueSave();
    options.render();
    options.refreshSearch();
    if (message) feedback(message);
  }

  function change(edit: () => void, message?: string, settings?: Parameters<typeof commit>[2]) {
    const before = snapshot();
    edit();
    commit(before, message, settings);
  }

  function restore(direction: Parameters<typeof history.restore>[0]) {
    const state = history.restore(direction, snapshot);
    if (!state) return;
    options.applySnapshot(state);
    reflowText(state.scene, recordRow);
    queueSave();
    options.render();
    options.refreshSearch();
    feedback(direction === 'undo' ? 'Undone' : 'Redone');
  }

  return {history, settled: drafts.settled, start, loadProject, openProject, newProject, queueSave,
    snapshot, change, commit, restore};
}
