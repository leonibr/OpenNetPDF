import {ChangeDetectorRef, Component, computed, ElementRef, inject, signal} from '@angular/core';

import type {LengthProperty, NumericProperty, ObjectEdit} from '../frontend-runtime/object-transform';

type Unit = 'pt' | 'in' | 'cm' | 'mm' | 'px';

function isLength(key: NumericProperty): key is LengthProperty {
  return key === 'x' || key === 'y' || key === 'width' || key === 'height';
}
type ObjectState = {
  id: string;
  name: string;
  locked: boolean;
  layer?: 'under' | 'over';
  position: {x: number; y: number};
  dimensions: {width: number | null; height: number | null} | null;
  scaleX: number;
  scaleY: number;
  rotation: number;
  scalable: boolean;
  hasBounds: boolean;
  conditionHidden: boolean;
  captionAttached: boolean;
  units: Record<Unit, number>;
};
type Pivot = {x: number; y: number};
@Component({
  selector: 'folio-object-transform',
  templateUrl: './object-transform.html',
  host: {class: 'angular-layout', '(folio-object-state)': 'present($event)'}
})
export class FolioObjectTransform {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  private readonly changeDetector = inject(ChangeDetectorRef);
  protected readonly state = signal<ObjectState | null>(null);
  protected readonly pivot = signal<Pivot | null>(null);
  protected readonly unit = signal<Unit>('pt');
  protected readonly proportional = signal(false);
  protected readonly units: {id: Unit; label: string}[] = [
    {id: 'pt', label: 'Points'}, {id: 'in', label: 'Inches'}, {id: 'cm', label: 'Centimeters'},
    {id: 'mm', label: 'Millimeters'}, {id: 'px', label: 'Pixels'}
  ];
  protected readonly pivots = [
    {label: 'Top left', x: -1, y: -1}, {label: 'Top center', x: 0, y: -1}, {label: 'Top right', x: 1, y: -1},
    {label: 'Middle left', x: -1, y: 0}, {label: 'Center', x: 0, y: 0}, {label: 'Middle right', x: 1, y: 0},
    {label: 'Bottom left', x: -1, y: 1}, {label: 'Bottom center', x: 0, y: 1}, {label: 'Bottom right', x: 1, y: 1}
  ];

  protected readonly lengths = computed(() => {
    const state = this.state(), unit = this.unit();
    if (!state) return null;
    const convert = (value?: number | null) => value == null ? null :
      this.round(value / state.units[unit], unit === 'pt' ? 2 : 4);
    return {x: convert(state.position.x), y: convert(state.position.y),
      width: convert(state.dimensions?.width), height: convert(state.dimensions?.height)};
  });

  present(event: Event) {
    const state = (event as CustomEvent<ObjectState | null>).detail;
    if (!state && !this.state()) return;
    this.state.set(state);
    // This event arrives during the canvas controller's synchronous inspector update.
    this.changeDetector.detectChanges();
  }

  protected chooseUnit(event: Event) {
    const value = (event.currentTarget as HTMLSelectElement).value;
    const unit = this.units.find(option => option.id === value);
    if (unit) this.unit.set(unit.id);
  }

  protected setPivot(pivot: Pivot | null) {
    this.pivot.set(pivot);
    this.element.dispatchEvent(new CustomEvent('folio-object-pivot', {detail: pivot}));
  }

  protected isPivot(pivot: Pivot) {
    return this.pivot()?.x === pivot.x && this.pivot()?.y === pivot.y;
  }

  protected setProportional(event: Event) {
    this.proportional.set((event.currentTarget as HTMLInputElement).checked);
  }

  protected setText(kind: 'name' | 'layer', event: Event) {
    this.apply({kind, value: (event.currentTarget as HTMLInputElement | HTMLSelectElement).value});
  }

  protected setNumber(key: NumericProperty, event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    const state = this.state();
    if (!state) return;
    const displayed = this.displayedNumber(state, key);
    const value = input.valueAsNumber;
    if (!Number.isFinite(value) || value === displayed) {
      input.value = String(displayed ?? '');
      return;
    }
    const multiplier = isLength(key) ? state.units[this.unit()] : 1;
    this.apply({kind: 'number', key, value: value * multiplier, proportional: this.proportional()});
    const updated = this.state();
    if (updated?.id === state.id && input.isConnected) input.value = String(this.displayedNumber(updated, key) ?? '');
  }

  private displayedNumber(state: ObjectState, key: NumericProperty) {
    return isLength(key) ? this.lengths()?.[key] : this.round(state[key]);
  }

  protected round(value: number, digits = 2) { return Number(value.toFixed(digits)); }

  protected apply(edit: ObjectEdit) {
    const state = this.state();
    if (!state) return;
    this.element.dispatchEvent(new CustomEvent('folio-object-edit', {detail: {id: state.id, edit}}));
  }
}
