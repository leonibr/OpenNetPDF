import {Component, computed, ElementRef, inject, signal} from '@angular/core';
import {FolioIcon} from './icon';
import type {TableHighlightsEdit, TablePanels} from '../frontend-runtime/table-editor';
import type {HighlightRule as Highlight} from '../frontend-runtime/table-highlights';
import {FilterOperator, needsComparison, tableCondition, tableConditions} from './table-conditions';

type TableState = TablePanels['highlights'];
type HighlightDraft = {
  index: number; source: string; operator: FilterOperator; value: string;
  target: 'row' | 'cell'; columnId: string; fill: string; ink: string; useFill: boolean; useInk: boolean;
};

@Component({
  selector: 'folio-table-highlights',
  imports: [FolioIcon],
  templateUrl: './table-highlights.html',
  host: {class: 'angular-layout', '(folio-table-highlights-state)': 'present($event)',
    '(folio-table-highlights-saved)': 'closeEditor()'}
})
export class FolioTableHighlights {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<TableState | null>(null);
  protected readonly draft = signal<HighlightDraft | null>(null);
  protected readonly operators = tableConditions;
  protected readonly needsValue = computed(() => {
    const draft = this.draft();
    return draft ? needsComparison(draft.operator) : false;
  });
  protected readonly canApply = computed(() => {
    const draft = this.draft(), state = this.state();
    if (!draft || !state) return false;
    return state.columns.some(column => column.id === draft.source)
      && (draft.target === 'row' || state.columns.some(column => column.id === draft.columnId))
      && (draft.useFill || draft.useInk) && (!this.needsValue() || !!draft.value.trim());
  });

  present(event: Event) {
    const state = (event as CustomEvent<TableState | null>).detail;
    if (state?.id !== this.state()?.id) this.closeEditor();
    this.state.set(state);
  }

  closeEditor() {
    this.draft.set(null);
  }

  protected describe(rule: Highlight) {
    const label = (id?: string) => this.state()?.columns.find(column => column.id === id)?.label ?? 'Missing column';
    const operator = this.operators.find(option => option.id === rule.when.operator)?.label.toLowerCase();
    const target = rule.target === 'row' ? 'Entire row' : label(rule.columnId);
    return label(rule.when.columnId) + ' ' + operator + (rule.when.value ? ' ' + rule.when.value : '') + ' · ' + target;
  }

  protected edit(index: number) {
    const state = this.state();
    if (!state) return;
    const rule = state.rules[index];
    const available = (id?: string) => state.columns.some(column => column.id === id) ? id ?? '' : '';
    const first = state.columns[0]?.id ?? '';
    this.draft.set({index, source: rule ? available(rule.when.columnId) : first,
      operator: rule?.when.operator ?? 'equals', value: rule?.when.value ?? '', target: rule?.target ?? 'row',
      columnId: rule?.target === 'cell' ? available(rule.columnId) : first,
      fill: rule?.fill ?? '#fff2cc', ink: rule?.ink ?? '#733710',
      useFill: !rule || !!rule.fill, useInk: !!rule?.ink});
  }

  protected update(change: Partial<HighlightDraft>) {
    this.draft.update(previous => previous && {...previous, ...change});
  }

  protected chooseOperator(value: string) {
    const operator = this.operators.find(option => option.id === value);
    if (operator) this.update({operator: operator.id});
  }

  protected move(index: number, delta: number) {
    const rules = [...(this.state()?.rules ?? [])], next = index + delta;
    if (next < 0 || next >= rules.length) return;
    const [rule] = rules.splice(index, 1);
    rules.splice(next, 0, rule);
    this.save(rules);
  }

  protected remove(index: number) {
    const state = this.state();
    if (state) this.save(state.rules.filter((_, position) => index !== position));
  }

  protected apply() {
    const draft = this.draft(), state = this.state();
    if (!draft || !state || !this.canApply()) return;
    const rule: Highlight = {
      when: tableCondition(draft.source, draft.operator, draft.value),
      ...(draft.target === 'cell' ? {target: 'cell', columnId: draft.columnId} : {target: 'row'}),
      ...(draft.useFill ? {fill: draft.fill} : {}), ...(draft.useInk ? {ink: draft.ink} : {})
    };
    const rules = [...state.rules];
    rules[draft.index] = rule;
    this.save(rules);
  }

  private save(rules: Highlight[]) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<TableHighlightsEdit>('folio-table-highlights-edit', {detail: {id: state.id, rules}}));
  }
}
