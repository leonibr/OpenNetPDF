import {Component, ElementRef, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {WatermarkRequest as Request} from '../frontend-runtime/watermark-editor';

@Component({
  selector: 'folio-watermark',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-watermark-open)': 'open($event)'},
  templateUrl: './watermark.html'
})
export class FolioWatermark {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly form = viewChild.required<ElementRef<HTMLFormElement>>('form');
  protected readonly request = signal<Request | null>(null);
  protected readonly custom = signal(false);
  protected readonly error = signal('');

  open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const request = (event as CustomEvent<Request>).detail;
    const form = this.form().nativeElement;
    form.reset();
    this.error.set('');
    this.custom.set(Boolean(request.existing?.baseline));
    this.request.set(request);
    if (request.existing) {
      const {text, size, opacity, angle, color, baseline} = request.existing;
      const values = {text, size, opacity, angle, color, position: baseline ? 'baseline' : 'center'};
      for (const [name, value] of Object.entries(values)) {
        const control = form.elements.namedItem(name);
        if (control instanceof HTMLInputElement || control instanceof HTMLSelectElement) control.value = String(value);
      }
    }
    dialog.showModal();
  }

  protected close() { this.dialog().nativeElement.close(); }

  protected closed() {
    if (!this.dialog().nativeElement.open) this.request.set(null);
  }

  protected placement(event: Event) {
    this.custom.set((event.currentTarget as HTMLSelectElement).value === 'baseline');
  }

  protected add(event: SubmitEvent) {
    event.preventDefault();
    const request = this.request();
    if (!request) return;
    const fields = new FormData(this.form().nativeElement);
    const number = (name: string) => Number(fields.get(name));
    const failure = request.apply({
      text: String(fields.get('text') ?? ''), size: number('size'), opacity: number('opacity'),
      angle: number('angle'), color: String(fields.get('color') ?? ''),
      allPages: fields.get('scope') === 'all',
      baseline: this.custom() ? {x: number('x'), y: number('y')} : null
    });
    if (failure) this.error.set(failure);
    else this.close();
  }
}
