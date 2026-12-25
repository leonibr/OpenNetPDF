import {afterNextRender, Component, computed, ElementRef, inject, Injector, input, output, signal, viewChild} from '@angular/core';
import {readCsvFile} from '../frontend-runtime/csv';
import {newColumn, parseTsv, tableLimits, tableText} from '../frontend-runtime/data-values';
import {evaluateTableCalculations, type ColumnCalculation} from '../frontend-runtime/table-calculations';
import type {TableSheetRequest as Request} from '../frontend-runtime/table-editor';
import type {Table, TableColumn as Column} from '../frontend-runtime/table-model';
import {FolioIcon} from './icon';
type Cell = {row: number; column: number};
type Choice = {value: string; label: string};

const columnChoices = (columns: readonly Column[]): Choice[] =>
  columns.map(column => ({value: column.id, label: column.label || 'Untitled column'}));
const blankRow = (columns: number): string[] => Array<string>(columns).fill('');
@Component({
  selector: 'select[folioSheetChoices]',
  host: {'(change)': 'choose()'},
  template: `
    @if (!hasValue()) { <option [value]="current()" selected>Choose a source</option> }
    @for (choice of choices(); track choice.value) {
      <option [value]="choice.value" [selected]="choice.value === current()">{{ choice.label }}</option>
    }
  `
})
class FolioSheetChoices {
  private readonly control = inject<ElementRef<HTMLSelectElement>>(ElementRef);
  readonly chosen = output<string>();
  readonly choices = input.required<readonly Choice[]>();
  readonly current = input.required<string>();
  protected readonly hasValue = computed(() => this.choices().some(choice => choice.value === this.current()));

  protected choose() {
    this.chosen.emit(this.control.nativeElement.value);
  }
}

@Component({
  selector: 'folio-table-sheet',
  imports: [FolioIcon, FolioSheetChoices],
  templateUrl: './table-sheet.html',
  host: {class: 'angular-layout', '(folio-table-sheet-open)': 'open($event)'}
})
export class FolioTableSheet {
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly sheet = viewChild.required<ElementRef<HTMLDivElement>>('sheet');
  private readonly request = signal<Request | null>(null);
  private csvRead = 0;
  protected readonly draft = signal<Table | null>(null);
  protected readonly cursor = signal<Cell>({row: -1, column: 0});
  protected readonly message = signal('');
  protected readonly limits = tableLimits;
  protected readonly selectedColumn = computed(() => this.draft()?.columns[this.cursor().column]);
  protected readonly calculation = computed(() => this.draft()?.columns[this.cursor().column]?.calculation);
  protected readonly available = computed(() => {
    const index = this.cursor().column;
    return columnChoices(this.draft()?.columns.filter((_, column) => index !== column) ?? []);
  });
  protected readonly otherTables = computed(() => {
    const request = this.request();
    if (!request) return [];
    return Object.entries(request.sources).filter(([id]) => id !== request.id)
      .map(([value, source]) => ({value, label: source.name}));
  });
  protected readonly lookupColumns = computed(() => {
    const calculation = this.calculation();
    return calculation?.kind === 'lookup'
      ? columnChoices(this.request()?.sources[calculation.tableId]?.columns ?? []) : [];
  });
  protected readonly preview = computed(() => {
    const request = this.request(), draft = this.draft();
    if (request && draft) return evaluateTableCalculations({...request.sources, [request.id]: draft}).get(request.id);
    return undefined;
  });

  protected open(event: Event) {
    const request = (event as CustomEvent<Request>).detail;
    const source = request.sources[request.id];
    if (!source) return;
    this.request.set(request);
    this.draft.set(structuredClone(source));
    this.cursor.set({row: -1, column: 0});
    this.message.set('Paste cells from a spreadsheet.');
    const dialog = this.dialog().nativeElement;
    dialog.returnValue = '';
    if (!dialog.open) dialog.showModal();
    this.focusAfterRender();
  }

  protected clear() {
    if (this.dialog().nativeElement.open) return;
    const request = this.request(), draft = this.draft();
    this.request.set(null);
    this.draft.set(null);
    if (request && draft && this.dialog().nativeElement.returnValue === 'apply') request.apply(draft);
  }

