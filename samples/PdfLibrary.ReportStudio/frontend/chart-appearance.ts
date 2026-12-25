import {Component, ElementRef, inject, signal} from '@angular/core';
import {markLengths} from '../frontend-runtime/chart-appearance';
import type {ChartAppearanceCommand, ChartAppearanceState, MarkLength} from '../frontend-runtime/chart-appearance';

@Component({
  selector: 'folio-chart-appearance',
  templateUrl: './chart-appearance.html',
  host: {'(folio-chart-appearance-state)': 'present($event)'}
})
export class FolioChartAppearance {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ChartAppearanceState | null>(null);
  protected readonly markLengths = markLengths;
  protected readonly intervals = [3, 4, 5, 6, 7, 8];

  protected present(event: Event) {
    this.state.set((event as CustomEvent<ChartAppearanceState | null>).detail);
  }

  protected edit(command: ChartAppearanceCommand) {
    const chart = this.state();
    if (chart) this.element.dispatchEvent(new CustomEvent('folio-chart-appearance-edit', {detail: {id: chart.id, command}}));
  }

  protected markNumber(key: MarkLength, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'mark-number', key, value: input.valueAsNumber});
    const marks = this.state()?.marks;
    if (marks && input.isConnected) input.value = String(marks.style[key] ?? 1);
  }

  protected grid(value: string) {
    this.edit({type: 'line-grid', value: Number(value)});
  }

  protected percent(value: number) {
    return Number((value * 100).toFixed(6));
  }

  protected opacity(type: 'range-opacity' | 'band-opacity', input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type, value: input.valueAsNumber});
    const line = this.state()?.line;
    const value = type === 'range-opacity' ? line?.range?.highlight.opacity : line?.band?.fill.opacity;
    if (value !== undefined && input.isConnected) input.value = String(this.percent(value));
  }
}
