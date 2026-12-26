import {Component, ElementRef, inject, signal} from '@angular/core';

type Plot = {fixedSpacing: boolean; guides: string; leftInset?: number; rightInset?: number};
type Total = {numberSize?: number; captionSize?: number; captionGap?: number};
type PlotState = {id: string; kind: 'stack'; plot: Plot; limit: number}
  | {id: string; kind: 'total'; total: Total; defaults: Required<Total>};

@Component({
  selector: 'folio-mark-plot',
  templateUrl: './mark-plot.html',
  host: {class: 'angular-layout', '(folio-mark-plot-state)': 'present($event)'}
})
export class FolioMarkPlot {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PlotState | null>(null);
  protected readonly error = signal('');
  protected readonly insets = [
    {key: 'leftInset', label: 'Left plot inset (pt)'},
    {key: 'rightInset', label: 'Right plot inset (pt)'}
  ] as const;
  protected readonly totalFields = [
    {key: 'numberSize', label: 'Total number size (pt)', min: 6, max: 144},
    {key: 'captionSize', label: 'Total caption size (pt)', min: 6, max: 36},
    {key: 'captionGap', label: 'Total caption baseline gap (pt)', min: 6, max: 72}
  ] as const;
  protected readonly guides = [
    {value: 'grid', label: 'Grid lines'}, {value: 'ticks', label: 'Tick marks'}, {value: 'none', label: 'None'}
  ];

  present(event: Event) {
    this.error.set('');
    this.state.set((event as CustomEvent<PlotState | null>).detail);
  }

  protected insetValue(key: 'leftInset' | 'rightInset', input: HTMLInputElement) {
    if (!input.validity.valid) {
      this.error.set(input.validationMessage);
      return;
    }
    this.edit({[key]: input.value === '' ? undefined : input.valueAsNumber});
  }

  protected edit(patch: Partial<Plot>) {
    const state = this.state();
    if (state?.kind === 'stack') this.host.dispatchEvent(new CustomEvent('folio-mark-plot-edit', {
      detail: {id: state.id, plot: {...state.plot, ...patch}}
    }));
  }

  protected totalValue(key: keyof Total, input: HTMLInputElement) {
    if (!input.validity.valid) {
      this.error.set(input.validationMessage);
      return;
    }
    const state = this.state();
    if (state?.kind === 'total') this.host.dispatchEvent(new CustomEvent('folio-mark-plot-edit', {
      detail: {id: state.id, total: {...state.total, [key]: input.value === '' ? undefined : input.valueAsNumber}}
    }));
  }
}
