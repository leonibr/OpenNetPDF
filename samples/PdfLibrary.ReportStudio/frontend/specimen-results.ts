import {Component, ElementRef, inject, signal} from '@angular/core';

import type {SpecimenResultsEdit, SpecimenResultsState as ResultsState} from '../frontend-runtime/sample-report-editor';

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

  protected select(key: SpecimenResultsEdit['key'], event: Event) {
    this.send(key, (event.currentTarget as HTMLSelectElement).value);
  }

  protected send(key: SpecimenResultsEdit['key'], value = '') {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<SpecimenResultsEdit>('folio-specimen-results-edit', {
      detail: {id: state.id, key, value}
    }));
  }
}
