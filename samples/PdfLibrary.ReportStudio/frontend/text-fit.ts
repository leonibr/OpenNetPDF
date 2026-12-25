import {Component, ElementRef, inject, signal} from '@angular/core';
import type {ParagraphMeasure as TextMeasure, ParagraphToggle} from '../frontend-runtime/paragraph-commands';

type Frame = {id: string; size: number; minimum?: number; rendered: number; overflow: number};
type TextLayout = {omittedText?: string; canGrow?: string | null; frame: Frame | null; flow: {id: string; keepParagraphLines: boolean} | null;
  typography: {id: string; fixedLeading: boolean; glyphFallback: boolean;
    characterWidth: number; minCharacterWidth: number; maxCharacterWidth: number;
    firstLineIndent: number; hangingIndent: number; maxIndent: number} | null};

@Component({
  selector: 'folio-text-fit',
  host: {class: 'angular-layout', '(folio-text-fit-state)': 'present($event)'},
  templateUrl: './text-fit.html'
})
export class FolioTextFit {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly layout = signal<TextLayout>({frame: null, flow: null, typography: null});

  present(event: Event) {
    this.layout.set((event as CustomEvent<TextLayout>).detail);
  }

  protected grow(id: string) {
    this.element.dispatchEvent(new CustomEvent('folio-grow-paragraph', {detail: {id}}));
  }

  protected setParagraphProtection(id: string, event: Event) {
    const enabled = (event.currentTarget as HTMLInputElement).checked;
    this.element.dispatchEvent(new CustomEvent('folio-paragraph-protection-command', {
      bubbles: true, detail: {id, enabled}
    }));
  }

  protected setMeasure(property: TextMeasure, input: HTMLInputElement) {
    const typography = this.layout().typography;
    if (!typography) return;
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      input.value = String(typography[property]);
      return;
    }
    this.element.dispatchEvent(new CustomEvent('folio-typography-measure-command', {
      detail: {id: typography.id, property, value: input.valueAsNumber}
    }));
  }

  protected setTypography(id: string, setting: ParagraphToggle, event: Event) {
    const enabled = (event.currentTarget as HTMLInputElement).checked;
    this.element.dispatchEvent(new CustomEvent('folio-typography-command', {bubbles: true, detail: {id, setting, enabled}}));
  }

  protected toggle(frame: Frame, event: Event) {
    const enabled = (event.currentTarget as HTMLInputElement).checked;
    const defaultMinimum = Math.min(frame.size, Math.max(8, Math.round(frame.size * .7 * 4) / 4));
    this.apply(frame.id, enabled ? defaultMinimum : null);
  }

  protected setMinimum(frame: Frame, event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      input.reportValidity();
      input.value = String(Math.min(frame.minimum ?? frame.size, frame.size));
      return;
    }
    this.apply(frame.id, input.valueAsNumber);
  }

  private apply(id: string, minimum: number | null) {
    this.element.dispatchEvent(new CustomEvent('folio-text-fit-command', {
      bubbles: true, detail: {id, minimum}
    }));
  }
}
