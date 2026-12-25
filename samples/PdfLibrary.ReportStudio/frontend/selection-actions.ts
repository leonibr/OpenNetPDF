import {NgTemplateOutlet} from '@angular/common';
import {Component, ElementRef, inject, signal} from '@angular/core';
import {layerMoves} from '../frontend-runtime/object-arrangement';
import type {SelectionActions, SelectionCommand} from '../frontend-runtime/object-arrangement';

@Component({
  selector: 'folio-selection-actions',
  templateUrl: './selection-actions.html',
  imports: [NgTemplateOutlet],
  host: {'(folio-selection-actions-state)': 'present($event)'}
})
export class FolioSelectionActions {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<SelectionActions | null>(null);
  protected readonly moves = layerMoves;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<SelectionActions | null>).detail);
  }

  protected run(command: SelectionCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent('folio-selection-command', {detail: {ids: state.ids, command}}));
  }

  protected applyStyle(select: HTMLSelectElement) {
    if (select.value) this.run({type: 'style', id: select.value});
    if (select.isConnected) select.value = '';
  }
}
