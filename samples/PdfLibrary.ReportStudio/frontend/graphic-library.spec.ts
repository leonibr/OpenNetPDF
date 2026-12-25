import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioGraphicLibrary} from './graphic-library';

async function mount(cards: {id: string; name: string; count: number; canPlace: boolean; canDelete: boolean}[]) {
  const fixture = TestBed.createComponent(FolioGraphicLibrary);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  const showModal = vi.fn(() => { dialog.open = true; });
  const close = vi.fn(() => {
    dialog.open = false;
    dialog.dispatchEvent(new Event('close'));
  });
  Object.assign(dialog, {showModal, close});
  const command = vi.fn(() => true);
  host.dispatchEvent(new CustomEvent('folio-graphic-library-open', {
    detail: {cards: cards.map(card => ({
      ...card, preview: document.createElementNS('http://www.w3.org/2000/svg', 'svg')
    })), command}
  }));
  await fixture.whenStable();
  const button = (label: string) =>
    [...host.querySelectorAll('button')].find(candidate => candidate.textContent?.trim() === label);
  return {host, dialog, close, command, button};
}

describe('Graphic library', () => {
  it('disables recursive placement and hides deletion of an in-use graphic', async () => {
    const {host, button, command} = await mount([
      {id: 'callout', name: 'Callout', count: 2, canPlace: false, canDelete: false}
    ]);
    expect(host.textContent).toContain('This would refer to the graphic being edited.');
    expect(button('Place Callout')?.disabled).toBe(true);
    expect(button('Delete Callout')).toBeUndefined();
    button('Place Callout')?.click();
    expect(command).not.toHaveBeenCalled();
  });

  it('passes the stable graphic ID to the editor and closes after a successful placement', async () => {
    const {button, dialog, close, command} = await mount([
      {id: 'panel', name: 'Dispatch panel', count: 1, canPlace: true, canDelete: false}
    ]);
    command.mockReturnValueOnce(false);
    button('Place Dispatch panel')?.click();
    expect(dialog.open).toBe(true);
    expect(close).not.toHaveBeenCalled();

    button('Place Dispatch panel')?.click();
    expect(command).toHaveBeenLastCalledWith('place', 'panel');
    expect(close).toHaveBeenCalledOnce();
    expect(dialog.open).toBe(false);
  });
});
