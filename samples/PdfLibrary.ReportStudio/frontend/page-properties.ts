import {Component, signal} from '@angular/core';
import type {PageProperties, PagePropertyEdit} from '../frontend-runtime/page-properties';

@Component({
  selector: 'folio-page-properties',
  templateUrl: './page-properties.html',
  host: {'(folio-page-properties-state)': 'present($event)'}
})
export class FolioPageProperties {
  protected readonly state = signal<PageProperties | null>(null);
  protected readonly error = signal('');

  protected present(event: Event) {
    const next = (event as CustomEvent<PageProperties | null>).detail;
    if (this.state()?.id !== next?.id) this.error.set('');
    this.state.set(next);
  }

  protected edit(command: PagePropertyEdit) {
    this.error.set(this.state()?.edit(command) ?? '');
  }

  protected setNumber(property: 'width' | 'height' | 'firstPageNumber', input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber))
      this.edit({type: property === 'firstPageNumber' ? 'number' : property, value: input.valueAsNumber});
    const page = this.state();
    if (page && input.isConnected) input.value = String(page[property]);
  }

  protected setBookmark(value: string) {
    const level = Number(value);
    this.edit({type: 'bookmark', value: level === 1 || level === 2 || level === 3 ? level : undefined});
  }
}
