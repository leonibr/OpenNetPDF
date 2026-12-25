import {commandPaletteButtons, cropViewActions, handleEditorKey, type EditorShortcut} from './editor-shortcuts.js';
import type {editorViewControls} from './editor-view-controls.js';
import type {selectionEditActions} from './selection-edit-actions.js';
import type {SceneLayer} from './scene-model.js';
import {editableLine} from './text-replacement.js';

export type EditorControlEvent = {action?: string; tool?: string};
const actionNames = ['copy-appearance', 'paste-appearance', 'undo', 'redo', 'find', 'save', 'versions', 'template-data',
  'organize-pages', 'colors', 'preflight', 'proof', 'export', 'add-page', 'import-pages', 'page-field', 'insert-contents',
  'grid', 'layout-guides', 'preview-links', 'show-flow', 'facing-pages', 'snap', 'fit', 'zoom-in', 'zoom-out',
  'zoom-selection', 'table', 'fonts', 'chart', 'specimen-results', 'watermark', 'image', 'graphics'] as const;
type EditorAction = typeof actionNames[number];
type Options = {
  document: Document;
  view: ReturnType<typeof editorViewControls>;
  action: Record<EditorAction, () => void>;
  open: () => void;
  newReport: () => void;
  available: () => boolean;
  cropping: () => boolean;
  canShowPalette: () => boolean;
  showPalette: (commands: ReturnType<typeof commandPaletteButtons>) => void;
  keyContext: () => Parameters<typeof handleEditorKey>[1] | null;
  editSelection: ReturnType<typeof selectionEditActions>;
  selection: () => readonly SceneLayer[];
  group: () => void;
  ungroup: (entry: SceneLayer) => void;
  editLine: (entry: SceneLayer) => void;
  exitOnEscape: () => boolean;
  find: () => void;
  finishPen: () => void;
  removePenPoint: () => void;
  closeCrop: (apply: boolean) => void;
  cancelCropPan: () => void;
  nudgeCrop: (x: number, y: number) => void;
  cancelPan: () => boolean;
  startTemporaryPan: () => boolean;
  cancelLink: () => void;
  cancelGuide: () => void;
  cancelDrag: () => void;
  cancelChartRange: () => void;
  removeGuide: () => void;
  fitSelection: () => void;
  copyAppearance: () => boolean;
  pasteAppearance: () => boolean;
  clearSelection: () => void;
  feedback: (message: string) => void;
};

export function editorCommands(options: Options) {
  const {view, editSelection} = options;
  function palette() {
    if (!options.canShowPalette() || options.document.querySelector('dialog[open]')) return false;
    options.showPalette(commandPaletteButtons(options.document, options.cropping));
    return true;
  }

  function action(name: string) {
    if (name === 'commands') {palette(); return;}
    if (options.cropping() && !cropViewActions.has(name)) {
      options.feedback('Apply or cancel the photo crop first.');
      return;
    }
    if (name === 'open') {options.open(); return;}
    if (name === 'new') {options.newReport(); return;}
    if (!options.available()) return;
    const command = actionNames.find(candidate => candidate === name);
    if (command) options.action[command]();
  }

  function dispatch(command: EditorShortcut): boolean | void {
    switch (command.type) {
      case 'cancel-pan': return options.cancelPan();
      case 'palette': return palette();
      case 'cancel-crop-pan': return options.cancelCropPan();
      case 'close-crop': return options.closeCrop(command.apply);
      case 'nudge-crop': return options.nudgeCrop(command.x, command.y);
      case 'find': return options.find();
      case 'appearance': return command.paste ? options.pasteAppearance() : options.copyAppearance();
      case 'cancel-link': return options.cancelLink();
      case 'cancel-guide': return options.cancelGuide();
      case 'cancel-drag': return options.cancelDrag();
      case 'cancel-chart-range': return options.cancelChartRange();
      case 'remove-guide': return options.removeGuide();
      case 'action': return action(command.name);
      case 'duplicate': return editSelection.duplicate();
      case 'group': {
        const [entry] = options.selection();
        if (command.expand && entry) options.ungroup(entry);
        else options.group();
        break;
      }
      case 'copy': return editSelection.copy();
      case 'paste': return editSelection.paste();
      case 'hand': return options.startTemporaryPan();
      case 'fit-selection': return options.fitSelection();
      case 'finish-pen': return options.finishPen();
      case 'edit-line': {
        const entries = options.selection();
        if (entries.length !== 1 || !editableLine(entries[0])) return false;
        options.editLine(entries[0]);
        return true;
      }
      case 'remove-pen-point': return options.removePenPoint();
      case 'delete': return editSelection.remove();
      case 'clear-selection':
        if (!options.exitOnEscape()) options.clearSelection();
        break;
      case 'tool': return view.setTool(command.name);
      case 'nudge': return editSelection.nudge(command.x, command.y);
    }
  }

  return {
    control({action: name, tool}: EditorControlEvent) {
      if (name) action(name);
      else if (tool) view.setTool(tool);
    },
    keydown(event: KeyboardEvent) {
      const context = options.keyContext();
      if (context) handleEditorKey(event, context, dispatch);
    }
  };
}
