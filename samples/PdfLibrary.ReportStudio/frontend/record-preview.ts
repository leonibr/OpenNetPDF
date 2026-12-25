import {Component, ElementRef, inject, signal} from '@angular/core';

import type {RecordPreviewEdit, RecordEditor} from '../frontend-runtime/record-editor';

type Preview = NonNullable<ReturnType<RecordEditor['previewState']>>;

@Component({
  selector: 'folio-record-preview',
  template: `
    @if (state(); as preview) {
      <div class="record-preview">
        @if (preview.records.length) {
          <label>Preview record
            <select #record [value]="preview.row" (change)="select(preview.id, record.value)">
              @for (option of preview.records; track option.row) {
                <option [value]="option.row" [selected]="preview.row === option.row">
                  {{option.row + 1}} · {{option.key || 'Blank key'}}
                </option>
              }
            </select>
          </label>
          <span>{{preview.records.length}} {{preview.records.length === 1 ? 'record' : 'records'}}</span>
        } @else {
          <span>{{preview.filtered ? 'No records match the page filter.' : 'No records in the current dataset.'}}</span>
        }
      </div>
    }
  `,
  host: {'(folio-record-preview-state)': 'present($event)'}
})
export class FolioRecordPreview {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<Preview | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<Preview | null>).detail);
  }

  protected select(id: string, value: string) {
    this.element.dispatchEvent(new CustomEvent<RecordPreviewEdit>('folio-record-preview-edit', {detail: {id, row: Number(value)}}));
  }
}
