import {Component, ElementRef, inject, signal} from '@angular/core';

import {sides} from '../frontend-runtime/page-layout';
import type {LayoutEdit, PageLayoutCommand, PageSetup} from '../frontend-runtime/page-setup';
import type {Side} from '../frontend-runtime/scene-model';

type InsetKind = 'margins' | 'bleed';
type LayoutState = NonNullable<ReturnType<PageSetup['pageStates']>['layout']>;

@Component({
  selector: 'folio-page-layout',
  templateUrl: './page-layout.html',
  host: {
    class: 'angular-layout',
    '(folio-page-layout-state)': 'present($event)',
    '(folio-page-layout-error)': 'showError($event)'
  }
})
export class FolioPageLayout {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<LayoutState | null>(null);
  protected readonly error = signal('');
  protected readonly sides = sides;
  protected readonly groups = [
    {kind: 'margins', title: 'Margins', field: 'Margin'},
    {kind: 'bleed', title: 'Bleed', field: 'Bleed'}
  ] as const;

  present(event: Event) {
    const next = (event as CustomEvent<LayoutState | null>).detail;
    if (this.state()?.id !== next?.id || this.state()?.unit !== next?.unit) this.error.set('');
    this.state.set(next);
  }

  showError(event: Event) {
    this.error.set((event as CustomEvent<string>).detail);
  }

  protected display(state: LayoutState, kind: InsetKind, side: Side | 'all'): string {
    const values = state[kind];
    if (side === 'all' && !this.sides.every(edge => values[edge] === values.top)) return '';
    const points = values[side === 'all' ? 'top' : side];
    return Number((points / state.pointsPerUnit).toFixed(6)).toString();
  }

  protected setOpen(event: Event) {
    const details = event.currentTarget as HTMLDetailsElement;
    const state = this.state();
    if (!details.isConnected || !state || state.open === details.open) return;
    this.command({type: 'open', open: details.open});
    this.state.set({...state, open: details.open});
  }

  protected setInset(kind: InsetKind, side: Side | 'all', input: HTMLInputElement) {
    const state = this.state();
    if (!state) return;
    const points = input.valueAsNumber * state.pointsPerUnit;
    if (Number.isFinite(points)) this.command({type: 'inset', kind, side, points});
    const updated = this.state();
    if (updated && input.isConnected) input.value = this.display(updated, kind, side);
  }

  protected command(edit: LayoutEdit) {
    const state = this.state();
    if (!state) return;
    this.error.set('');
    this.element.dispatchEvent(new CustomEvent<PageLayoutCommand>('folio-page-layout-edit', {detail: {id: state.id, ...edit}}));
  }
}
