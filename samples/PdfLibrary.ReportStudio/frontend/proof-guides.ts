import {Component, ElementRef, inject, signal} from '@angular/core';

type GuideState = {available: boolean; enabled: boolean; separateBleed: boolean};

@Component({
  selector: 'folio-proof-guides',
  host: {
    '[hidden]': '!state().available',
    '(folio-proof-guides-state)': 'present($event)'
  },
  template: `
    <button type="button" [attr.aria-pressed]="state().enabled" aria-controls="proof-page" (click)="toggle()">
      Print guides
    </button>
    @if (state().enabled) {
      <span class="proof-guide-legend" aria-live="polite">
        <span class="proof-guide-key trim">{{state().separateBleed ? 'Trim' : 'Trim and bleed'}}</span>
        @if (state().separateBleed) { <span class="proof-guide-key bleed">Bleed</span> }
      </span>
    }
  `
})
export class FolioProofGuides {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<GuideState>({available: false, enabled: false, separateBleed: false});

  present(event: Event) {
    this.state.set((event as CustomEvent<GuideState>).detail);
  }

  protected toggle() {
    this.element.dispatchEvent(new CustomEvent('folio-proof-guides-toggle', {detail: !this.state().enabled}));
  }
}
