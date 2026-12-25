import {Component, ElementRef, inject, signal} from '@angular/core';
import {leaseOptions, leaseTermNumbers} from '../frontend-runtime/lease-inspector';
import type {LeaseInspectorCommand, LeaseInspectorState, LeaseMappingNumber, LeaseTermNumber} from '../frontend-runtime/lease-inspector';
import type {ReserveOption} from '../frontend-runtime/sample-report-model';

import type {LeaseLayerEdit} from '../frontend-runtime/sample-report-editor';

@Component({
  selector: 'folio-lease-inspector',
  templateUrl: './lease-inspector.html',
  host: {'(folio-lease-inspector-state)': 'present($event)'}
})
export class FolioLeaseInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<LeaseInspectorState | null>(null);
  protected readonly fields = leaseOptions;
  protected readonly terms = leaseTermNumbers;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<LeaseInspectorState | null>).detail);
  }

  protected edit(command: LeaseInspectorCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent<LeaseLayerEdit>('folio-lease-inspector-edit', {detail: {id: state.id, command}}));
  }

  protected trial(value: string) {
    this.edit({type: 'trial', index: Number(value)});
  }

  protected option(index: number, key: keyof ReserveOption, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'option', index, key, value: input.valueAsNumber});
    const value = this.state()?.study?.options[index]?.[key];
    if (value !== undefined && input.isConnected) input.value = String(value);
  }

  protected date(input: HTMLInputElement) {
    this.edit({type: 'start', value: input.value});
    const terms = this.state()?.terms;
    if (terms && input.isConnected) input.value = terms.starts;
  }

  protected term(key: LeaseTermNumber, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'term', key, value: input.valueAsNumber});
    const terms = this.state()?.terms;
    if (terms && input.isConnected) input.value = String(terms[key]);
  }

  protected mappingNumber(key: LeaseMappingNumber, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'mapping-number', key, value: input.valueAsNumber});
    const binding = this.state()?.mapping?.binding;
    if (binding && input.isConnected) input.value = String(binding[key]);
  }
}
