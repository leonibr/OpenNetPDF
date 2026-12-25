import {Component, ElementRef, inject, signal} from '@angular/core';

type Option = {id: string; label: string};
type ResultsState = {id: string; tables: Option[]; tableId: string; columns: Option[];
  fields: {key: string; label: string; value: string}[]; issue?: string};

@Component({
  selector: 'folio-specimen-results',
  host: {class: 'angular-layout', '(folio-specimen-results-state)': 'present($event)'},
  templateUrl: './specimen-results.html'
})
export class FolioSpecimenResults {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ResultsState | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<ResultsState | null>).detail);
  }

  protected select(key: string, event: Event) {
    this.send(key, (event.currentTarget as HTMLSelectElement).value);
  }

  protected send(key: string, value = '') {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent('folio-specimen-results-edit', {
      detail: {id: state.id, key, value}
    }));
  }
}
