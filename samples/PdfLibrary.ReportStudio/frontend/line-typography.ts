import {Component, ElementRef, inject, signal} from '@angular/core';
import {pageFieldAlignments} from '../frontend-runtime/line-typography';
import type {LineTypographyCommand, LineTypographyState} from '../frontend-runtime/line-typography';
import {pageFieldKinds} from '../frontend-runtime/masters';

@Component({
  selector: 'folio-line-typography',
  templateUrl: './line-typography.html',
  host: {'(folio-line-typography-state)': 'present($event)'}
})
export class FolioLineTypography {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<LineTypographyState | null>(null);
  protected readonly kinds = pageFieldKinds;
  protected readonly alignments = pageFieldAlignments;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<LineTypographyState | null>).detail);
  }

  protected edit(command: LineTypographyCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent('folio-line-typography-edit', {detail: {id: state.id, command}}));
  }

  protected fieldKind(value: string) {
    const kind = this.kinds.find(([key]) => key === value);
    if (kind) this.edit({type: 'field', value: kind[0]});
  }

  protected alignment(value: string) {
    const alignment = this.alignments.find(([key]) => key === value);
    if (alignment) this.edit({type: 'alignment', value: alignment[0]});
  }

  protected font(select: HTMLSelectElement) {
    this.edit({type: 'font', value: Number(select.value)});
    const state = this.state();
    if (state && select.isConnected) select.value = String(state.font);
  }

  protected size(input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'size', value: input.valueAsNumber});
    const state = this.state();
    if (state && input.isConnected) input.value = String(state.size);
  }
}
