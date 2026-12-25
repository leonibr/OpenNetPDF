import {Component, ElementRef, inject, signal} from '@angular/core';
import type {SpecimenCommand, SpecimenInspectorState, SpecimenMeasurement} from '../frontend-runtime/specimen-inspector';

import type {SpecimenLayerEdit} from '../frontend-runtime/sample-report-editor';

@Component({
  selector: 'folio-specimen-inspector',
  templateUrl: './specimen-inspector.html',
  host: {'(folio-specimen-inspector-state)': 'present($event)'}
})
export class FolioSpecimenInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<SpecimenInspectorState | null>(null);
  protected readonly leafShapes = ['Open bay', 'Light shade', 'Heavy shade'];

  protected present(event: Event) {
    this.state.set((event as CustomEvent<SpecimenInspectorState | null>).detail);
  }

  protected edit(command: SpecimenCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<SpecimenLayerEdit>('folio-specimen-inspector-edit', {detail: {id: state.id, command}}));
  }

  protected shape(value: string) {
    this.edit({type: 'shape', value: Number(value)});
  }

  protected measure(key: SpecimenMeasurement, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'measure', key, value: input.valueAsNumber});
    const specimen = this.state()?.specimen;
    if (specimen && input.isConnected) input.value = String(specimen[key]);
  }
}
