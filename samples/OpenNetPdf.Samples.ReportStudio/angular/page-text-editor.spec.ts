import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioPageTextEditor} from './page-text-editor';

async function mount() {
  const fixture = TestBed.createComponent(FolioPageTextEditor);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  dialog.showModal = () => {dialog.open = true;};
  const edit = vi.fn();
  const finish = vi.fn();
  const format = vi.fn((_style: unknown, selection: {start: number; end: number}) => selection);
  host.dispatchEvent(new CustomEvent('folio-page-text-editor-open', {detail: {
    text: 'A cup of tea', fonts: [['0', 'Lato Regular']], color: '#192940', x: 0, y: 0,
    valid: (text: string) => !text.includes('🌱'), edit, format, finish
  }}));
  await fixture.whenStable();
  const input = dialog.querySelector('textarea')!;
  const apply = dialog.querySelector<HTMLButtonElement>('[value=apply]')!;
  const change = (value: string, composing = false) => {
    input.value = value;
    input.dispatchEvent(new InputEvent('input', {bubbles: true, isComposing: composing}));
  };
  return {dialog, input, apply, change, edit, format, finish, fixture};
}

describe('Page text editor', () => {
  it('previews completed composition with the original selection and normalized text', async () => {
    const {input, change, edit} = await mount();
    input.setSelectionRange(9, 12);
    input.dispatchEvent(new InputEvent('beforeinput', {bubbles: true}));
    change('A cup of cafe', true);
    change('A cup of cafe\u0301', true);
    expect(edit).not.toHaveBeenCalled();
    input.dispatchEvent(new CompositionEvent('compositionend', {bubbles: true}));
    expect(edit).toHaveBeenCalledOnce();
    expect(edit).toHaveBeenCalledWith('A cup of café', {start: 9, end: 12});
    expect(input.value).toBe('A cup of café');
  });

  it('keeps invalid input out of the live preview and forwards cancellation', async () => {
    const {dialog, input, apply, change, edit, format, finish, fixture} = await mount();
    change('A cup of 🌱');
    await fixture.whenStable();
    expect(apply.disabled).toBe(true);
    input.dispatchEvent(new KeyboardEvent('keydown', {key: 'b', ctrlKey: true, bubbles: true, cancelable: true}));
    expect(edit).not.toHaveBeenCalled();
    expect(format).not.toHaveBeenCalled();
    dialog.returnValue = 'cancel';
    dialog.open = false;
    dialog.dispatchEvent(new Event('close'));
    expect(finish).toHaveBeenCalledWith(false);
  });
});
