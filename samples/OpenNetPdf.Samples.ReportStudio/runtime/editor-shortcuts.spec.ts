import {afterEach, describe, expect, it, vi} from 'vitest';
import {commandPaletteButtons, handleEditorKey, type EditorShortcut} from './editor-shortcuts.js';

function viewport() {
  const element = document.createElement('div');
  document.body.append(element);
  return element;
}

function send(target: HTMLElement, key: string, extra: KeyboardEventInit = {},
  context: Partial<Parameters<typeof handleEditorKey>[1]> = {}, escapeHand = false) {
  const dispatch = vi.fn((command: EditorShortcut) => command.type === 'cancel-pan' && escapeHand);
  let prevented = false;
  target.addEventListener('keydown', event => {
    handleEditorKey(event, {viewport: target, tool: 'select', cropping: false, cropPan: false, panning: false,
      linking: false, guideDrag: false, guideSelected: false, selected: true, ...context}, dispatch);
    prevented = event.defaultPrevented;
  }, {once: true});
  target.dispatchEvent(new KeyboardEvent('keydown', {key, ...extra, cancelable: true}));
  return {dispatch, prevented};
}

afterEach(() => { document.body.replaceChildren(); });

describe('editor keyboard routing', () => {
  it('lets editable text and composition events keep their own Delete and tool keys', () => {
    const text = viewport();
    text.setAttribute('contenteditable', 'true');
    expect(send(text, 'Delete').dispatch).not.toHaveBeenCalled();
    expect(send(viewport(), 'r', {isComposing: true}).dispatch).not.toHaveBeenCalled();
  });

  it('cancels a selected hand tool before clearing the editor selection', () => {
    const {dispatch, prevented} = send(viewport(), 'Escape', {}, {}, true);
    expect(dispatch.mock.calls).toEqual([[{type: 'cancel-pan'}]]);
    expect(prevented).toBe(true);
  });

  it('routes shifted arrows to the current crop and suspends shortcuts while a dialog is open', () => {
    const target = viewport();
    expect(send(target, 'ArrowRight', {shiftKey: true}, {cropping: true}).dispatch)
      .toHaveBeenCalledWith({type: 'nudge-crop', x: 10, y: 0});
    const dialog = document.createElement('dialog');
    dialog.open = true;
    document.body.append(dialog);
    expect(send(target, 'Delete').dispatch).not.toHaveBeenCalled();
  });

  it('rechecks a command when it is invoked after the crop state changes', () => {
    const group = viewport();
    group.dataset.commandGroup = 'Report';
    const button = document.createElement('button');
    button.dataset.action = 'export';
    button.textContent = 'Export PDF';
    group.append(button);
    let cropping = false;
    const action = vi.fn();
    button.addEventListener('click', action);
    const [command] = commandPaletteButtons(document, () => cropping);
    expect(command.enabled).toBe(true);
    cropping = true;
    command.run();
    expect(action).not.toHaveBeenCalled();
  });
});
