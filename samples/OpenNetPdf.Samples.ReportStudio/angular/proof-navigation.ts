import {Component, signal} from '@angular/core';
import {FolioIcon} from './icon';

type NavigationState = {
  page: number;
  pages: readonly {name: string; label: string}[];
  local: boolean;
  go: (page: number) => void;
};

@Component({
  selector: 'folio-proof-pager',
  imports: [FolioIcon],
  host: {class: 'proof-pagination', '(folio-proof-navigation-state)': 'present($event)'},
  template: `
    @let current = state();
    <button id="proof-previous" type="button" aria-label="Previous proof page"
      [disabled]="!current || current.page <= 0" (click)="go(-1)"><folio-icon name="chevron-left"/></button>
    <output id="proof-position" aria-live="polite"
      [textContent]="current && current.pages.length ? (current.page + 1) + ' / ' + current.pages.length : ''"></output>
    <button id="proof-next" type="button" aria-label="Next proof page"
      [disabled]="!current || current.page >= current.pages.length - 1" (click)="go(1)"><folio-icon name="chevron-right"/></button>
  `
})
export class FolioProofPager {
  protected readonly state = signal<NavigationState | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<NavigationState | null>).detail);
  }

  protected go(offset: number) {
    const state = this.state();
    if (state) state.go(state.page + offset);
  }
}

@Component({
  selector: 'nav[folioProofPages]',
  host: {
    '[attr.aria-label]': "state()?.local ? 'PDF pages' : 'Proof pages'",
    '(folio-proof-navigation-state)': 'present($event)'
  },
  template: `
    @if (state(); as current) {
      @for (page of current.pages; track $index) {
        <button type="button" [attr.aria-current]="current.page === $index" (click)="current.go($index)">
          <span>{{ page.label }}</span><strong>{{ page.name }}</strong>
        </button>
      }
    }
  `
})
export class FolioProofPages {
  protected readonly state = signal<NavigationState | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<NavigationState | null>).detail);
  }
}
