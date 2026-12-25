import {Component, computed, ElementRef, inject, signal} from '@angular/core';
import {validFieldFormat} from '../frontend-runtime/field-format';
import type {TableColumnFormatEdit, TablePanels} from '../frontend-runtime/table-editor';
import {defaultFormat, FolioFieldFormatControls, formatConfig, formatOptionsIssue, FormatOptions} from './field-format-controls';

type ColumnFormatState = TablePanels['columns'];

@Component({
  selector: 'folio-table-column-format',
  imports: [FolioFieldFormatControls],
  templateUrl: './table-column-format.html',
  host: {class: 'angular-layout', '(folio-table-column-format-state)': 'present($event)'}
})
export class FolioTableColumnFormat {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ColumnFormatState | null>(null);
  protected readonly columnId = signal('');
  protected readonly format = signal<FormatOptions>(defaultFormat);
  protected readonly column = computed(() => this.state()?.columns.find(column => column.id === this.columnId()));
  protected readonly configured = computed(() => this.state()?.columns.some(column => !!column.format) ?? false);
  protected readonly settingsIssue = computed(() => formatOptionsIssue(formatConfig(this.format())));
  protected readonly preview = computed(() => {
    const state = this.state(), column = this.column();
    if (!state || !column) return null;
    const issue = this.settingsIssue();
    if (issue) return {issue};
    if (column.sample === undefined) return {text: 'No printed value to preview.'};
    const format = formatConfig(this.format());
    return validFieldFormat(format) ? state.preview(column.sample, format) : {issue: 'Choose a supported field format.'};
  });

  present(event: Event) {
    const state = (event as CustomEvent<ColumnFormatState | null>).detail;
    const previous = this.state();
    const column = state?.id === previous?.id ? this.columnId() : '';
    const next = state?.columns.find(option => option.id === column) ?? state?.columns.find(option => !!option.format) ?? state?.columns[0];
    const changed = state?.id !== previous?.id || next?.id !== column
      || next?.format !== previous?.columns.find(option => option.id === column)?.format;
    this.state.set(state);
    if (changed) this.choose(next?.id ?? '');
  }

  protected choose(id: string) {
    this.columnId.set(id);
    this.format.set({...defaultFormat, ...this.column()?.format});
  }

  protected changeFormat(edit: Partial<FormatOptions>) {
    this.format.update(format => ({...format, ...edit}));
  }

  protected apply() {
    const state = this.state(), column = this.column();
    if (!state || !column || this.settingsIssue()) return;
    const format = formatConfig(this.format());
    if (!validFieldFormat(format)) return;
    this.element.dispatchEvent(new CustomEvent<TableColumnFormatEdit>('folio-table-column-format-edit', {
      detail: {id: state.id, column: column.id, format}
    }));
  }
}
