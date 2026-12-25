import {Component, computed, ElementRef, inject, signal} from '@angular/core';

import type {ChartAxis as Axis, ChartReferenceLine as Target} from '../frontend-runtime/chart-model';
import {maxAxisIntervals, validValueAxis} from '../frontend-runtime/chart-scale';
import type {ChartScaleState, LegendPlacement} from '../frontend-runtime/chart-panels';

@Component({
  selector: 'folio-chart-scale',
  templateUrl: './chart-scale.html',
  host: {class: 'angular-layout', '(folio-chart-scale-state)': 'present($event)'}
})
export class FolioChartScale {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ChartScaleState | null>(null);
  protected readonly fixed = signal(false);
  protected readonly showTarget = signal(false);
  protected readonly axis = signal<Axis>({minimum: 0, maximum: 100, intervals: 4});
  protected readonly target = signal<Target>({value: 50, label: 'Target', color: '#b04b2d'});
  protected readonly calendar = signal(false);
  protected readonly dateTickDays = signal(7);
  protected readonly showHeading = signal(true);
  protected readonly intervals = Array.from({length: maxAxisIntervals - 1}, (_, index) => index + 2);
  protected readonly invalidAxis = computed(() => {
    if (!this.fixed()) return false;
    const {minimum, maximum} = this.axis();
    return !validValueAxis(this.axis())
      || Boolean(this.state()?.needsZero && (minimum > 0 || maximum < 0));
  });
  protected readonly invalidTarget = computed(() => this.showTarget() && !Number.isFinite(this.target().value));
  protected readonly invalidDateInterval = computed(() => this.calendar() &&
    (!Number.isInteger(this.dateTickDays()) || this.dateTickDays() < 1 || this.dateTickDays() > 365));

  present(event: Event) {
    const state = (event as CustomEvent<ChartScaleState | null>).detail;
    const previous = this.state();
    this.state.set(state);
    if (!state || (state.id === previous?.id && state.axis === previous.axis && state.target === previous.target
      && state.line?.dateTickDays === previous.line?.dateTickDays && state.line?.showHeading === previous.line?.showHeading))
      return;
    const axis = state.axis ?? state.suggested;
    this.fixed.set(!!state.axis);
    this.showTarget.set(!!state.target);
    this.axis.set(axis);
    this.target.set(state.target ?? {value: (axis.minimum + axis.maximum) / 2, label: 'Target', color: '#b04b2d'});
    this.calendar.set(state.line?.dateTickDays != null);
    this.dateTickDays.set(state.line?.dateTickDays ?? 7);
    this.showHeading.set(state.line?.showHeading ?? true);
  }

  protected axisNumber(key: keyof Axis, value: number) {
    this.axis.update(axis => ({...axis, [key]: value}));
  }

  protected updateTarget(change: Partial<Target>) {
    this.target.update(target => ({...target, ...change}));
  }

  protected setLegend(select: HTMLSelectElement) {
    const value = select.value as LegendPlacement;
    this.element.dispatchEvent(new CustomEvent('folio-chart-legend-edit', {detail: {id: this.state()?.id, placement: value}}));
  }

  protected apply() {
    if (this.invalidAxis() || this.invalidTarget() || this.invalidDateInterval()) return;
    this.element.dispatchEvent(new CustomEvent('folio-chart-scale-edit', {detail: {
      id: this.state()?.id,
      axis: this.fixed() ? this.axis() : undefined,
      target: this.showTarget() ? {...this.target(), label: this.target().label.trim().normalize('NFC')} : undefined,
      line: this.state()?.line ? {dateTickDays: this.calendar() ? this.dateTickDays() : undefined,
        showHeading: this.showHeading()} : undefined
    }}));
  }
}
