import {Component, computed, ElementRef, inject, signal} from '@angular/core';
import {fillType, fillTypes, shownStroke} from '../frontend-runtime/path-appearance';
import type {NumberProperty, PathAppearanceCommand as AppearanceCommand, PathAppearanceState, StopProperty} from '../frontend-runtime/path-appearance';
import {strokeCaps, strokeJoins, strokePatterns} from '../frontend-runtime/vectors';

function choices<T extends string>(options: readonly T[]) {
  return options.map(value => ({value, label: value[0].toUpperCase() + value.slice(1)}));
}

@Component({
  selector: 'folio-path-appearance',
  templateUrl: './path-appearance.html',
  host: {'(folio-path-appearance-state)': 'present($event)'}
})
export class FolioPathAppearance {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  private readonly state = signal<PathAppearanceState | null>(null);
  protected readonly vector = computed(() => {
    const state = this.state();
    return state ? {...state.vector} : null;
  });
  protected readonly stroke = computed(() => {
    const vector = this.vector();
    return vector && shownStroke(vector);
  });
  protected readonly fills = fillTypes;
  protected readonly patterns = choices(strokePatterns);
  protected readonly caps = choices(strokeCaps);
  protected readonly joins = choices(strokeJoins);
  protected readonly fillType = fillType;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<PathAppearanceState | null>).detail);
  }

  protected edit(command: AppearanceCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent('folio-path-appearance-edit', {detail: {id: state.id, command}}));
  }

  protected fill(value: string) {
    const choice = fillTypes.find(([type]) => type === value);
    if (choice) this.edit({type: 'fill-type', value: choice[0]});
  }

  protected strokeChoice(type: 'stroke-pattern' | 'stroke-cap' | 'stroke-join', value: string) {
    if (type === 'stroke-pattern') {
      const match = strokePatterns.find(pattern => pattern === value);
      if (match) this.edit({type, value: match});
    } else if (type === 'stroke-cap') {
      const match = strokeCaps.find(cap => cap === value);
      if (match) this.edit({type, value: match});
    } else {
      const match = strokeJoins.find(join => join === value);
      if (match) this.edit({type, value: match});
    }
  }

  protected percent(value: number) {
    return Number((value * 100).toFixed(2));
  }

  protected number(type: NumberProperty, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type, value: input.valueAsNumber});
    const vector = this.vector(), stroke = this.stroke();
    if (!vector || !input.isConnected) return;
    switch (type) {
      case 'fill-opacity': input.value = String(this.percent(vector.opacity ?? 1)); break;
      case 'angle': input.value = String(vector.gradient?.angle ?? 0); break;
      case 'stroke-width': input.value = String(stroke?.width ?? ''); break;
      case 'stroke-opacity': input.value = stroke ? String(this.percent(stroke.opacity)) : ''; break;
    }
  }

  protected stopNumber(type: StopProperty, index: number, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type, index, value: input.valueAsNumber});
    const stop = this.vector()?.gradient?.stops[index];
    if (stop && input.isConnected) input.value = String(this.percent(type === 'stop-offset' ? stop.offset : stop.opacity ?? 1));
  }
}
