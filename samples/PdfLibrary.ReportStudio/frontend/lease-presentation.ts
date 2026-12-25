import {Component, ElementRef, inject, signal} from '@angular/core';

type State = {id: string; legend: boolean; assumptions: boolean};
type Choice = 'legend' | 'assumptions' | 'alternatives' | 'method';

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

  protected request(choice: Choice, event?: Event) {
    const state = this.state();
    if (!state) return;
    this.element.dispatchEvent(new CustomEvent('folio-lease-presentation', {detail: {
      id: state.id, choice, enabled: event ? (event.currentTarget as HTMLInputElement).checked : undefined
    }}));
  }
}
