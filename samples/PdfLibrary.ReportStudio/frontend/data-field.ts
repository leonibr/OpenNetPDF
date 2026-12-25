import {Component, computed, ElementRef, signal, viewChild} from '@angular/core';
import type {DataFieldConnection as Connection} from '../frontend-runtime/paragraph-commands';
import {FolioIcon} from './icon';
import {defaultFormat, FolioFieldFormatControls, Format, formatConfig, formatOptionsIssue, FormatOptions} from './field-format-controls';

type RowKind = 'cell' | 'difference' | 'gap' | 'row-difference' | 'comparison';
type Kind = RowKind | 'sum' | 'extreme' | 'record';
type Rank = {byColumn: string; direction: 'maximum' | 'minimum'};
type SecondRank = Rank & {otherwiseText: string};
type Extreme = Rank & {tieText?: string; also?: SecondRank};
type Comparison = {against: 'row' | 'minimum'; less: string; equal: string; greater: string};
type Outcome = 'less' | 'equal' | 'greater';
type Base = {
  tableId: string;
  valueColumn: string;
  format?: Format;
};
type Row = {
  labelColumn: string;
  rowLabel: string;
  otherRow?: string;
  subtractColumn?: string;
  comparison?: Comparison;
};
type Sum = {subtractColumn?: string; firstRow?: number; rowLimit?: number; factor?: number; floorAtZero?: boolean};
type Binding = Base & ((Row & {kind: RowKind}) | (Sum & {kind: 'sum'}) | {kind: 'extreme'; extreme: Extreme} | {kind: 'record'});
type Selection = Partial<Base & Row & Sum & {kind: Kind; extreme: Extreme}>;
type Table = {name: string; columns: {id: string; label: string}[]; rows: string[][]};
type Engine = {
  dataFieldRows: (table: Table | undefined, labelColumn: string) => string[];
  readDataField: (field: Binding, table: Table | undefined, previewRow?: number) => {text?: string; issue?: string};
  fieldLocales: string[];
  fieldCurrencies: string[];
  tableLimits: {rows: number};
  comparisonTextLimit: number;
};
type Choice = {value: string; label: string};

@Component({
  selector: 'folio-data-field',
  imports: [FolioIcon, FolioFieldFormatControls],
  templateUrl: './data-field.html',
  host: {class: 'angular-layout', '(folio-data-field-open)': 'open($event)'}
})
export class FolioDataField {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  protected readonly connection = signal<Connection | null>(null);
  protected readonly engine = signal<Engine | null>(null);
  protected readonly choices = signal<Selection>({});
  protected readonly format = signal<FormatOptions>(defaultFormat);
  private readonly error = signal('');
  protected readonly comparison = computed<Comparison>(() => this.choices().comparison ??
    {against: 'row', less: '', equal: '', greater: ''});

  protected readonly tables = computed(() => Object.entries(this.connection()?.tables ?? {})
    .map(([value, table]) => ({value, label: table.name})));
  protected readonly tableId = computed(() => this.choices().tableId ?? this.tables()[0]?.value ?? '');
  private readonly table = computed(() => this.connection()?.tables[this.tableId()]);
  protected readonly columns = computed(() => (this.table()?.columns ?? [])
    .map(({id: value, label}, index) => ({value, label: label || 'Column ' + (index + 1)})));
  protected readonly extreme = computed<Extreme>(() => this.choices().extreme ??
    {byColumn: this.columns()[1]?.value ?? this.columns()[0]?.value ?? '', direction: 'maximum'});
  private readonly labelColumn = computed(() => this.choices().labelColumn ?? this.columns()[0]?.value ?? '');
  protected readonly rows = computed(() => (this.engine()?.dataFieldRows(this.table(), this.labelColumn()) ?? [])
    .map(value => ({value, label: value})));

  protected readonly binding = computed<Binding>(() => {
    const choices = this.choices();
    const kind = choices.kind ?? 'cell';
    const base = {tableId: this.tableId(),
      valueColumn: choices.valueColumn ?? this.columns()[1]?.value ?? this.columns()[0]?.value ?? '',
      format: kind === 'comparison' ? undefined : formatConfig(this.format())};
    if (kind === 'record') return {...base, kind};
    if (kind === 'sum') return {...base, kind, subtractColumn: choices.subtractColumn,
      firstRow: choices.firstRow, rowLimit: choices.rowLimit, factor: choices.factor, floorAtZero: choices.floorAtZero};
    if (kind === 'extreme') return {...base, kind, extreme: this.extreme()};
    const rowLabel = choices.rowLabel ?? this.rows()[0]?.value ?? '';
    const row = {...base, labelColumn: this.labelColumn(), rowLabel, kind};
    if (kind === 'row-difference') return {...row, subtractColumn: choices.subtractColumn};
    if (kind === 'cell') return row;
    if (kind === 'comparison') {
      const comparison = this.comparison();
      return {...row, comparison, otherRow: comparison.against === 'row'
        ? choices.otherRow ?? this.rows().find(row => row.value !== rowLabel)?.value : undefined};
    }
    return {...row, otherRow: choices.otherRow ?? this.rows().find(row => row.value !== rowLabel)?.value};
  });

