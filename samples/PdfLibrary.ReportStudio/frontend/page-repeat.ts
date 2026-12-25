import {Component, computed, ElementRef, inject, signal} from '@angular/core';

import type {PageRepeatEdit, RecordEditor} from '../frontend-runtime/record-editor';
import type {RepeatPage as Repeat} from '../frontend-runtime/scene-model';
import {FilterOperator, needsComparison, SortDirection, SortKind, tableCondition, tableConditions} from './table-conditions';

type PageRepeatState = ReturnType<RecordEditor['repeatState']>;

@Component({
  selector: 'folio-page-repeat',
  templateUrl: './page-repeat.html',
  host: {'(folio-page-repeat-state)': 'present($event)'}
})
export class FolioPageRepeat {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PageRepeatState | null>(null);
  protected readonly table = signal('');
  protected readonly column = signal('');
  protected readonly filterColumn = signal('');
  protected readonly operator = signal<FilterOperator>('equals');
  protected readonly value = signal('');
  protected readonly sortColumn = signal('');
  protected readonly sortKind = signal<SortKind>('text');
  protected readonly direction = signal<SortDirection>('ascending');
  protected readonly operators = tableConditions;
  protected readonly needsValue = computed(() => !!this.filterColumn() && needsComparison(this.operator()));
  protected readonly canApply = computed(() => !!this.table() && !!this.column()
    && !this.state()?.issue && (!this.needsValue() || !!this.value().trim()));

  protected present(event: Event) {
    const state = (event as CustomEvent<PageRepeatState | null>).detail;
    const previous = this.state();
    this.state.set(state);
    if (state?.id === previous?.id && state?.repeat === previous?.repeat) return;
    this.table.set(state?.repeat?.tableId ?? '');
    this.column.set(state?.repeat?.keyColumn ?? '');
    this.setView(state?.repeat?.view);
  }

  protected selectTable(value: string) {
    this.table.set(value);
    this.column.set('');
    this.setView();
  }

  private setView(view?: Repeat['view']) {
    this.filterColumn.set(view?.filter?.columnId ?? '');
    this.operator.set(view?.filter?.operator ?? 'equals');
    this.value.set(view?.filter?.value ?? '');
    this.sortColumn.set(view?.sort?.columnId ?? '');
    this.sortKind.set(view?.sort?.kind ?? 'text');
    this.direction.set(view?.sort?.direction ?? 'ascending');
  }

  protected setOperator(value: string) {
    const choice = this.operators.find(operator => operator.id === value);
    if (choice) this.operator.set(choice.id);
  }

  protected setSortKind(value: string) {
    if (value === 'text' || value === 'number') this.sortKind.set(value);
  }

  protected setDirection(value: string) {
    if (value === 'ascending' || value === 'descending') this.direction.set(value);
  }

  protected apply() {
    if (!this.canApply()) return;
    const view: NonNullable<Repeat['view']> = {};
    if (this.filterColumn()) view.filter = tableCondition(this.filterColumn(), this.operator(), this.value());
    if (this.sortColumn()) view.sort = {columnId: this.sortColumn(), kind: this.sortKind(), direction: this.direction()};
    this.save({tableId: this.table(), keyColumn: this.column(), ...(view.filter || view.sort ? {view} : {})});
  }

  protected save(repeat: Repeat | null) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<PageRepeatEdit>('folio-page-repeat-edit', {detail: {id: state.id, repeat}}));
  }
}
