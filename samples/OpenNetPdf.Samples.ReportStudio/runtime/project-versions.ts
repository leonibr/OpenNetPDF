import {deleteVersion, listVersions, loadVersion, saveVersion, type VersionDetails} from './drafts.js';
import {prepareFonts} from './fonts.js';
import {initializeProject, portableProjectSnapshot, type EditableProject, type snapshotProject} from './project-state.js';
import {validScene, type PortableProject} from './project-validation.js';

export type SavedVersion = {details: VersionDetails; scene: EditableProject};
export type ProjectVersionsRequest = {
  current: EditableProject;
  initialPage: string;
  thumbnail: (report: EditableProject, page: EditableProject['pages'][number], index: number) => SVGSVGElement;
  list: () => Promise<VersionDetails[]>;
  load: (id: string) => Promise<EditableProject>;
  save: (name: string) => Promise<string>;
  remove: (id: string) => Promise<void>;
  restore: (version: SavedVersion, isOpen: () => boolean) => Promise<void>;
  download: (version: SavedVersion) => void;
};

type State = {scene: EditableProject; id: string; pageIndex: number; revision: number; recordPreview: boolean};
type Snapshot = ReturnType<typeof snapshotProject>;
type VersionOptions = {
  current: () => State;
  snapshot: () => Snapshot;
  replace: (scene: EditableProject, index: number) => void;
  commit: (before: Snapshot, message: string) => void;
  settled: () => Promise<void>;
  thumbnail: ProjectVersionsRequest['thumbnail'];
  download: ProjectVersionsRequest['download'];
};

export function projectVersions(options: VersionOptions, persist: typeof saveVersion = saveVersion): ProjectVersionsRequest {
  const initial = options.current();
  const {scene: owner, id} = initial;
  const current = portableProjectSnapshot(owner, initial.recordPreview);

  function requireProject(state: State) {
    if (state.scene !== owner || state.id !== id) throw Error('The project changed. Open Versions again.');
  }

  return {
    current, initialPage: owner.pages[initial.pageIndex].id, thumbnail: options.thumbnail,
    list: () => listVersions(id),
    async load(versionId) {
      const record = await loadVersion<PortableProject>(id, versionId);
      if (!record) throw Error('This version is no longer available.');
      if (!validScene(record.scene)) throw Error('This version is not a valid Folio project.');
      await prepareFonts(record.scene.fonts);
      return initializeProject(record.scene);
    },
    async save(name) {
      const versionId = crypto.randomUUID();
      await persist({id: versionId, projectId: id, name, updated: Date.now()}, current);
      return versionId;
    },
    remove: versionId => deleteVersion(id, versionId),
    async restore(version, isOpen) {
      const started = options.current();
      requireProject(started);
      const {revision} = started;
      const before = options.snapshot();
      const details = {projectId: id, id: crypto.randomUUID(), name: 'Before restoring ' + version.details.name, updated: Date.now()};
      await persist(details, portableProjectSnapshot(started.scene, started.recordPreview));
      if (!isOpen()) return;
      const latest = options.current();
      requireProject(latest);
      if (latest.revision !== revision)
        throw Error('The project was edited while the recovery copy was being saved. Open Versions again.');

      const currentPage = latest.scene.pages[latest.pageIndex]?.id;
      const next = initializeProject(structuredClone(version.scene));
      const index = Math.max(0, next.pages.findIndex(entry => entry.id === currentPage));
      options.replace(next, index);
      options.commit(before, 'Restored “' + version.details.name + '”');
      await options.settled();
    },
    download: options.download
  };
}
