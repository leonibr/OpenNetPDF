import {Component, ElementRef, inject, signal} from '@angular/core';
import type {SampleFigureCommand, SampleFigureInspectorState} from '../frontend-runtime/sample-figure-inspector';

import type {SampleFigureLayerEdit} from '../frontend-runtime/sample-report-editor';

@Component({
  selector: 'folio-sample-figure-inspector',
  templateUrl: './sample-figure-inspector.html',
  host: {'(folio-sample-figure-state)': 'present($event)'}
})
export class FolioSampleFigureInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<SampleFigureInspectorState | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<SampleFigureInspectorState | null>).detail);
  }

  protected edit(command: SampleFigureCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<SampleFigureLayerEdit>('folio-sample-figure-edit', {detail: {id: state.id, command}}));
  }

  protected cell(row: number, column: number, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'cell', row, column, value: input.valueAsNumber});
    const value = this.state()?.grid?.rows[row]?.values[column];
    if (value !== undefined && input.isConnected) input.value = String(value);
  }
}
