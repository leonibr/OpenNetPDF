import {Component, ElementRef, inject, signal} from '@angular/core';

import type {BaselineEdit, BaselineGridEdit, BaselineState} from '../frontend-runtime/page-setup';
import type {BaselineGrid} from '../frontend-runtime/scene-model';

@Component({
  selector: 'folio-baseline-grid',
  templateUrl: './baseline-grid.html',
  host: {class: 'angular-layout', '(folio-baseline-grid-state)': 'present($event)'}
})
export class FolioBaselineGrid {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<BaselineState | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<BaselineState | null>).detail);
  }

  protected setMode(value: string) {
    if (value === 'master' || value === 'custom' || value === 'off') this.edit({mode: value});
  }

  protected setValue(property: keyof BaselineGrid, input: HTMLInputElement) {
    const current = this.state();
    if (current?.kind !== 'page' || !current.grid) return;
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      input.reportValidity();
      input.value = String(current.grid[property]);
      return;
    }
    const value = input.valueAsNumber;
    this.edit(property === 'step' ? {step: value} : {offset: value});
  }

  protected setAlignment(input: HTMLInputElement) {
    this.edit({aligned: input.checked});
  }

  private edit(value: BaselineEdit) {
    const current = this.state();
    if (current) this.element.dispatchEvent(new CustomEvent<BaselineGridEdit>('folio-baseline-grid-edit', {
      detail: {id: current.id, ...value}
    }));
  }
}
