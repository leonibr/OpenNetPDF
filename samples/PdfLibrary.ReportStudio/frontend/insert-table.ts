import {Component, ElementRef, viewChild} from '@angular/core';
import {tableLimits} from '../frontend-runtime/data-values';
import type {NewTable as TableDimensions} from '../frontend-runtime/table-editor';
import {FolioIcon} from './icon';

@Component({
  selector: 'folio-insert-table',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-insert-table-open)': 'open($event)'},
  template: `
    <dialog #dialog id="insert-table" aria-labelledby="insert-table-heading" (close)="closed()">
      <form #form id="insert-table-form" (submit)="submit($event, name, columns, rows)">
        <header>
          <h2 id="insert-table-heading">Insert table</h2>
          <button type="button" id="close-insert-table" aria-label="Close" (click)="dialog.close()"><folio-icon name="x"/></button>
        </header>
        <label class="field"><span>Table name</span><input #name id="table-name" maxlength="100" value="Results table" required autofocus></label>
        <div class="fields">
          <label class="field"><span>Columns</span><input #columns id="table-columns" type="number" min="1" [max]="limits.columns" value="3" required></label>
          <label class="field"><span>Rows</span><input #rows id="table-rows" type="number" min="0" [max]="limits.rows" value="4" required></label>
        </div>
        <footer><button type="submit" class="primary">Create table</button></footer>
      </form>
    </dialog>
  `
})
export class FolioInsertTable {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly form = viewChild.required<ElementRef<HTMLFormElement>>('form');
  private create: ((table: TableDimensions) => void) | null = null;
  protected readonly limits = tableLimits;

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.create = (event as CustomEvent<(table: TableDimensions) => void>).detail;
    this.form().nativeElement.reset();
    dialog.showModal();
  }

  protected closed() {
    if (!this.dialog().nativeElement.open) this.create = null;
  }

  protected submit(event: SubmitEvent, name: HTMLInputElement, columnField: HTMLInputElement, rowField: HTMLInputElement) {
    event.preventDefault();
    const create = this.create;
    if (!create || !this.form().nativeElement.reportValidity()) return;
    const columns = columnField.valueAsNumber, rows = rowField.valueAsNumber;
    this.dialog().nativeElement.close();
    create({name: name.value.trim() || 'Results table', columns, rows});
  }
}
