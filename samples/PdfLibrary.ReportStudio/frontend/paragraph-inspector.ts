import {afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import {paragraphNumbers} from '../frontend-runtime/paragraph-inspector';
import type {ParagraphCommand, ParagraphInspectorState, ParagraphNumber} from '../frontend-runtime/paragraph-inspector';
import {paragraphAlignments} from '../frontend-runtime/paragraph-styles';

@Component({
  selector: 'folio-paragraph-inspector',
  templateUrl: './paragraph-inspector.html',
  host: {
    '(folio-paragraph-inspector-state)': 'present($event)',
    '(folio-paragraph-inspector-focus)': 'focusSource($event)'
  }
})
export class FolioParagraphInspector {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  private readonly injector = inject(Injector);
  private readonly source = viewChild<ElementRef<HTMLTextAreaElement>>('source');
  private sourceTouched = false;
  protected readonly state = signal<ParagraphInspectorState | null>(null);
  protected readonly alignments = paragraphAlignments;
  protected readonly numbers = paragraphNumbers;
  protected readonly columns = [1, 2, 3, 4];

  protected present(event: Event) {
    const next = (event as CustomEvent<ParagraphInspectorState | null>).detail;
    if (next?.id !== this.state()?.id) this.sourceTouched = false;
    this.state.set(next);
  }

  protected focusSource(event: Event) {
    const id = (event as CustomEvent<string>).detail;
    afterNextRender(() => {
      if (this.state()?.id !== id) return;
      const source = this.source()?.nativeElement;
      source?.focus({preventScroll: true});
      source?.select();
    }, {injector: this.injector});
  }

  protected edit(command: ParagraphCommand) {
    const state = this.state();
    if (state) this.element.dispatchEvent(new CustomEvent('folio-paragraph-inspector-edit', {detail: {id: state.id, command}}));
  }

  protected touchSource() {
    this.sourceTouched = true;
  }

  protected insertField(source: HTMLTextAreaElement) {
    const end = this.state()?.source.length ?? 0;
    const selection = this.sourceTouched ? {start: source.selectionStart, end: source.selectionEnd} : {start: end, end};
    this.edit({type: 'insert-field', selection});
  }

  protected selectNumber(type: 'font' | 'columns', value: string) {
    this.edit({type, value: Number(value)});
  }

  protected number(key: ParagraphNumber, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'number', key, value: input.valueAsNumber});
    const block = this.state()?.block;
    if (block && input.isConnected)
      input.value = String(key === 'gutter' ? block.columns?.gutter ?? '' : block[key] ?? (key === 'spaceAfter' ? 0 : ''));
  }
}
