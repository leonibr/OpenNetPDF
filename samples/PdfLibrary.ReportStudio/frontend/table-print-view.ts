import {Component, computed, ElementRef, inject, signal} from '@angular/core';

import type {TablePanels, TablePrintEdit} from '../frontend-runtime/table-editor';
import type {TablePrintView as PrintView} from '../frontend-runtime/table-print-view';
import {FilterOperator, needsComparison, SortDirection, SortKind, tableCondition, tableConditions} from './table-conditions';

type TableState = TablePanels['print'];

@Component({
  selector: 'folio-table-print-view',
  templateUrl: './table-print-view.html',
  host: {class: 'angular-layout', '(folio-table-print-state)': 'present($event)'}
})
export class FolioTablePrintView {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<TableState | null>(null);
  protected readonly filterColumn = signal('');
  protected readonly operator = signal<FilterOperator>('equals');
  protected readonly value = signal('');
  protected readonly sortColumn = signal('');
  protected readonly kind = signal<SortKind>('text');
  protected readonly direction = signal<SortDirection>('ascending');
  protected readonly groupColumn = signal('');
  protected readonly hideGroupColumn = signal(false);
  protected readonly subtotalColumns = signal<string[]>([]);
  protected readonly subtotalOptions = computed(() => this.state()?.columns.filter(column =>
    column.id !== this.groupColumn() && column.format?.kind !== 'date') ?? []);
  protected readonly operators = tableConditions;
  protected readonly needsValue = computed(() => !!this.filterColumn() && needsComparison(this.operator()));
  protected readonly canApply = computed(() => !!(this.filterColumn() || this.sortColumn() || this.groupColumn())
    && (!this.needsValue() || !!this.value().trim()));

  present(event: Event) {
    const state = (event as CustomEvent<TableState | null>).detail;
    const previous = this.state();
    this.state.set(state);
    if (state?.id === previous?.id && state?.view === previous?.view) return;
    const filter = state?.view?.filter, sort = state?.view?.sort, group = state?.view?.group;
    this.filterColumn.set(filter && state?.columns.some(column => column.id === filter.columnId) ? filter.columnId : '');
    this.operator.set(filter?.operator ?? 'equals');
    this.value.set(filter?.value ?? '');
    this.sortColumn.set(sort && state?.columns.some(column => column.id === sort.columnId) ? sort.columnId : '');
    this.kind.set(sort?.kind ?? 'text');
    this.direction.set(sort?.direction ?? 'ascending');
    this.groupColumn.set(group && state?.columns.some(column => column.id === group.columnId) ? group.columnId : '');
    this.hideGroupColumn.set(group?.hideColumn ?? false);
    this.subtotalColumns.set(group?.subtotals ?? []);
  }

  protected toggleSubtotal(id: string, checked: boolean) {
    this.subtotalColumns.update(columns => checked ? [...columns, id] : columns.filter(column => column !== id));
  }

  protected chooseOperator(value: string) {
    const option = this.operators.find(operator => operator.id === value);
    if (option) this.operator.set(option.id);
  }

  protected apply() {
    if (!this.canApply()) return;
    const view: PrintView = {};
    if (this.filterColumn()) view.filter = tableCondition(this.filterColumn(), this.operator(), this.value());
    if (this.sortColumn()) view.sort = {columnId: this.sortColumn(), kind: this.kind(), direction: this.direction()};
    if (this.groupColumn()) {
      const subtotals = this.subtotalOptions().filter(column => this.subtotalColumns().includes(column.id)).map(column => column.id);
      view.group = {columnId: this.groupColumn(),
        ...(this.hideGroupColumn() && (this.state()?.columns.length ?? 0) > 1 ? {hideColumn: true} : {}),
        ...(subtotals.length ? {subtotals} : {})};
    }
    this.save(view);
  }

  protected save(view: PrintView | null) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<TablePrintEdit>('folio-table-print-edit', {detail: {id: state.id, view}}));
  }
}
