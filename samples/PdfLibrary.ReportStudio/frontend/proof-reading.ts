import {Component, computed, ElementRef, inject, signal} from '@angular/core';
import {FolioIcon} from './icon';

import type {ProofReadingCommand, ProofReadingState, ReadingEntry} from '../frontend-runtime/proof-reading';

@Component({
  selector: 'folio-proof-reading',
  imports: [FolioIcon],
  templateUrl: './proof-reading.html',
  host: {'(folio-proof-reading-state)': 'present($event)'}
})
export class FolioProofReading {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ProofReadingState | null>(null);
  protected readonly selected = signal<number | null>(null);
  protected readonly expanded = signal<ReadonlySet<number>>(new Set());
  protected readonly visible = computed(() => {
    const openParents = new Set<number | null>([null]);
    const expanded = this.expanded();
    return (this.state()?.entries ?? []).filter(entry => {
      if (!openParents.has(entry.parent)) return false;
      if (expanded.has(entry.id)) openParents.add(entry.id);
      return true;
    });
  });

  present(event: Event) {
    const next = (event as CustomEvent<ProofReadingState | null>).detail;
    if (next?.page !== this.state()?.page) {
      this.selected.set(null);
      this.expanded.set(new Set());
    }
    this.state.set(next);
  }

  protected toggle(id: number) {
    this.expanded.update(expanded => {
      const next = new Set(expanded);
      if (!next.delete(id)) next.add(id);
      return next;
    });
  }

  protected select(entry: ReadingEntry) {
    this.selected.set(entry.id);
    this.emit({type: 'select', id: entry.id});
  }

  protected emit(command: ProofReadingCommand) {
    this.element.dispatchEvent(new CustomEvent<ProofReadingCommand>('folio-proof-reading-command', {detail: command}));
  }
}
