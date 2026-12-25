import {Component, ElementRef, inject, signal} from '@angular/core';

import type {CaptionCommand, CaptionEdit as Edit, CaptionPanel as Panel} from '../frontend-runtime/caption-editor';

@Component({
  selector: 'folio-photo-caption',
  host: {class: 'angular-layout', '(folio-caption-state)': 'present($event)'},
  templateUrl: './photo-caption.html'
})
export class FolioPhotoCaption {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly panel = signal<Panel | null>(null);

  present(event: Event) {
    this.panel.set((event as CustomEvent<Panel | null>).detail);
  }

  protected send(edit: Edit) {
    const panel = this.panel();
    if (!panel) return;
    this.element.dispatchEvent(new CustomEvent<CaptionCommand>('folio-caption-edit', {
      detail: {photoId: panel.photoId, captionId: panel.captionId, edit}
    }));
  }

  protected setPosition(event: Event) {
    const value = (event.currentTarget as HTMLSelectElement).value;
    if (value === 'above' || value === 'below') this.send({kind: 'position', value});
  }

  protected setGap(event: Event, previous: number) {
    const input = event.currentTarget as HTMLInputElement;
    if (!input.reportValidity()) {
      input.value = String(previous);
      return;
    }
    this.send({kind: 'gap', value: input.valueAsNumber});
  }
}
