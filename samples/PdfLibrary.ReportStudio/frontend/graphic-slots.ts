import {Component, ElementRef, inject, signal} from '@angular/core';

import type {GraphicSlotEdit as Edit, GraphicSlotsState as Slots} from '../frontend-runtime/graphic-authoring';
type Slot = Slots['slots'][number];

@Component({
  selector: 'folio-graphic-slots',
  templateUrl: './graphic-slots.html',
  host: {class: 'angular-layout', '(folio-graphic-slots-state)': 'present($event)'}
})
export class FolioGraphicSlots {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<Slots | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<Slots | null>).detail);
  }

  protected expose(input: HTMLInputElement) {
    this.send({exposed: input.checked});
    input.checked = this.state()?.exposed ?? false;
  }

  protected write(slot: Slot, control: HTMLInputElement | HTMLTextAreaElement) {
    this.send({slotId: slot.id, value: control.value});
    const updated = this.state()?.slots.find(candidate => candidate.id === slot.id);
    if (updated) control.value = updated.value ?? updated.shared;
  }

  protected reset(slotId: string) {
    this.send({slotId, value: null});
  }

  protected writePattern(slot: Slot, control: HTMLInputElement | HTMLTextAreaElement) {
    this.send({slotId: slot.id, pattern: control.value});
    const updated = this.state()?.slots.find(candidate => candidate.id === slot.id);
    if (updated) control.value = updated.pattern ?? updated.value ?? updated.shared;
  }

  protected link(slotId: string) {
    this.send({slotId, field: {}});
  }

  protected addField(slotId: string, pattern: HTMLInputElement | HTMLTextAreaElement) {
    const end = pattern.selectionEnd ?? pattern.value.length;
    this.send({slotId, field: {selection: {start: pattern.selectionStart ?? end, end}}});
  }

  protected editField(slotId: string, id: number) {
    this.send({slotId, field: {id}});
  }

  private send(payload: Edit) {
    this.element.dispatchEvent(new CustomEvent('folio-graphic-slots-edit', {
      detail: {entryId: this.state()?.entryId, ...payload}
    }));
  }
}