  protected readonly preview = computed(() => {
    if (this.error()) return {issue: this.error()};
    const selected = this.binding(), engine = this.engine();
    if (!engine) return {issue: 'Loading source values…'};
    if (selected.kind === 'record' && selected.tableId !== this.connection()?.repeatTable)
      return {issue: 'Use the current record on a repeating page’s dataset.'};
    const issue = formatOptionsIssue(selected.format);
    if (issue) return {issue};
    return engine.readDataField(selected, this.table(), this.connection()?.previewRow);
  });

  async open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const connection = (event as CustomEvent<Connection>).detail;
    const field = connection.field;
    const {format, ...choices} = field ?? {};
    this.connection.set(connection);
    this.choices.set(choices);
    this.format.set({...defaultFormat, ...format});
    this.error.set('');
    dialog.showModal();
    try {
      const path = '/data-text.js';
      if (!this.engine()) this.engine.set(await import(path) as Engine);
    } catch (error) { this.fail(error); }
  }

  protected options(list: Choice[], selected: string | undefined): Choice[] {
    return selected && !list.some(choice => choice.value === selected)
      ? [{value: selected, label: 'Unavailable'}, ...list] : list;
  }

  protected choose(key: 'tableId' | 'labelColumn' | 'valueColumn' | 'rowLabel' | 'otherRow' | 'kind' | 'subtractColumn', event: Event) {
    const value = (event.currentTarget as HTMLSelectElement).value;
    this.choices.update(choices => {
      switch (key) {
        case 'tableId': return {kind: choices.kind, tableId: value, firstRow: choices.firstRow,
          rowLimit: choices.rowLimit, floorAtZero: choices.floorAtZero, factor: choices.factor,
          comparison: choices.comparison};
        case 'labelColumn': return {...choices, labelColumn: value, rowLabel: undefined, otherRow: undefined};
        case 'rowLabel': return {...choices, rowLabel: value, otherRow: undefined};
        case 'kind': return {...choices, kind: value as Kind};
        case 'subtractColumn': return {...choices, subtractColumn: value || undefined};
        default: return {...choices, [key]: value};
      }
    });
    if (key === 'kind' && value !== 'cell' && value !== 'extreme' && value !== 'record' && this.format().kind === 'date')
      this.format.update(format => ({...format, kind: 'raw'}));
    this.error.set('');
  }

  protected changeNumber(key: 'firstRow' | 'rowLimit' | 'factor', input: HTMLInputElement) {
    this.choices.update(choices => ({...choices, [key]: input.value === '' && !input.validity.badInput
      ? undefined : input.valueAsNumber}));
    this.error.set('');
  }

  protected changeReference(value: string) {
    if (value !== 'row' && value !== 'minimum') return;
    this.choices.update(choices => ({...choices, comparison: {...this.comparison(), against: value}}));
    this.error.set('');
  }

  protected changePhrase(outcome: Outcome, value: string) {
    this.choices.update(choices => ({...choices, comparison: {...this.comparison(), [outcome]: value.normalize('NFC')}}));
    this.error.set('');
  }

  protected changeExtreme(edit: Partial<Extreme>) {
    this.choices.update(choices => ({...choices, extreme: {...this.extreme(), ...edit}}));
    this.error.set('');
  }

  protected changeDirection(direction: string) {
    if (direction === 'maximum' || direction === 'minimum') this.changeExtreme({direction});
  }

  protected toggleSecondRank(enabled: boolean) {
    const byColumn = this.columns().find(column => column.value !== this.extreme().byColumn)?.value ?? '';
    this.changeExtreme({also: enabled ? {byColumn, direction: 'minimum', otherwiseText: ''} : undefined});
  }

  protected changeSecondRank(edit: Partial<SecondRank>) {
    const also = this.extreme().also;
    if (also) this.changeExtreme({also: {...also, ...edit}});
  }

  protected changeSecondDirection(direction: string) {
    if (direction === 'maximum' || direction === 'minimum') this.changeSecondRank({direction});
  }

  protected changeFloor(checked: boolean) {
    this.choices.update(choices => ({...choices, floorAtZero: checked}));
    this.error.set('');
  }

  protected changeFormat(edit: Partial<FormatOptions>) {
    this.format.update(format => ({...format, ...edit}));
    this.error.set('');
  }

  protected close() { this.dialog().nativeElement.close(); }

  protected apply(event: Event) {
    event.preventDefault();
    if (!this.engine() || this.preview().issue) return;
    try {
      this.connection()?.apply(this.binding());
      this.close();
    } catch (error) { this.fail(error); }
  }

  private fail(error: unknown) { this.error.set(error instanceof Error ? error.message : String(error)); }
}
