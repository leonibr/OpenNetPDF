import {Component, ElementRef, inject, signal} from '@angular/core';
import {chartStyles} from '../frontend-runtime/chart-inspector';
import type {ChartInspectorCommand, ChartInspectorState, ChartNumberSetting} from '../frontend-runtime/chart-inspector';

@Component({
  selector: 'folio-chart-inspector',
  templateUrl: './chart-inspector.html',
  host: {'(folio-chart-inspector-state)': 'present($event)'}
})
export class FolioChartInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ChartInspectorState | null>(null);
  protected readonly styles = chartStyles;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<ChartInspectorState | null>).detail);
  }

  protected edit(command: ChartInspectorCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent('folio-chart-inspector-edit', {detail: {id: state.id, command}}));
  }

  protected number(key: ChartNumberSetting, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'number', key, value: input.valueAsNumber});
    const chart = this.state()?.chart;
    if (chart && input.isConnected)
      input.value = String(key === 'width' || key === 'height' ? chart[key] : chart.binding?.[key] ?? '');
  }

  protected multiplier(index: number, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'multiplier', index, value: input.valueAsNumber});
    const series = this.state()?.linked?.series[index];
    if (series && input.isConnected) input.value = String(series.multiplier ?? 1);
  }
}
