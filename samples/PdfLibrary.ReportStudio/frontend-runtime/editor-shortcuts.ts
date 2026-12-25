type Tool = 'select' | 'text' | 'shape' | 'pen' | 'nodes' | 'link';
export type EditorShortcut =
  | {type: 'action'; name: 'undo' | 'redo' | 'save' | 'fit'}
  | {type: 'tool'; name: Tool}
  | {type: 'nudge' | 'nudge-crop'; x: number; y: number}
  | {type: 'group'; expand: boolean}
  | {type: 'close-crop'; apply: boolean}
  | {type: 'appearance'; paste: boolean}
  | {type: 'cancel-pan' | 'cancel-crop-pan' | 'palette' | 'find' | 'cancel-link' | 'cancel-guide' | 'cancel-drag'
    | 'cancel-chart-range' | 'remove-guide' | 'duplicate' | 'copy' | 'paste' | 'hand' | 'fit-selection'
    | 'finish-pen' | 'remove-pen-point' | 'edit-line' | 'delete' | 'clear-selection'};

type KeyContext = {
  viewport: HTMLElement; tool: string; dragType?: string; cropping: boolean; cropPan: boolean; panning: boolean;
  linking: boolean; guideDrag: boolean; guideSelected: boolean; selected: boolean;
};
type ShortcutMode = 'prevent' | 'on-success' | 'leave';
type Dispatch = (command: EditorShortcut) => boolean | void;

const keys = new Map<string, Tool>([['v', 'select'], ['t', 'text'], ['r', 'shape'], ['p', 'pen'], ['n', 'nodes'], ['l', 'link']]);
const directions = new Map<string, [number, number]>([
  ['arrowup', [0, -1]], ['arrowdown', [0, 1]], ['arrowleft', [-1, 0]], ['arrowright', [1, 0]]
]);
const cancellableDrags = new Set(['move', 'frame', 'resize', 'rotate', 'node', 'table-divider']);
const blockedInCrop = new Set(['f', 's', 'z', 'y', 'd', 'g']);
export const cropViewActions: ReadonlySet<string> =
  new Set(['grid', 'layout-guides', 'snap', 'facing-pages', 'show-flow', 'fit', 'zoom-in', 'zoom-out', 'zoom-selection']);

