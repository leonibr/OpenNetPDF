import {Component, ElementRef, inject, signal} from '@angular/core';
import type {CropPanelCommand, CropPanelState} from '../frontend-runtime/photo-crop-edit';

@Component({
  selector: 'folio-photo-crop',
  templateUrl: './photo-crop.html',
  host: {class: 'angular-layout', '(folio-photo-crop-state)': 'present($event)'}
})
export class FolioPhotoCrop {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<CropPanelState | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<CropPanelState | null>).detail);
  }

  protected send(command: CropPanelCommand) {
    this.host.dispatchEvent(new CustomEvent<CropPanelCommand>('folio-photo-crop-edit', {detail: command}));
  }

  protected editNumber(id: string, kind: 'width' | 'height' | 'zoom' | 'focus-x' | 'focus-y',
    input: HTMLInputElement, previous: number) {
    if (!Number.isFinite(input.valueAsNumber)) { input.value = String(previous); return; }
    this.send({mode: 'frame', id, kind, value: input.valueAsNumber});
  }

  protected setFit(id: string, value: string) {
    if (value === 'cover' || value === 'contain') this.send({mode: 'frame', id, kind: 'fit', value});
  }
}
