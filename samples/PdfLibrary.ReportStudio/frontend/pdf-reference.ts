import {Component, ElementRef, inject, signal, viewChild} from '@angular/core';

import type {PdfReferenceCommand, PdfReferenceState} from '../frontend-runtime/pdf-references';

type ColorSource = { url: string; apply?: (color: string) => boolean };
type Sample = { x: number; y: number; hex: string };

@Component({
  selector: 'folio-pdf-reference',
  host: {
    '(folio-pdf-reference-state)': 'present($event)',
    '(folio-pdf-sample-color)': 'openSampler($event)',
  },
  template: `
    @if (state(); as reference) {
      <section class="pdf-reference-bar" aria-label="PDF tracing reference">
        <span class="pdf-reference-name" [title]="reference.label">{{ reference.label }}</span>
        <button type="button" [attr.aria-pressed]="reference.shown" (click)="send({type: 'toggle'})">Show reference</button>
        <label>Opacity
          <input type="range" min="10" max="90" step="5" [value]="reference.opacity"
            [attr.aria-valuetext]="reference.opacity + '%'" (input)="setOpacity($event)">
        </label>
        <button type="button" (click)="send({type: 'sample-color'})">Pick color</button>
        <button type="button" (click)="send({type: 'open-source'})">Open source PDF</button>
        <button type="button" (click)="send({type: 'remove'})">Remove reference</button>
      </section>
    }
    <dialog #sampler id="pdf-color-sampler" aria-labelledby="pdf-color-heading" (close)="closeSampler()">
      <header>
        <h2 id="pdf-color-heading">Pick reference color</h2>
        <button type="button" aria-label="Close color sampler" (click)="sampler.close()">×</button>
      </header>
      <div class="pdf-color-preview">
        <canvas #pixels aria-label="PDF reference preview" role="img" (pointerdown)="pick($event)"></canvas>
        @if (sample(); as current) {
          <span class="pdf-color-marker" aria-hidden="true"
            [style.left.%]="100 * (current.x + 0.5) / pixels.width"
            [style.top.%]="100 * (current.y + 0.5) / pixels.height"></span>
        }
      </div>
      @if (sample(); as current) {
        <div class="pdf-color-controls">
          <label>Image X (px)<input type="number" min="0" [max]="pixels.width - 1" [value]="current.x"
            (input)="setCoordinate('x', $event)"></label>
          <label>Image Y (px)<input type="number" min="0" [max]="pixels.height - 1" [value]="current.y"
            (input)="setCoordinate('y', $event)"></label>
          <label>Hex color
            <span class="pdf-color-value">
              <span class="pdf-color-chip" aria-hidden="true" [style.backgroundColor]="current.hex"></span>
              <input #hex type="text" readonly [value]="current.hex" (focus)="hex.select()">
            </span>
          </label>
          <button type="button" (click)="copy(hex)">Copy hex</button>
          @if (source()?.apply) {
            <button type="button" class="primary" (click)="apply()">Apply to selection</button>
          }
        </div>
      }
      <p class="pdf-color-feedback" role="status">{{ feedback() }}</p>
    </dialog>
  `,
})
export class FolioPdfReference {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('sampler');
  private readonly image = viewChild.required<ElementRef<HTMLCanvasElement>>('pixels');
  protected readonly state = signal<PdfReferenceState | null>(null);
  protected readonly source = signal<ColorSource | null>(null);
  protected readonly sample = signal<Sample | null>(null);
  protected readonly feedback = signal('');

  protected present(event: Event) {
    this.state.set((event as CustomEvent<PdfReferenceState | null>).detail);
  }

  protected setOpacity(event: Event) {
    this.send({type: 'opacity', value: (event.target as HTMLInputElement).valueAsNumber});
  }

  protected send(detail: PdfReferenceCommand) {
    this.host.dispatchEvent(new CustomEvent('folio-pdf-reference-command', {detail}));
  }

  protected async openSampler(event: Event) {
    const source = (event as CustomEvent<ColorSource>).detail;
    const modal = this.dialog().nativeElement;
    if (modal.open) return;
    this.source.set(source);
    this.feedback.set('Loading reference…');
    modal.showModal();
    try {
      const bitmap = new Image();
      bitmap.src = source.url;
      await bitmap.decode();
      if (!modal.open || this.source() !== source) return;
      const canvas = this.image().nativeElement;
      canvas.width = bitmap.naturalWidth;
      canvas.height = bitmap.naturalHeight;
      const context = canvas.getContext('2d', {willReadFrequently: true});
      if (!context) throw Error('Canvas is unavailable.');
      context.drawImage(bitmap, 0, 0);
      this.readPixel(Math.floor(canvas.width / 2), Math.floor(canvas.height / 2));
      this.feedback.set('Click the preview or enter pixel coordinates.');
    } catch {
      if (modal.open && this.source() === source) this.feedback.set('The reference could not be sampled.');
    }
  }

  protected closeSampler() {
    this.source.set(null);
    this.sample.set(null);
    const canvas = this.image().nativeElement;
    canvas.width = canvas.height = 0;
  }

  protected pick(event: PointerEvent) {
    if (!this.sample() || event.button !== 0) return;
    const canvas = this.image().nativeElement, box = canvas.getBoundingClientRect();
    this.readPixel(Math.floor((event.clientX - box.left) * canvas.width / box.width),
      Math.floor((event.clientY - box.top) * canvas.height / box.height));
  }

  protected setCoordinate(axis: 'x' | 'y', event: Event) {
    const current = this.sample(), input = event.target as HTMLInputElement;
    if (!current || !input.validity.valid || !Number.isInteger(input.valueAsNumber)) return;
    const next = {...current, [axis]: input.valueAsNumber};
    this.readPixel(next.x, next.y);
  }

  private readPixel(x: number, y: number) {
    const canvas = this.image().nativeElement;
    const context = canvas.getContext('2d');
    if (!context || x < 0 || y < 0 || x >= canvas.width || y >= canvas.height) return;
    const rgb = context.getImageData(x, y, 1, 1).data.subarray(0, 3);
    const hex = '#' + [...rgb].map(value => value.toString(16).padStart(2, '0')).join('').toUpperCase();
    this.sample.set({x,y,hex});
  }

  protected async copy(hex: HTMLInputElement) {
    try {
      await navigator.clipboard.writeText(hex.value);
      if (this.source()) this.feedback.set('Color copied.');
    } catch {
      hex.focus();
      hex.select();
      if (this.source()) this.feedback.set('The hex value is selected for copying.');
    }
  }

  protected apply() {
    const current = this.sample();
    if (current && this.source()?.apply?.(current.hex)) this.dialog().nativeElement.close();
    else this.feedback.set('The selection changed. Close the sampler and select the artwork again.');
  }
}
