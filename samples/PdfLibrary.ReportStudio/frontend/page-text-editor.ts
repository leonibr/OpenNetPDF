import {Component, ElementRef, signal, viewChild} from '@angular/core';
import type {PageTextEdit} from '../frontend-runtime/canvas-text-edit';
import type {TextAppearance, TextOffsets} from '../frontend-runtime/scene-model';
import {FolioIcon} from './icon';

@Component({
  selector: 'folio-page-text-editor',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-page-text-editor-open)': 'open($event)'},
  templateUrl: './page-text-editor.html'
})
export class FolioPageTextEditor {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly control = viewChild.required<ElementRef<HTMLTextAreaElement>>('text');
  private readonly color = viewChild.required<ElementRef<HTMLInputElement>>('color');
  private request: PageTextEdit | null = null;
  private acceptedText = '';
  private selection: TextOffsets | null = null;
  protected readonly fonts = signal<PageTextEdit['fonts']>([]);
  protected readonly status = signal('');
  protected readonly invalid = signal(false);

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const request = (event as CustomEvent<PageTextEdit>).detail;
    this.request = request;
    this.acceptedText = request.text;
    this.selection = null;
    this.fonts.set(request.fonts);
    this.status.set('');
    this.invalid.set(false);
    const input = this.control().nativeElement;
    input.value = request.text;
    this.color().nativeElement.value = request.color;
    const view = dialog.ownerDocument.defaultView;
    dialog.style.left = Math.max(12, Math.min((view?.innerWidth ?? 360) - 360, request.x)) + 'px';
    dialog.style.top = Math.max(60, Math.min((view?.innerHeight ?? 200) - 200, request.y)) + 'px';
    dialog.returnValue = '';
    dialog.showModal();
    input.focus();
    input.select();
  }

  protected rememberSelection() {
    const input = this.control().nativeElement;
    if (input.value === this.acceptedText)
      this.selection = {start: input.selectionStart, end: input.selectionEnd};
  }

  protected update(event?: Event) {
    if (!this.request || (event instanceof InputEvent && event.isComposing)) return;
    const input = this.control().nativeElement;
    const raw = input.value, value = raw.normalize('NFC');
    if (raw !== value) {
      const from = raw.slice(0, input.selectionStart).normalize('NFC').length;
      const to = raw.slice(0, input.selectionEnd).normalize('NFC').length;
      input.value = value;
      input.setSelectionRange(from, to);
    }
    const valid = this.request.valid(value);
    this.invalid.set(!valid);
    this.status.set(valid ? '' : 'Some characters are unavailable in the project fonts.');
    if (valid && value !== this.acceptedText) {
      this.request.edit(value, this.selection);
      this.acceptedText = value;
    }
    this.selection = null;
  }

  protected format(style: TextAppearance | null) {
    const input = this.control().nativeElement;
    if (!this.request?.valid(input.value)) return;
    const {selectionStart: start, selectionEnd: end} = input;
    if (start === end) {
      this.status.set('Select the text you want to format.');
      input.focus();
      return;
    }
    const selected = this.request.format(style, {start, end});
    this.status.set('');
    input.focus();
    input.setSelectionRange(selected.start, selected.end);
  }

  protected formatChoice(control: HTMLSelectElement, property: 'font' | 'scale') {
    if (control.value !== '') this.format({[property]: Number(control.value)});
    control.value = '';
  }

  protected formatColor(value: string) {
    this.format({color: Number.parseInt(value.slice(1), 16)});
  }

  protected shortcut(event: KeyboardEvent) {
    if ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'b') {
      event.preventDefault();
      this.format({font: 1});
    }
  }

  protected submit(event: SubmitEvent) {
    if (!(event.submitter instanceof HTMLButtonElement) || event.submitter.value !== 'apply') return;
    this.update();
    if (this.invalid()) event.preventDefault();
  }

  protected finish() {
    const request = this.request, dialog = this.dialog().nativeElement;
    if (!request || dialog.open) return;
    this.request = null;
    request.finish(dialog.returnValue === 'apply' && !this.invalid());
  }
}
