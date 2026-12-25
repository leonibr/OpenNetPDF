import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import type {LibraryAsset, PhotoSize} from '../frontend-runtime/photo-model';
import {FolioImageLibrary} from './image-library';

function asset(name: string): LibraryAsset {
  return {key: 'photo', name, sample: false, url: '/photos/' + name, uses: [], recordUses: []};
}

function mount() {
  const fixture = TestBed.createComponent(FolioImageLibrary);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  Object.assign(dialog, {
    showModal() { dialog.open = true; },
    close() { dialog.open = false; dialog.dispatchEvent(new Event('close')); }
  });
  const place = vi.fn();
  const dimensions = vi.fn<(url: string) => Promise<PhotoSize>>();
  async function open(photo: LibraryAsset) {
    host.dispatchEvent(new CustomEvent('folio-image-library-open', {detail: {
      replacement: false, catalog: () => [photo], dimensions, place
    }}));
    await fixture.whenStable();
  }
  const button = (selector: string) => dialog.querySelector<HTMLButtonElement>(selector)!;
  return {fixture, dialog, place, dimensions, open, button};
}

describe('Image library', () => {
  it('shares a decode between inspecting and placing the same photo', async () => {
    const {fixture, button, dimensions, place, open} = mount();
    const photo = asset('wind');
    dimensions.mockResolvedValue({width: 640, height: 480});
    await open(photo);
    button('[data-details]').click();
    button('.media-place').click();
    await fixture.whenStable();
    expect(dimensions).toHaveBeenCalledOnce();
    expect(place).toHaveBeenCalledWith({...photo, width: 640, height: 480});
  });

  it('ignores image results when the dialog has reopened for another project', async () => {
    const {fixture, dialog, button, place, dimensions, open} = mount();
    let finish!: (size: PhotoSize) => void;
    const pending = new Promise<PhotoSize>(resolve => {finish = resolve;});
    dimensions.mockReturnValueOnce(pending).mockResolvedValue({width: 200, height: 100});
    await open(asset('wind'));
    button('[data-details]').click();
    button('.media-place').click();
    dialog.close();
    await open(asset('crops'));
    button('[data-details]').click();
    finish({width: 640, height: 480});
    await pending;
    await fixture.whenStable();
    expect(place).not.toHaveBeenCalled();
    expect(dialog.querySelector('#image-details-title')?.textContent).toBe('crops');
    expect(dialog.querySelector('#image-information')?.textContent).toContain('200 × 100 px');
  });
});
