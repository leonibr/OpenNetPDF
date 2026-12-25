import {Component, ElementRef, inject, signal} from '@angular/core';

import type {RecordPhotoEdit, RecordEditor} from '../frontend-runtime/record-editor';

type RecordPhoto = NonNullable<ReturnType<RecordEditor['photoState']>>;

@Component({
  selector: 'folio-record-photo',
  template: `
    @if (state(); as current) {
      <section class="property-group" aria-label="Record photo">
        <label class="field"><span>Record photo column</span>
          <select #column [value]="current.column" (change)="choose(current.id, column.value)">
            <option value="">Use frame image</option>
            @for (option of current.columns; track option.id) {
              <option [value]="option.id" [selected]="option.id === current.column">{{option.label}}</option>
            }
          </select>
        </label>
        @if (current.issue) { <p class="muted overset" role="status">{{current.issue}}</p> }
        @else if (current.column) {
          <p class="muted">{{current.image || 'This record uses the frame image.'}}</p>
        }
      </section>
    }
  `,
  host: {'(folio-record-photo-state)': 'present($event)'}
})
export class FolioRecordPhoto {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<RecordPhoto | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<RecordPhoto | null>).detail);
  }

  protected choose(id: string, column: string) {
    this.element.dispatchEvent(new CustomEvent<RecordPhotoEdit>('folio-record-photo-edit', {detail: {id, column}}));
  }
}
