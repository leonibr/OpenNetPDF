import {Component, computed, ElementRef, inject, signal} from '@angular/core';

import type {ColumnGridEdit, PageSetup} from '../frontend-runtime/page-setup';

type GridState = ReturnType<PageSetup['columnState']>;

@Component({
  selector: 'folio-column-grid',
  templateUrl: './column-grid.html',
  host: {class: 'angular-layout', '(folio-column-grid-state)': 'present($event)'}
})
export class FolioColumnGrid {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<GridState | null>(null);
  protected readonly mode = computed(() => this.state()?.grid?.count.toString() ?? 'master');

  present(event: Event) {
    this.state.set((event as CustomEvent<GridState | null>).detail);
  }

  protected display(points: number, factor: number) {
    return Number((points / factor).toFixed(4));
  }

  protected setCount(value: string) {
    this.edit({count: value === 'master' ? null : Number(value)});
  }

  protected setGutter(input: HTMLInputElement) {
    const state = this.state();
    if (!state?.grid) return;
    if (Number.isFinite(input.valueAsNumber)) {
      this.edit({gutter: input.valueAsNumber * state.pointsPerUnit});
    }
    const updated = this.state();
    if (updated?.grid && input.isConnected) input.value = String(this.display(updated.grid.gutter, updated.pointsPerUnit));
  }

  private edit(value: {count: number | null} | {gutter: number}) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<ColumnGridEdit>('folio-column-grid-edit', {detail: {id: state.id, ...value}}));
  }
}
