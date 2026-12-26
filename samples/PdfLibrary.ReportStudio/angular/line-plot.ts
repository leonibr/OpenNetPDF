import {Component, ElementRef, inject, signal} from '@angular/core';

type Plot = {lineWidth?: number; marker?: string; markerSize?: number; gridColor?: string};
type Range = {edges?: string; padding?: number; extendTop?: number; captionPosition?: string; values?: boolean};
type Labels = {axisFont?: string; axisSize?: number; valueGap?: number; endFont?: string; endSize?: number;
  endGap?: number; endBaseline?: number; readingSize?: number};
type Reading = {position?: string; distance?: number; color?: string};
type Series = {id: string; label: string; color: string; reading?: Reading};
type Section = 'plot' | 'range' | 'labels';
type Key = keyof Plot | keyof Range | keyof Labels;
type PlotState = {id: string; plot: Plot; range?: Range; labels?: Labels; series: Series[]; automaticGridColor: string};

@Component({
  selector: 'folio-line-plot',
  templateUrl: './line-plot.html',
  host: {class: 'angular-layout', '(folio-line-plot-state)': 'present($event)'}
})
export class FolioLinePlot {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PlotState | null>(null);
  protected readonly error = signal('');
  protected readonly fontOptions = [
    {key: 'sans', label: 'Sans serif'}, {key: 'bold', label: 'Bold sans serif'},
    {key: 'serif', label: 'Serif'}, {key: 'mono', label: 'Monospace'}
  ];
  protected readonly labelLengths = [
    {key: 'axisSize', label: 'Axis label size (pt)', min: 6, max: 24, fallback: ''},
    {key: 'valueGap', label: 'Value label gap from plot (pt)', min: 0, max: 72, fallback: '5'},
    {key: 'endSize', label: 'End label size (pt)', min: 6, max: 24, fallback: '10'},
    {key: 'endGap', label: 'End label gap from plot (pt)', min: 0, max: 72, fallback: '6'},
    {key: 'endBaseline', label: 'End label baseline offset (pt)', min: -24, max: 24, fallback: '3'},
    {key: 'readingSize', label: 'Highlighted reading size (pt)', min: 6, max: 24, fallback: '10'}
  ] as const;

  present(event: Event) {
    this.error.set('');
    this.state.set((event as CustomEvent<PlotState | null>).detail);
  }

  protected length(section: Section, key: Key, input: HTMLInputElement) {
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      this.error.set(input.validationMessage || 'Enter a number in points.');
      return;
    }
    this.edit(section, key, input.valueAsNumber);
  }

  protected edit(section: Section, key: Key, value?: number | string) {
    const state = this.state();
    if (state) this.host.dispatchEvent(new CustomEvent('folio-line-plot-edit', {detail: {id: state.id, section, key, value}}));
  }

  protected reading(series: Series, key: keyof Reading, value?: string | number) {
    const state = this.state();
    if (state) this.host.dispatchEvent(new CustomEvent('folio-line-plot-edit', {
      detail: {id: state.id, section: 'reading', series: series.id, key, value}
    }));
  }

  protected readingDistance(series: Series, input: HTMLInputElement) {
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      this.error.set(input.validationMessage || 'Enter a number in points.');
      return;
    }
    this.reading(series, 'distance', input.valueAsNumber);
  }
}
