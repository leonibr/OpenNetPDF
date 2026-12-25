import {Component, computed, ElementRef, inject, signal} from '@angular/core';
import type {PathGeometryEdit, PathGeometryState} from '../frontend-runtime/path-geometry';

@Component({
  selector: 'folio-path-geometry',
  templateUrl: './path-geometry.html',
  host: {class: 'angular-layout', '(folio-path-geometry-state)': 'present($event)'}
})
export class FolioPathGeometry {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PathGeometryState | null>(null);
  protected readonly pointOptions = computed(() => {
    const state = this.state();
    return state?.editing ? Array.from({length: state.pointCount}, (_, index) => index) : [];
  });
  protected readonly error = signal('');

  protected present(event: Event) {
    this.error.set('');
    this.state.set((event as CustomEvent<PathGeometryState | null>).detail);
  }

  protected send(command: PathGeometryEdit) {
    const state = this.state();
    if (state) this.host.dispatchEvent(new CustomEvent('folio-path-geometry-edit', {detail: {id: state.id, command}}));
  }

  protected choosePoint(value: string) {
    if (value !== '') this.send({type: 'select-point', index: Number(value)});
  }

  protected position(index: number, axis: 'x' | 'y', input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber))
      this.send({type: 'move-point', index, axis, value: input.valueAsNumber});
    const point = this.state()?.point;
    if (point && input.isConnected) input.value = String(point[axis]);
  }

  protected endWidth(input: HTMLInputElement) {
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      this.error.set(input.validationMessage || 'Enter an end width from 0 to 72 points.');
      return;
    }
    this.send({type: 'end', width: input.valueAsNumber});
  }
}
