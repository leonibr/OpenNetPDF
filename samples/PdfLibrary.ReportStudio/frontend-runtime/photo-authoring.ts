import {beginCrop} from './crop.js';
import {layerHidden} from './layer-visibility.js';
import {photoSourcePair, preparePhotoSwap} from './photo-assets.js';
import {editableCrop} from './photo-crop-edit.js';
import {openImageLibrary, type ImageLibraryRequest} from './photo-library.js';
import type {PhotoCommand, PhotoUse} from './photo-model.js';
import type {PhotoPlacement, ResolutionReport} from './photo-resolution.js';
import type {EditableProject} from './project-state.js';
import {pageRecords} from './repeat-pages.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

type Location = {
  report: EditableProject;
  container: ScenePage | SceneLayer;
  layers: SceneLayer[];
  selection: SceneLayer[];
  height: number;
  resolutionIndex: number | null;
  revision: number;
  blocked: boolean;
};
export type PhotoInspectorAction = 'replace' | 'resolution' | 'edit-crop' | 'add-crop';
export type PhotoInspectorCommand = {id: string; action: PhotoInspectorAction};
export type PhotoResolutionRequest = {scene: ResolutionReport; index: number | null;
  locate: ((report: ResolutionReport, item: PhotoPlacement) => void) | null};
type Options = {
  current: () => Location | null;
  node: (id: string) => Parameters<typeof editableCrop>[1];
  crop: (entry: SceneLayer) => void;
  change: Parameters<typeof openImageLibrary>[0]['change'];
  feedback: (message: string) => void;
  select: (entry: SceneLayer) => void;
  finishPlacement: () => void;
  locateLibraryUse: (usage: PhotoUse) => void;
  showLibrary: (request: ImageLibraryRequest) => void;
  showResolution: (request: PhotoResolutionRequest) => void;
  dismissProof: () => void;
  activatePage: (index: number) => void;
  selectRecord: (owner: ScenePage, record: ReturnType<typeof pageRecords>[number]) => void;
  reveal: (target: PhotoPlacement['target']) => void;
};

function itemAt(owner: ScenePage, trail: readonly string[], id: string) {
  let items = owner.items;
  for (const group of trail) {
    const children = items.find(entry => entry.id === group)?.children;
    if (!children) return undefined;
    items = children;
  }
  return items.find(entry => entry.id === id);
}

export function photoAuthoring(options: Options) {
  function openLibrary(command?: PhotoCommand) {
    if (!options.current()) return;
    const location = () => {
      const live = options.current();
      if (!live) throw Error('The report changed. Reopen the image library.');
      return live;
    };
    options.showLibrary(openImageLibrary({
      location, change: options.change, select: options.select, finishPlacement: options.finishPlacement,
      locate: options.locateLibraryUse
    }, command));
  }

  function openResolution(scene: ResolutionReport, index: number | null = null, canLocate = true) {
    const authored = options.current()?.report;
    function locate(snapshot: ResolutionReport, {index, target}: PhotoPlacement) {
      if (!authored || authored !== options.current()?.report) return;
      const printed = snapshot.pages[index];
      if (!printed) return;
      const ownerId = target.owner.repeatRecord?.pageId ?? target.owner.id;
      const owner = [...authored.pages, ...authored.masters, ...authored.graphics].find(candidate => candidate.id === ownerId);
      const entry = owner && itemAt(owner, target.trail, target.entry.id);
      if (!owner || !entry) return;
      const printedId = printed.repeatRecord?.pageId ?? printed.id;
      let authoredIndex = authored.pages.findIndex(page => page.id === printedId);
      if (authoredIndex === -1 && printed.masterId)
        authoredIndex = authored.pages.findIndex(page => page.masterId === printed.masterId);
      options.dismissProof();
      if (authoredIndex !== -1) {
        const page = authored.pages[authoredIndex];
        const record = printed.repeatRecord && pageRecords(authored, page).find(record => record.key === printed.repeatRecord?.key);
        if (record) options.selectRecord(page, record);
        options.activatePage(authoredIndex);
      }
      options.reveal({owner, entry, trail: target.trail});
    }
    options.showResolution({scene, index, locate: canLocate ? locate : null});
  }

  function edit({id, action}: PhotoInspectorCommand) {
    const location = options.current();
    if (!location || location.blocked || location.selection.length !== 1) return;
    const [entry] = location.selection;
    if (entry.id !== id || entry.locked) return;
    const image = entry.commands.find(command => command.op === 'image');
    if (!image) return;
    switch (action) {
      case 'replace': openLibrary(image); break;
      case 'resolution': openResolution(location.report, location.resolutionIndex); break;
      case 'edit-crop':
        if (editableCrop(entry, options.node(id))) options.crop(entry);
        break;
      case 'add-crop':
        if (!entry.crop && entry.kind === 'image') options.change(() => {
          entry.crop = beginCrop(entry, image, options.node(id)?.clipBounds);
        }, 'Crop controls ready');
        break;
    }
  }

  function swapPair(entries: SceneLayer[]) {
    const report = options.current()?.report;
    return report && !entries.some(entry => layerHidden(entry, report.tables)) ? photoSourcePair(entries) : null;
  }

  async function swap() {
    const initial = options.current();
    if (!initial || initial.blocked) return;
    const {report, container, revision} = initial;
    const pair = swapPair(initial.selection);
    if (!pair) return;
    const isCurrent = () => {
      const live = options.current();
      return live && !live.blocked && live.report === report && live.container === container && live.revision === revision
        && live.selection.length === pair.length && pair.every(({entry, command, key}) =>
          live.selection.some(layer => layer === entry) && entry.commands.includes(command) && command.text === key);
    };
    options.feedback('Opening photo sources…');
    try {
      const swaps = await preparePhotoSwap(pair, report.images);
      if (!isCurrent()) return;
      options.change(() => {
        pair.forEach(({entry}, index) => {
          const {commands, crop} = swaps[index];
          entry.commands = commands;
          if (crop) entry.crop = crop;
        });
      }, 'Photo sources swapped');
    } catch {
      if (isCurrent()) options.feedback('A photo source could not be opened. Both frames kept their current photos.');
    }
  }

  return {openLibrary, openResolution, edit, swapPair, swap};
}
