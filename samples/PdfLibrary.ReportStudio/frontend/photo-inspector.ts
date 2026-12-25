import {Component, ElementRef, inject, signal} from '@angular/core';

import type {PhotoInspectorAction, PhotoInspectorCommand} from '../frontend-runtime/photo-authoring';

export type PhotoInspectorState = {id: string; canEditCrop: boolean; canAddCrop: boolean};

@Component({
  selector: 'folio-photo-inspector',
  host: {'(folio-photo-inspector-state)': 'present($event)'},
  template: `
    @if (state(); as photo) {
      <section class="property-group">
        <h2>Image</h2>
        <div class="button-row">
          <button type="button" (click)="run('replace')">Replace photo</button>
          <button type="button" (click)="run('resolution')">Check photo resolution</button>
          @if (photo.canEditCrop) {
            <button type="button" (click)="run('edit-crop')">Edit crop on page</button>
          }
          @if (photo.canAddCrop) {
            <button type="button" (click)="run('add-crop')">Crop photo</button>
          }
        </div>
      </section>
    }
  `
})
export class FolioPhotoInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PhotoInspectorState | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<PhotoInspectorState | null>).detail);
  }

  protected run(action: PhotoInspectorAction) {
    const photo = this.state();
    if (photo) this.element.dispatchEvent(new CustomEvent<PhotoInspectorCommand>('folio-photo-inspector-action', {detail: {id: photo.id, action}}));
  }
}
