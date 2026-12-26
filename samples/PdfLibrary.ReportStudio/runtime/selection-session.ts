import type {ReportTarget} from './editor-navigation.js';
import type {SearchMatch} from './find-text.js';
import type {renderPage} from './scene.js';

type Drawing = Pick<ReturnType<typeof renderPage>, 'overlay' | 'nodes'>;
type Options = {
  selection: () => Set<string>;
  drawing: () => Drawing | undefined;
  clearCrop: () => void;
  clearGuide: () => boolean;
  reveal: (target: ReportTarget) => boolean;
  updateSelection: (clearedGuide: boolean) => void;
  render: () => void;
  save: () => void;
};

export function selectionSession(options: Options) {
  let match: SearchMatch | null = null;

  function clearMatch() {
    match = null;
    options.drawing()?.overlay.querySelectorAll('.find-highlight').forEach(mark => mark.remove());
  }

  function choose(id: string | null | undefined, extend: boolean) {
    options.clearCrop();
    clearMatch();
    const clearedGuide = options.clearGuide();
    const selected = options.selection();
    if (!extend) selected.clear();
    if (id) {
      if (extend && selected.has(id)) selected.delete(id);
      else selected.add(id);
    }
    options.updateSelection(clearedGuide);
  }

  function reveal(target: ReportTarget, found: SearchMatch | null = null) {
    if (!options.reveal(target)) return false;
    match = found;
    options.render();
    const drawing = options.drawing();
    const subject = drawing?.overlay.querySelector('.find-highlight') ?? drawing?.nodes.get(target.entry.id)?.outer;
    subject?.scrollIntoView({block: 'nearest', inline: 'nearest'});
    options.save();
    return true;
  }

  return {choose, clearMatch, reveal, get match() { return match; }};
}
