import {afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import type {ProofMatch} from '../frontend-runtime/proof-text';
import {FolioIcon} from './icon';

type FindRequest = {
  local: boolean;
  search: (term: string, isCurrent: () => boolean) => Promise<ProofMatch[]>;
  page: () => number;
  select: (match: ProofMatch | null) => void;
};

@Component({
  selector: 'folio-proof-find',
  imports: [FolioIcon],
  host: {
    class: 'angular-layout',
    '(folio-proof-find-session)': 'present($event)',
    '(folio-proof-find-open)': 'show()',
    '(folio-proof-find-escape)': 'escape($event)'
  },
  template: `
    <button #toggle id="proof-find" type="button" aria-controls="proof-find-panel" [attr.aria-expanded]="open()"
      [disabled]="!request()" (click)="open() ? hide() : show()">
      <folio-icon name="search"/><span id="proof-find-label">{{ request()?.local ? 'Find in PDF' : 'Find in proof' }}</span>
    </button>
    <div id="proof-find-panel" role="search" aria-label="Find in PDF proof" [hidden]="!open()">
      <label class="sr-only" for="proof-find-query">Find PDF text</label>
      <input #query id="proof-find-query" type="search" placeholder="Find PDF text" maxlength="2000" autocomplete="off"
        (input)="change($event)" (compositionend)="search()" (keydown)="navigate($event)">
      <output id="proof-find-count" aria-live="polite">{{ status() }}</output>
      <button id="proof-find-previous" type="button" aria-label="Previous proof match"
        [disabled]="!multiple()" (click)="step(-1)"><folio-icon name="arrow-up"/></button>
      <button id="proof-find-next" type="button" aria-label="Next proof match"
        [disabled]="!multiple()" (click)="step(1)"><folio-icon name="arrow-down"/></button>
      <button id="proof-find-close" type="button" aria-label="Close proof find" (click)="hide()"><folio-icon name="x"/></button>
    </div>
  `
})
export class FolioProofFind {
  private readonly injector = inject(Injector);
  private readonly query = viewChild.required<ElementRef<HTMLInputElement>>('query');
  private readonly toggle = viewChild.required<ElementRef<HTMLButtonElement>>('toggle');
  private readonly results = signal<ProofMatch[]>([]);
  private index = -1;
  private revision = 0;
  protected readonly request = signal<FindRequest | null>(null);
  protected readonly open = signal(false);
  protected readonly status = signal('');
  protected readonly multiple = computed(() => this.results().length > 1);

  protected present(event: Event) {
    this.hide(false);
    this.request.set((event as CustomEvent<FindRequest | null>).detail);
    this.query().nativeElement.value = '';
  }

  protected show() {
    const request = this.request();
    if (!request) return;
    this.open.set(true);
    afterNextRender(() => {
      if (!this.open() || this.request() !== request) return;
      const input = this.query().nativeElement;
      input.focus();
      input.select();
    }, {injector: this.injector});
    void this.search();
  }

  protected hide(restoreFocus = true) {
    this.open.set(false);
    this.clear();
    if (restoreFocus && this.request()) this.toggle().nativeElement.focus();
  }

  protected escape(event: Event) {
    if (!this.open()) return;
    event.preventDefault();
    this.hide();
  }

  protected change(event: Event) {
    if (!(event instanceof InputEvent) || !event.isComposing) void this.search();
  }

  protected async search() {
    this.clear();
    const request = this.request(), revision = this.revision;
    const term = this.query().nativeElement.value.normalize('NFKC').trim().replace(/\s+/gu, ' ');
    if (!request || !this.open() || !term) return;
    const isCurrent = () => this.request() === request && this.revision === revision && this.open();
    this.status.set('Searching PDF…');
    try {
      const results = await request.search(term, isCurrent);
      if (!isCurrent()) return;
      this.results.set(results);
      if (!results.length) this.status.set('No matches');
      else this.select(Math.max(0, results.findIndex(match => match.index >= request.page())));
    } catch {
      if (isCurrent()) this.status.set('PDF text could not be searched.');
    }
  }

  protected step(offset: number) {
    this.select(this.index + offset);
  }

  protected navigate(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing) return;
    event.preventDefault();
    this.step(event.shiftKey ? -1 : 1);
  }

  private select(index: number) {
    const results = this.results();
    if (!results.length) return;
    this.index = (index + results.length) % results.length;
    this.status.set((this.index + 1) + ' of ' + results.length);
    this.request()?.select(results[this.index]);
  }

  private clear() {
    this.revision++;
    this.results.set([]);
    this.index = -1;
    this.status.set('');
    this.request()?.select(null);
  }
}
