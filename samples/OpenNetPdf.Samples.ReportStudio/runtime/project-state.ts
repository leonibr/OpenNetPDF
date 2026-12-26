import {defaultParagraphStyles} from './paragraph-styles.js';
import type {PortableProject} from './project-validation.js';
import {defaultRecordRow} from './report-output.js';
import type {ScenePage} from './scene-model.js';
import {ensureColumnIds} from './tables.js';
import {reflowText} from './text-layout.js';

type InitializedFields = 'masters' | 'graphics' | 'firstPageNumber' | 'images' | 'imageNames' | 'fonts' | 'tables'
  | 'paragraphStyles' | 'shapeStyles' | 'stories' | 'storyStyles';
export type EditableProject = Omit<PortableProject, 'pages'> & Required<Pick<PortableProject, InitializedFields>>
  & {pages: (ScenePage & {id: string})[]};
type EditorLocation = {
  pageIndex: number; activeMasterId: string | null; activeGuideId: string | null;
  graphicTrail: {id: string; groups: string[]}[]; groupTrail: string[];
};
type EditorSnapshot = EditorLocation & {scene: EditableProject; selection: string[]};
type HistoryDirection = 'undo' | 'redo';

const historyLimit = 35;

export function initializeProject(project: PortableProject): EditableProject {
  const tables = project.tables ?? {};
  Object.values(tables).forEach(ensureColumnIds);
  const pages = project.pages.map(page => Object.assign(page, {id: page.id ?? crypto.randomUUID()}));
  return Object.assign(project, {
    pages, tables, images: project.images ?? {}, imageNames: project.imageNames ?? {},
    stories: project.stories ?? {}, storyStyles: project.storyStyles ?? {}, fonts: project.fonts ?? [],
    masters: project.masters ?? [], graphics: project.graphics ?? [], paragraphStyles: project.paragraphStyles ?? defaultParagraphStyles(),
    shapeStyles: project.shapeStyles ?? [], firstPageNumber: project.firstPageNumber ?? 1
  });
}

export function projectPageIndex(project: Pick<PortableProject, 'pages'>, index: number) {
  return Number.isInteger(index) ? Math.max(0, Math.min(index, project.pages.length - 1)) : 0;
}

export function portableProjectSnapshot(project: EditableProject, resetRecordPreview: boolean) {
  const copy = structuredClone(project);
  if (resetRecordPreview) reflowText(copy, owner => defaultRecordRow(copy, owner));
  return copy;
}

export function snapshotProject(scene: EditableProject, location: EditorLocation, selected: ReadonlySet<string>): EditorSnapshot {
  return {scene: structuredClone(scene), ...location, graphicTrail: [...location.graphicTrail],
    groupTrail: [...location.groupTrail], selection: [...selected]};
}

export function projectHistory() {
  const undo: EditorSnapshot[] = [], redo: EditorSnapshot[] = [];
  let revision = 0;
  return {
    get canUndo() { return undo.length > 0; },
    get canRedo() { return redo.length > 0; },
    get revision() { return revision; },
    get undoSnapshots(): readonly EditorSnapshot[] { return undo; },
    clear() {
      undo.length = redo.length = 0;
      revision++;
    },
    record(before: EditorSnapshot) {
      undo.push(before);
      if (undo.length > historyLimit) undo.shift();
      redo.length = 0;
      revision++;
    },
    restore(direction: HistoryDirection, current: () => EditorSnapshot) {
      const source = direction === 'undo' ? undo : redo;
      const destination = direction === 'undo' ? redo : undo;
      if (!source.length) return undefined;
      const snapshot = current();
      const prior = source.pop();
      destination.push(snapshot);
      revision++;
      return prior;
    }
  };
}
