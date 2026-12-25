import {afterNextRender, Component, computed, ElementRef, inject, Injectable, Injector, signal, viewChild} from '@angular/core';
import {findMatches, type SearchDocument, type SearchMatch} from '../frontend-runtime/find-text';
import type {SearchRequest} from '../frontend-runtime/find-session';
import {FolioIcon} from './icon';

const resultLimit = 120;

@Injectable({providedIn: 'root'})
export class DocumentSearchVisibility {
  readonly open = signal(false);
}

@Component({
  selector: 'section[folioDocumentSearch]',
  imports: [FolioIcon],
  host: {
    '[hidden]': '!visibility.open()',
    '(folio-document-search-open)': 'open($event)',
    '(folio-document-search-refresh)': 'refresh()',
    '(keydown.escape)': 'close($event)'
  },
  templateUrl: './document-search.html'
})
export class FolioDocumentSearch {
  protected readonly visibility = inject(DocumentSearchVisibility);
  private readonly injector = inject(Injector);
  private readonly element = inject<ElementRef<HTMLElement>>(ElementRef).nativeElement;
  private readonly queryInput = viewChild.required<ElementRef<HTMLInputElement>>('query');
  private readonly results = viewChild.required<ElementRef<HTMLOListElement>>('results');
  private request: SearchRequest | null = null;
  private sources: SearchDocument[] | null = null;
  private replacing = false;
  private readonly query = signal('');
  private readonly windowStart = signal(-1);
  protected readonly index = signal(-1);
  protected readonly matches = signal<SearchMatch[]>([]);
  protected readonly matchCase = signal(false);
  protected readonly wholeWords = signal(false);
  protected readonly error = signal('');
  protected readonly canReplace = computed(() => !!this.matches()[this.index()]?.edit);
  protected readonly canReplaceAll = computed(() => this.matches().some(match => match.edit));
  protected readonly count = computed(() => {
    if (!this.query()) return '';
    const count = this.matches().length, index = this.index();
    const total = count + (count === 1 ? ' match' : ' matches');
    return index < 0 ? total : (index + 1) + ' of ' + total;
  });
  protected readonly visible = computed(() => {
    const matches = this.matches(), start = this.windowStart();
    if (start < 0) return [];
    return matches.slice(start, start + resultLimit).map((match, offset) => {
      const context = match.document.text;
      const lead = Math.max(0, match.start - 32), tail = Math.min(context.length, match.end + 42);
      return {
        index: start + offset,
        location: match.location + ' · ' + match.layer.slice(0, 60)
          + (match.edit ? '' : match.document.locked ? ' · Locked' : ' · Read only'),
        before: (lead ? '…' : '') + context.slice(lead, match.start),
        hit: context.slice(match.start, match.end),
        after: context.slice(match.end, tail) + (tail < context.length ? '…' : '')
      };
    });
  });

  protected open(event: Event) {
    const request = (event as CustomEvent<SearchRequest>).detail;
    if (request.toggle && this.visibility.open()) {
      this.close();
      return;
    }
    this.request = request;
    this.visibility.open.set(true);
    this.error.set('');
    this.refresh();
    afterNextRender(() => {
      if (this.request !== request || !this.visibility.open()) return;
      const query = this.queryInput().nativeElement;
      query.focus({preventScroll: true});
      query.select();
    }, {injector: this.injector});
  }

  protected close(event?: Event) {
    if (!this.visibility.open()) return;
    event?.preventDefault();
    event?.stopPropagation();
    this.visibility.open.set(false);
    this.error.set('');
    this.request?.clear();
    this.request = null;
    this.sources = null;
    this.matches.set([]);
    this.windowStart.set(-1);
    this.element.ownerDocument.querySelector<HTMLButtonElement>('[data-action=find]')?.focus({preventScroll: true});
  }

  protected refresh() {
    if (!this.visibility.open() || this.replacing) return;
    this.sources = null;
    this.search(this.index());
  }

  protected changeQuery(event?: Event) {
    if (event instanceof InputEvent && event.isComposing) return;
    this.query.set(this.queryInput().nativeElement.value);
    this.updateQuery();
  }

  protected updateQuery() {
    this.error.set('');
    this.search();
  }

  protected navigate(event: KeyboardEvent) {
    if (event.key !== 'Enter' || event.isComposing) return;
    event.preventDefault();
    this.step(event.shiftKey ? -1 : 1);
  }

  protected step(direction: number) {
    const index = this.index();
    const next = index >= 0 ? index + direction : direction > 0 ? 0 : this.matches().length - 1;
    this.select(next);
  }

  protected select(position: number) {
    const matches = this.matches();
    if (!matches.length) return;
    const index = (position + matches.length) % matches.length;
    this.index.set(index);
    this.error.set('');
    this.positionWindow(index, matches.length);
    if (this.request?.reveal(matches[index]) === false) {
      this.refresh();
      this.error.set('The search results changed. Select a match to show its current location.');
      return;
    }
    afterNextRender(() => {
      if (this.visibility.open() && this.index() === index)
        this.results().nativeElement.querySelector('[aria-current="true"]')?.scrollIntoView?.({block: 'nearest'});
    }, {injector: this.injector});
  }

  protected replace(all: boolean, replacement: string) {
    const request = this.request;
    if (!request) return;
    const matches = this.matches(), index = this.index(), current = matches[index];
    const batch = all ? matches.filter(match => match.edit) : current?.edit ? [current] : [];
    if (!batch.length) return;
    const value = replacement.normalize('NFC');
    const nextIndex = index + (value === current?.document.text.slice(current.start, current.end) ? 1 : 0);
    this.replacing = true;
    try {
      const changed = request.replace(batch, value);
      this.error.set('');
      if (changed) {
        this.sources = null;
        this.search(index);
      }
      const remaining = this.matches();
      if (!all && changed && current?.edit && remaining.length) {
        const end = current.edit.start + value.length;
        const after = remaining.findIndex(match => match.edit && match.document.entry.id === current.document.entry.id && match.edit.start >= end);
        this.select(after < 0 ? Math.min(nextIndex, remaining.length - 1) : after);
      } else if (!all && !changed) this.select(nextIndex);
    } catch (error) {
      this.error.set(error instanceof Error ? error.message : 'The text could not be replaced.');
    } finally {
      this.replacing = false;
    }
  }

  private search(active = -1) {
    const request = this.request;
    if (!request) return;
    request.clear();
    const query = this.query().normalize('NFC');
    const matches = query ? findMatches(this.sources ??= request.documents(), query, {
      matchCase: this.matchCase(), wholeWords: this.wholeWords()
    }) : [];
    const index = active < matches.length ? active : -1;
    this.matches.set(matches);
    this.index.set(index);
    this.windowStart.set(-1);
    this.positionWindow(index, matches.length);
    this.results().nativeElement.scrollTop = 0;
  }

  private positionWindow(index: number, total: number) {
    const start = this.windowStart();
    if (start >= 0 && index >= start && index < start + resultLimit) return;
    this.windowStart.set(Math.max(0, Math.min(index - Math.floor(resultLimit / 2), total - resultLimit)));
  }
}
