import {Component, ElementRef, inject, signal} from '@angular/core';

import type {LeasePresentationEdit, LeasePresentationState as State} from '../frontend-runtime/sample-report-editor';

@Component({
  selector: 'folio-lease-presentation',
  host: {class: 'angular-layout', '(folio-lease-state)': 'present($event)'},
  templateUrl: './lease-presentation.html'
})
export class FolioLeasePresentation {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<State | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<State | null>).detail);
  }

  protected request(choice: LeasePresentationEdit['choice'], event?: Event) {
    const state = this.state();
    if (!state) return;
    this.element.dispatchEvent(new CustomEvent<LeasePresentationEdit>('folio-lease-presentation', {detail: {
      id: state.id, choice, enabled: event ? (event.currentTarget as HTMLInputElement).checked : undefined
    }}));
  }
}
