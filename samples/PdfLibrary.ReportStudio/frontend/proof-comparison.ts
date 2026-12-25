import {Component, ElementRef, inject, signal} from '@angular/core';
import {FolioIcon} from './icon';

import type {Command, Comparison} from '../frontend-runtime/proof-comparison-model';

@Component({
  selector: 'folio-proof-comparison',
  imports: [FolioIcon],
  templateUrl: './proof-comparison.html',
  host: {class: 'angular-layout', '(folio-proof-comparison-state)': 'present($event)'}
})
export class FolioProofComparison {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<Comparison | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<Comparison | null>).detail);
  }

  protected load(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    if (file) this.emit({type: 'file', file});
  }

  protected close(dialog: HTMLDialogElement) { dialog.close(); }

  protected jump(type: 'page' | 'reference', input: HTMLInputElement) {
    const state = this.state();
    if (!state) return;
    const maximum = type === 'page' ? state.pages : state.referencePages;
    const value = Number.isFinite(input.valueAsNumber)
      ? Math.max(1, Math.min(maximum, Math.round(input.valueAsNumber))) : state[type];
    input.value = value ? String(value) : '';
    if (value) this.emit({type, value});
  }

  protected emit(command: Command) {
    this.element.dispatchEvent(new CustomEvent('folio-proof-comparison-command', {detail: command}));
  }
}
