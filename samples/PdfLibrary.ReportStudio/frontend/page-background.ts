import {Component, ElementRef, inject, signal} from '@angular/core';

import type {PageBackgroundEdit, PageSetup} from '../frontend-runtime/page-setup';

type PageBackground = NonNullable<ReturnType<PageSetup['pageStates']>['background']>;

@Component({
  selector: 'folio-page-background',
  host: {'(folio-page-background-state)': 'present($event)'},
  template: `
    @if (state(); as page) {
      <section class="property-group" aria-label="Page background">
        <label class="text-fit-toggle">
          <input type="checkbox" [checked]="page.color !== undefined" (change)="toggle(page, $event)">
          <span>Fill page and bleed</span>
        </label>
        @if (page.color; as color) {
          <label class="field"><span>Background color</span>
            <input type="color" [value]="color" (change)="changeColor(page.pageId, $event)">
          </label>
        }
      </section>
    }
  `
})
export class FolioPageBackground {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PageBackground | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<PageBackground | null>).detail);
  }

  protected toggle(page: PageBackground, event: Event) {
    this.change(page.pageId, (event.currentTarget as HTMLInputElement).checked ? page.suggested : null);
  }

  protected changeColor(pageId: string, event: Event) {
    this.change(pageId, (event.currentTarget as HTMLInputElement).value);
  }

  private change(pageId: string, color: string | null) {
    this.element.dispatchEvent(new CustomEvent<PageBackgroundEdit>('folio-page-background-change', {detail: {pageId, color}}));
  }
}