  protected submit(event: SubmitEvent) {
    if (!(event.submitter instanceof HTMLButtonElement) || event.submitter.value !== 'apply') return;
    const fields = this.sheet().nativeElement.querySelectorAll<HTMLInputElement>('input');
    const issue = this.request()?.issue() ?? ([...fields].every(field => tableText(field.value.normalize('NFC')))
      ? undefined : 'Replace unsupported characters before applying.');
    if (!issue) return;
    event.preventDefault();
    this.message.set(issue);
  }

  protected select(row: number, column: number) {
    this.cursor.set({row, column});
  }

  protected edit(row: number, column: number, raw: string) {
    const draft = this.draft(), value = raw.normalize('NFC');
    if (!draft) return;
    if (!tableText(value)) {
      this.message.set('Cells accept the report’s publication character set.');
      return;
    }
    this.writeCell(draft, row, column, value);
    this.refresh(draft);
    this.message.set('Press Enter or Shift+Enter to move between rows.');
  }

  protected navigate(event: KeyboardEvent, row: number, column: number) {
    const draft = this.draft();
    if (event.key !== 'Enter' || !draft) return;
    event.preventDefault();
    this.select(Math.max(-1, Math.min(draft.rows.length - 1, row + (event.shiftKey ? -1 : 1))), column);
    this.focusCell();
  }

  protected paste(event: ClipboardEvent, start: number, first: number) {
    const draft = this.draft(), value = event.clipboardData?.getData('text/plain');
    if (!draft || !value || (!value.includes('\t') && !value.includes('\n') && !value.includes('\r'))) return;
    event.preventDefault();
    const data = parseTsv(value.normalize('NFC'));
    const columns = first + Math.max(...data.map(row => row.length));
    const rows = start + data.length;
    if (columns > tableLimits.columns || rows > tableLimits.rows || data.some(row => row.some(value => !tableText(value)))) {
      this.message.set('Paste supports up to 12 columns, 300 rows, and 300 characters per cell.');
      return;
    }
    while (draft.columns.length < columns) this.insertColumn(draft, draft.columns.length);
    while (draft.rows.length < rows) draft.rows.push(blankRow(draft.columns.length));
    data.forEach((row, r) => row.forEach((value, c) => this.writeCell(draft, start + r, first + c, value)));
    this.select(start, first);
    this.refresh(draft);
    this.focusAfterRender();
    this.message.set('Spreadsheet cells pasted.');
  }

  protected changeShape(action: 'row-add' | 'row-remove' | 'column-add' | 'column-remove') {
    const draft = this.draft();
    if (!draft) return;
    let {row, column} = this.cursor();
    switch (action) {
      case 'row-add': draft.rows.splice(++row, 0, blankRow(draft.columns.length)); break;
      case 'row-remove':
        draft.rows.splice(row, 1);
        row = Math.min(row, draft.rows.length - 1);
        break;
      case 'column-add': this.insertColumn(draft, ++column); break;
      case 'column-remove':
        draft.columns.splice(column, 1);
        for (const values of draft.rows) values.splice(column, 1);
        column = Math.min(column, draft.columns.length - 1);
        break;
    }
    this.select(row, column);
    this.refresh(draft);
    this.focusAfterRender();
  }

  protected setWeight(control: HTMLInputElement) {
    const column = this.selectedColumn();
    if (!column) return;
    const value = control.valueAsNumber;
    if (value >= .1 && value <= 100) column.weight = value;
    else control.value = String(column.weight);
  }

  protected setAlignment(value: string) {
    const column = this.selectedColumn();
    if (column && (value === 'left' || value === 'center' || value === 'right')) column.align = value;
  }

