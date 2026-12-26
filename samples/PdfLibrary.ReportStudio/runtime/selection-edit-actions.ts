import {copyArtwork} from './artwork-copy.js';
import type {artworkPaste} from './artwork-paste-session.js';
import {moveArtwork, moveOrigins, nudgeDirection} from './canvas-move.js';
import {captionedItems} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer} from './scene-model.js';

type Location = {report: EditableProject; projectId: string; items: SceneLayer[]; selection: SceneLayer[]; selected: Set<string>};
type Options = {
  current: () => Location | null;
  paste: ReturnType<typeof artworkPaste>;
  setLayers: (items: SceneLayer[]) => void;
  matrices: () => {edit: DOMMatrixReadOnly | null; root: DOMMatrixReadOnly | null};
  change: (apply: () => void, message: string) => void;
};

export function selectionEditActions(options: Options) {
  let clipboard: ReturnType<typeof copyArtwork>;

  function remove() {
    const location = options.current();
    if (!location || !location.selection.some(entry => !entry.locked)) return;
    const {items, selected} = location;
    options.change(() => {
      options.setLayers(items.filter(entry => entry.locked || !selected.has(entry.id)));
      selected.clear();
    }, 'Selection deleted');
  }

  function duplicate() {
    const location = options.current();
    if (location) void options.paste(captionedItems(location.items, location.selection));
  }

  function copy() {
    const location = options.current();
    if (location) clipboard = copyArtwork(captionedItems(location.items, location.selection), location.report, location.projectId);
  }

  function paste() {
    if (!clipboard?.items.length) return false;
    void options.paste(clipboard.items, {source: clipboard.resources, sourceProject: clipboard.projectId});
    return true;
  }

  function nudge(x: number, y: number) {
    const location = options.current();
    if (!location) return;
    const {edit, root} = options.matrices();
    if (!edit || !root) return;
    const entries = moveOrigins(location.selection);
    if (!entries.length) return;
    const delta = nudgeDirection(x, y, edit, root);
    options.change(() => moveArtwork(entries, delta.x, delta.y), 'Selection nudged');
  }

  return {remove, duplicate, copy, paste, nudge};
}
