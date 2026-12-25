import {Component, computed, ElementRef, inject, signal} from '@angular/core';

import type {VisibilityEdit, RecordEditor} from '../frontend-runtime/record-editor';
import type {VisibilityOperator as Operator, VisibilityRule as Rule} from '../frontend-runtime/scene-model';

type VisibilityState = NonNullable<ReturnType<RecordEditor['visibilityState']>>;
type Source = VisibilityState['sources'][number];

@Component({
  selector: 'folio-layer-visibility',
  templateUrl: './layer-visibility.html',
  host: {class: 'angular-layout', '(folio-visibility-state)': 'present($event)'}
})
export class FolioLayerVisibility {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<VisibilityState | null>(null);
  protected readonly source = signal('');
  protected readonly operator = signal<Operator>('filled');
  protected readonly value = signal('');
  protected readonly operators: {key: Operator; label: string}[] = [
    {key: 'filled', label: 'Has a value'}, {key: 'blank', label: 'Is blank'},
    {key: 'equals', label: 'Equals'}, {key: 'differs', label: 'Does not equal'}
  ];
  protected readonly needsValue = computed(() => this.operator() === 'equals' || this.operator() === 'differs');
  protected readonly canApply = computed(() => this.state()?.sources.some(source => this.key(source) === this.source())
    && (!this.needsValue() || !!this.value().trim()));

  present(event: Event) {
    const state = (event as CustomEvent<VisibilityState | null>).detail;
    const previous = this.state();
    this.state.set(state);
    const rule = state?.rule;
    if (state?.id === previous?.id && state?.scope === previous?.scope && rule === previous?.rule) return;
    this.source.set(rule && state?.result !== 'missing' ? this.key(rule) : '');
    this.operator.set(rule?.operator ?? 'filled');
    this.value.set(rule?.value ?? '');
  }

  protected key(source: Pick<Source, 'tableId' | 'columnId' | 'record'>) {
    return (source.record ? 'record/' : '') + source.tableId + '/' + source.columnId;
  }

  protected selectOperator(value: string) {
    const option = this.operators.find(operator => operator.key === value);
    if (option) this.operator.set(option.key);
  }

  protected apply() {
    const source = this.state()?.sources.find(candidate => this.key(candidate) === this.source());
    if (!source || !this.canApply()) return;
    const {tableId, columnId, record} = source;
    this.save({tableId, columnId, ...(record ? {record} : {}), operator: this.operator(), ...(this.needsValue() ? {value: this.value().trim()} : {})});
  }

  protected save(rule: Rule | null) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<VisibilityEdit>('folio-visibility-edit', {detail: {id: state.id, scope: state.scope, rule}}));
  }
}
