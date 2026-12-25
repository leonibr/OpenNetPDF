import {Component, ElementRef, inject, signal} from '@angular/core';
import type {SvgImport} from '../frontend-runtime/graphic-authoring';

@Component({
  selector: 'folio-svg-import',
  template: `
    <button type="button" [disabled]="busy()" (click)="file.click()">Import SVG…</button>
    <input #file type="file" accept=".svg,image/svg+xml" hidden (change)="choose(file)">
    @if (error()) { <p class="error-note" role="status">{{ error() }}</p> }
  `,
})
export class FolioSvgImport {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly busy = signal(false);
  protected readonly error = signal('');

  protected choose(input: HTMLInputElement) {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.error.set('');
    if (!file.size || file.size > 256_000) {
      this.error.set('Choose a nonempty SVG of up to 256 KB.');
      return;
    }
    this.busy.set(true);
    const detail: SvgImport = {
      read: async () => {
        const {parseSvgArtwork} = await import('./svg-artwork');
        const name = file.name.replace(/\.svg$/i, '').trim().slice(0, 80) || 'SVG artwork';
        return parseSvgArtwork(await file.text(), name);
      },
      finish: (error = '') => {
        this.error.set(error);
        this.busy.set(false);
      },
    };
    this.host.dispatchEvent(new CustomEvent('folio-svg-import', {detail}));
  }
}