export function handleEditorKey(event: KeyboardEvent, context: KeyContext, dispatch: Dispatch) {
  if (event.defaultPrevented || event.isComposing || !(event.target instanceof Element)) return;
  const target = event.target;
  if (target.closest('#pdf-color-sampler') || target.ownerDocument.querySelector('dialog[open]')) return;
  const key = event.key.toLowerCase(), control = event.ctrlKey || event.metaKey;
  const {viewport, tool, dragType, cropping, cropPan, panning, linking, guideDrag, guideSelected, selected} = context;
  const direction = directions.get(key), step = event.shiftKey ? 10 : 1;
  const zoomSelection = event.shiftKey && event.code === 'Digit2';
  const deleting = key === 'delete' || key === 'backspace';

  function run(command: EditorShortcut, mode: ShortcutMode = 'prevent') {
    if (mode === 'prevent') event.preventDefault();
    const handled = dispatch(command);
    if (handled && mode === 'on-success') event.preventDefault();
    return handled;
  }

  if (key === 'escape' && run({type: 'cancel-pan'}, 'on-success')) return;
  if (panning) return;
  if (control && key === 'k' && !event.altKey && !event.shiftKey) {
    run({type: 'palette'}, 'on-success');
    return;
  }
  if (cropping) {
    if (key === 'escape') {
      run(cropPan ? {type: 'cancel-crop-pan'} : {type: 'close-crop', apply: false});
      return;
    }
    if (target === viewport && !control && !event.altKey && !cropPan) {
      if (key === 'enter') { run({type: 'close-crop', apply: true}); return; }
      if (direction) { run({type: 'nudge-crop', x: direction[0] * step, y: direction[1] * step}); return; }
    }
    if (control && blockedInCrop.has(key)) event.preventDefault();
    if (control || cropPan || !(key === '0' || event.code === 'Space' || zoomSelection)) return;
  }
  if (control && key === 'f') { run({type: 'find'}); return; }
  if (target.closest('textarea,input,select,[contenteditable]:not([contenteditable="false"]),#text-search')) return;
  if (control && event.altKey && !event.shiftKey && (key === 'c' || key === 'v')) {
    run({type: 'appearance', paste: key === 'v'}, 'on-success');
    return;
  }
  if (key === 'escape' && linking) { run({type: 'cancel-link'}); return; }
  if (target.closest('#flow-overlay')) return;
  if (key === 'escape') {
    if (guideDrag) run({type: 'cancel-guide'});
    else if (dragType && cancellableDrags.has(dragType)) run({type: 'cancel-drag'});
    else if (tool === 'chart-range') run({type: 'cancel-chart-range'}, 'leave');
    else run({type: 'clear-selection'}, 'leave');
    return;
  }
  if (guideSelected && deleting) { run({type: 'remove-guide'}); return; }
  if (control) {
    if (key === 'z') run({type: 'action', name: event.shiftKey ? 'redo' : 'undo'});
    else if (key === 'y') run({type: 'action', name: 'redo'});
    else if (key === 's') run({type: 'action', name: 'save'});
    else if (key === 'd') run({type: 'duplicate'});
    else if (key === 'g') run({type: 'group', expand: event.shiftKey});
    else if (key === 'c') run({type: 'copy'}, 'leave');
    else if (key === 'v') run({type: 'paste'}, 'on-success');
    return;
  }
  if (event.code === 'Space' && !event.altKey && !target.closest('button,a,[contenteditable]')) {
    run({type: 'hand'}, 'on-success');
    return;
  }
  if (key === '0' && !event.altKey) { run({type: 'action', name: 'fit'}); return; }
  if (zoomSelection && !event.altKey) { run({type: 'fit-selection'}); return; }
  if (tool === 'pen') {
    if (key === 'enter') { run({type: 'finish-pen'}); return; }
    if (deleting) { run({type: 'remove-pen-point'}); return; }
  }
  if (tool === 'select' && key === 'f2' && selected) { run({type: 'edit-line'}, 'on-success'); return; }
  if (deleting) { run({type: 'delete'}); return; }
  const nextTool = keys.get(key);
  if (nextTool) run({type: 'tool', name: nextTool}, 'leave');
  if (direction && selected) run({type: 'nudge', x: direction[0] * step, y: direction[1] * step});
}

export type PaletteCommand = {
  id: string; label: string; group: string; keywords: string; icon?: string;
  enabled: boolean; pressed: boolean; run: () => void;
};

export function commandPaletteButtons(root: Document, cropping: () => boolean): PaletteCommand[] {
  const enabled = (button: HTMLButtonElement) => !button.matches(':disabled, [hidden]')
    && (!cropping() || (button.dataset.action !== undefined && cropViewActions.has(button.dataset.action)));
  const selector = '[data-command-group] button[data-action], [data-command-group] button[data-tool]';
  return [...root.querySelectorAll<HTMLButtonElement>(selector)].filter(button => !button.hidden).map(button => {
    const {action, tool, commandLabel, commandKeywords} = button.dataset;
    return {
      id: action ? 'action-' + action : 'tool-' + tool,
      label: commandLabel ?? button.getAttribute('aria-label') ?? (button.textContent ?? '').trim().replace(/^\+\s*/, ''),
      group: button.closest<HTMLElement>('[data-command-group]')?.dataset.commandGroup ?? '',
      keywords: [button.title, commandKeywords].filter(Boolean).join(' '),
      icon: button.querySelector('folio-icon use')?.getAttribute('href')?.split('#').at(-1),
      enabled: enabled(button),
      pressed: button.getAttribute('aria-pressed') === 'true' || Boolean(tool && button.classList.contains('active')),
      run: () => { if (button.isConnected && enabled(button)) button.click(); }
    };
  });
}
