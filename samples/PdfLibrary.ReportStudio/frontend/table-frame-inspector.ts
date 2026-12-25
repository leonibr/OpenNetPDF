import {Component, ElementRef, inject, signal} from '@angular/core';
import {tableFrameFields} from '../frontend-runtime/table-frame-inspector';
import type {TableFrameCommand} from '../frontend-runtime/table-editor';
import type {TableFrameInspectorState, TableFrameNumber, TableInspectorCommand} from '../frontend-runtime/table-frame-inspector';

@Component({
  selector: 'folio-table-frame-inspector',
  templateUrl: './table-frame-inspector.html',
  host: {'(folio-table-frame-state)': 'present($event)'}
})
export class FolioTableFrameInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<TableFrameInspectorState | null>(null);
  protected readonly fields = tableFrameFields;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<TableFrameInspectorState | null>).detail);
  }

  protected edit(command: TableInspectorCommand) {
    const table = this.state();
    if (table) this.element.dispatchEvent(new CustomEvent<TableFrameCommand>('folio-table-frame-edit', {detail: {id: table.id, command}}));
  }

  protected number(key: TableFrameNumber, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'number', key, value: input.valueAsNumber});
    const table = this.state();
    if (table && input.isConnected) input.value = String(table.values[key]);
  }
}
