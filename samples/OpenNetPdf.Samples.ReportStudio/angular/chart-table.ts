import {Component, ElementRef, inject, signal} from '@angular/core';

type Row = {column: string; subtractColumn?: string; label: string; color: string; bold?: boolean};
type Print = {columnHeading?: string; categorySize?: number; labelSize?: number; valueSize?: number;
  rowLeading?: number; ruleWidth?: number; ruleColor?: string; footerGap?: number; ink?: string};
type NumberField = keyof Omit<Print, 'columnHeading' | 'ruleColor' | 'ink'>;
type Table = {heading: boolean; rows: Row[]; peak?: {column: string; suffix: string; size?: number}; print?: Print};
type Option = {id: string; label: string};
type State = {id: string; columns: Option[]; series: Option[]; table?: Table; color: string; limit: number;
  defaults: Record<NumberField, number>; defaultHeading: string; defaultRuleColor: string};

@Component({
  selector: 'folio-chart-table',
  host: {class: 'angular-layout', '(folio-chart-table-state)': 'present($event)'},
  templateUrl: './chart-table.html'
})
export class FolioChartTable {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<State | null>(null);
  protected readonly error = signal('');
  protected readonly lengths: readonly {key: NumberField; label: string; min: number; max: number}[] = [
    {key: 'categorySize', label: 'Category label size (pt)', min: 6, max: 24},
    {key: 'labelSize', label: 'Table row label size (pt)', min: 6, max: 24},
    {key: 'valueSize', label: 'Table value size (pt)', min: 6, max: 24},
    {key: 'rowLeading', label: 'Table row spacing (pt)', min: 12, max: 72},
    {key: 'ruleWidth', label: 'Table rule weight (pt)', min: 0, max: 4},
    {key: 'footerGap', label: 'Gap above closing rule (pt)', min: 0, max: 72}
  ];

  present(event: Event) {
    this.error.set('');
    this.state.set((event as CustomEvent<State | null>).detail);
  }

  protected add(state: State) {
    const column = state.columns[0];
    if (!column || (state.table?.rows.length ?? 0) >= state.limit) return;
    this.apply(state, {...state.table, heading: state.table?.heading ?? true,
      rows: [...state.table?.rows ?? [], {column: column.id, label: '', color: state.color}]});
  }

  protected remove(state: State, index: number) {
    if (!state.table) return;
    const rows = state.table.rows.filter((_, i) => i !== index);
    this.apply(state, rows.length ? {...state.table, rows} : null);
  }

  protected heading(state: State, event: Event) {
    if (state.table) this.apply(state, {...state.table, heading: (event.currentTarget as HTMLInputElement).checked});
  }

  protected peak(state: State, event: Event) {
    if (!state.table) return;
    const column = (event.currentTarget as HTMLSelectElement).value;
    const table = {...state.table};
    if (column) table.peak = {...table.peak, column, suffix: table.peak?.suffix ?? ''};
    else delete table.peak;
    this.apply(state, table);
  }

  protected peakSuffix(state: State, event: Event) {
    if (!state.table?.peak) return;
    const suffix = (event.currentTarget as HTMLInputElement).value.trim();
    this.apply(state, {...state.table, peak: {...state.table.peak, suffix}});
  }

  protected edit(state: State, index: number, field: keyof Omit<Row, 'bold'>, event: Event) {
    if (!state.table) return;
    const input = event.currentTarget as HTMLInputElement | HTMLSelectElement;
    const value = input.value;
    const rows = state.table.rows.map((row, i) => {
      if (i !== index) return row;
      const changed = {...row, [field]: value};
      if (!changed.subtractColumn || changed.subtractColumn === changed.column) delete changed.subtractColumn;
      return changed;
    });
    this.apply(state, {...state.table, rows});
  }

  protected emphasize(state: State, index: number, bold: boolean) {
    if (state.table) this.apply(state, {...state.table,
      rows: state.table.rows.map((row, i) => i === index ? {...row, bold} : row)});
  }

  protected peakSize(state: State, input: HTMLInputElement) {
    if (state.table?.peak && this.validNumber(input))
      this.apply(state, {...state.table, peak: {...state.table.peak, size: input.valueAsNumber}});
  }

  protected printLength(state: State, key: NumberField, input: HTMLInputElement) {
    if (this.validNumber(input)) this.print(state, {[key]: input.valueAsNumber});
  }

  protected print(state: State, changes: Partial<Print>) {
    if (state.table) this.apply(state, {...state.table, print: {...state.table.print, ...changes}});
  }

  private validNumber(input: HTMLInputElement) {
    if (input.validity.valid && Number.isFinite(input.valueAsNumber)) return true;
    this.error.set(input.validationMessage || 'Enter a number in points.');
    return false;
  }

  private apply(state: State, table: Table | null) {
    this.element.dispatchEvent(new CustomEvent('folio-chart-table-edit', {detail: {id: state.id, table}}));
  }
}
