import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import type {CropPanelCommand, CropPanelState} from '../frontend-runtime/photo-crop-edit';
import {FolioPhotoCrop} from './photo-crop';

describe('Photo crop controls', () => {
  it('updates zoom and enables Apply only after a change in the crop draft', async () => {
    const fixture = TestBed.createComponent(FolioPhotoCrop);
    fixture.detectChanges();
    const host: HTMLElement = fixture.nativeElement;
    const command = vi.fn();
    host.addEventListener('folio-photo-crop-edit', event => command((event as CustomEvent<CropPanelCommand>).detail));
    const live: CropPanelState = {mode: 'live', id: 'photo', zoom: 100, changed: false, canZoom: true, showOutside: true};
    const show = async (detail: CropPanelState) => {
      host.dispatchEvent(new CustomEvent('folio-photo-crop-state', {detail}));
      await fixture.whenStable();
    };

    await show(live);
    const apply = host.querySelector<HTMLButtonElement>('.crop-actions .primary')!;
    const slider = host.querySelector<HTMLInputElement>('input[type=range]')!;
    expect(apply.disabled).toBe(true);
    slider.value = '145';
    slider.dispatchEvent(new Event('input'));
    expect(command).toHaveBeenCalledWith({mode: 'live', id: 'photo', kind: 'zoom', value: 145});
    await show({...live, zoom: 145, changed: true});
    expect(slider.getAttribute('aria-valuetext')).toBe('145%');
    apply.click();
    expect(command).toHaveBeenLastCalledWith({mode: 'live', id: 'photo', kind: 'apply'});
  });
});