  protected setCalculation(kind: string) {
    const draft = this.draft(), column = this.selectedColumn();
    if (!draft || !column) return;
    const [first, second = first] = this.available();
    const source = this.otherTables()[0];
    if (!kind) {
      const previous = this.preview();
      const index = this.cursor().column;
      if (previous) draft.rows.forEach((row, position) => {row[index] = previous.rows[position][index];});
      delete column.calculation;
    } else if (first && kind === 'ratio') {
      column.calculation = {kind, numerator: first.value, denominator: second.value, precision: 0, factor: 1};
    } else if (first && source && kind === 'median') {
      column.calculation = {kind, tableId: source.value, labelColumn: first.value, precision: 1};
    } else if (first && source && kind === 'lookup') {
      const [keyColumn, valueColumn = keyColumn] = this.request()?.sources[source.value].columns ?? [];
      if (!keyColumn) return;
      column.calculation = {kind, tableId: source.value, labelColumn: first.value, keyColumn: keyColumn.id, valueColumn: valueColumn.id};
    }
    this.refresh(draft);
  }

  protected setCalculationSource(value: string) {
    const request = this.request(), column = this.selectedColumn();
    const calculation = column?.calculation, source = request?.sources[value];
    if (!column || !source || !calculation || calculation.kind === 'ratio') return;
    if (calculation.kind === 'median') this.updateCalculation({...calculation, tableId: value});
    else {
      const [key, column = key] = source.columns;
      this.updateCalculation({...calculation, tableId: value, keyColumn: key.id, valueColumn: column.id});
    }
  }

  protected updateCalculation(calculation: ColumnCalculation) {
    const draft = this.draft(), column = this.selectedColumn();
    if (!draft || !column) return;
    column.calculation = calculation;
    this.refresh(draft);
  }

  protected updateNumber(control: HTMLInputElement, property: 'factor' | 'precision') {
    const calculation = this.calculation();
    if (!calculation || calculation.kind === 'lookup') return;
    if (property === 'factor' && calculation.kind !== 'ratio') return;
    if (!control.checkValidity()) {
      control.value = String(property === 'precision' ? calculation.precision : calculation.kind === 'ratio' ? calculation.factor : '');
      return;
    }
    this.updateCalculation({...calculation, [property]: control.valueAsNumber});
  }

  protected async importCsv(control: HTMLInputElement) {
    const file = control.files?.[0], request = this.request();
    control.value = '';
    if (!file || !request) return;
    const read = ++this.csvRead;
    const current = () => this.request() === request && this.dialog().nativeElement.open && read === this.csvRead;
    try {
      const [headers, ...rows] = await readCsvFile(file);
      if (!current()) return;
      const draft = this.draft();
      if (!draft) return;
      const previous = new Map<string, Column | null>();
      for (const column of draft.columns) previous.set(column.label, previous.has(column.label) ? null : column);
      const columns = headers.map((header, index) => {
        const retained = previous.get(header);
        previous.delete(header);
        return retained ?? newColumn(index, header);
      });
      const retained = [...previous.values()].filter((column): column is Column => Boolean(column?.calculation));
      if (columns.length + retained.length > tableLimits.columns)
        throw Error('The CSV and retained calculated columns exceed the 12 column limit.');
      this.draft.set({...draft, columns: [...columns, ...retained], rows: rows.map(row => [...row, ...blankRow(retained.length)])});
      this.select(-1, 0);
      this.focusAfterRender();
      this.message.set(rows.length + ' CSV rows loaded. Apply to update the report.');
    } catch (error) {
      if (current()) this.message.set(error instanceof Error ? error.message : 'The CSV could not be loaded.');
    }
  }

  private refresh(draft: Table) {
    this.draft.set({...draft});
  }

  private writeCell(draft: Table, row: number, column: number, value: string) {
    if (row < 0) draft.columns[column].label = value;
    else if (!draft.columns[column].calculation) draft.rows[row][column] = value;
  }

  private insertColumn(draft: Table, at: number) {
    draft.columns.splice(at, 0, newColumn(at));
    for (const row of draft.rows) row.splice(at, 0, '');
  }

  private focusAfterRender() {
    const request = this.request();
    afterNextRender(() => {
      if (this.request() === request && this.dialog().nativeElement.open) this.focusCell();
    }, {injector: this.injector});
  }

  private focusCell() {
    const {row, column} = this.cursor();
    this.sheet().nativeElement.querySelector<HTMLInputElement>(`input[data-row="${row}"][data-column="${column}"]`)?.focus();
  }
}
