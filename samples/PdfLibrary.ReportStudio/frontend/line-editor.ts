import {Component, ElementRef, signal, viewChild} from '@angular/core';

import type {LineEdit} from '../frontend-runtime/canvas-text-edit';
import type {LineReplacement as Replacement} from '../frontend-runtime/text-replacement';

@Component({
  selector: 'folio-line-editor',
  host: {
    class: 'angular-layout',
    '(folio-line-editor-open)': 'open($event)',
    '(folio-line-editor-position)': 'position()'
  },
  template: `
    <dialog #dialog id="line-editor" aria-label="Edit text in place" (close)="finish()">
      <form method="dialog" (submit)="submit($event)">
        <input #input id="line-text" type="text" aria-label="Text on canvas" aria-describedby="line-text-status"
          maxlength="2000" spellcheck="false" [attr.aria-invalid]="invalid()" [class.raw]="raw()"
          (input)="preview($event)" (compositionend)="preview()">
        <span id="line-text-status" class="sr-only" role="status">{{ status() }}</span>
      </form>
    </dialog>
  `
})
export class FolioLineEditor {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly control = viewChild.required<ElementRef<HTMLInputElement>>('input');
  private request: LineEdit | null = null;
  private measurement: CanvasRenderingContext2D | null = null;
  private ascent = 0;
  protected readonly invalid = signal(false);
  protected readonly raw = signal(false);
  protected readonly status = signal('');

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const input = this.control().nativeElement;
    this.request = (event as CustomEvent<LineEdit>).detail;
    this.measurement ??= input.ownerDocument.createElement('canvas').getContext('2d');
    input.value = this.request.text;
    dialog.returnValue = '';
    this.preview();
    dialog.showModal();
    this.position();
    input.focus({preventScroll: true});
    input.select();
  }

  protected position() {
    if (!this.request) return;
    const dialog = this.dialog().nativeElement;
    const matrix = this.request.node.getScreenCTM();
    if (!matrix) {
      if (dialog.open) dialog.close();
      return;
    }
    const {a, b, c, d, e, f} = matrix, y = -this.ascent;
    dialog.style.transform = 'matrix(' + [a, b, c, d, e + c * y, f + d * y].join(',') + ')';
  }

  protected preview(event?: Event) {
    const request = this.request;
    if (!request) return;
    const input = this.control().nativeElement;
    const composing = event instanceof InputEvent && event.isComposing;
    const replacement = composing ? null : request.replace(input.value);
    const font = replacement?.font ?? request.font;
    const family = request.fontFamily(font);
    const {size, node} = request;
    const native = request.fontMetrics(font);
    const measure = this.measurement;
    if (measure) {
      measure.font = size + 'px ' + family;
      measure.fontKerning = 'none';
    }
    const metrics = measure?.measureText(input.value || 'M');
    this.ascent = metrics?.fontBoundingBoxAscent ?? native.ascent * size / 1000;
    const height = this.ascent + (metrics?.fontBoundingBoxDescent ?? -native.descent * size / 1000);
    input.style.fontFamily = family;
    input.style.fontSize = size + 'px';
    input.style.height = input.style.lineHeight = height + 'px';
    input.style.width = Math.max(size * 2, Math.max(metrics?.width ?? 0, replacement?.width ?? 0) + size / 4) + 'px';
    const invalid = !composing && !replacement;
    this.raw.set(!replacement);
    this.invalid.set(invalid);
    this.status.set(invalid ? 'Some characters are unavailable in the report fonts.' : 'Enter applies the edit. Escape cancels.');
    node.style.visibility = replacement ? '' : 'hidden';
    if (replacement) {
      node.textContent = replacement.text;
      node.setAttribute('font-family', family);
      if (replacement.width > 0) {
        node.setAttribute('textLength', String(replacement.width));
        node.setAttribute('lengthAdjust', 'spacingAndGlyphs');
      } else node.removeAttribute('textLength');
    }
    this.position();
  }

  protected submit(event: SubmitEvent) {
    event.preventDefault();
    if (this.request?.replace(this.control().nativeElement.value)) this.dialog().nativeElement.close('apply');
  }

  protected finish() {
    const request = this.request;
    const dialog = this.dialog().nativeElement;
    if (!request || dialog.open) return;
    this.request = null;
    request.finish(dialog.returnValue === 'apply' ? request.replace(this.control().nativeElement.value) : null);
  }
}
