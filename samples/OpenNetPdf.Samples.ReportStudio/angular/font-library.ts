import {Component, ElementRef, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {FontLibraryRequest} from '../runtime/font-library-session';

@Component({
  selector: 'folio-font-library',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-font-library-open)': 'open($event)'},
  template: `
    <dialog #dialog id="font-dialog" aria-labelledby="font-heading" (close)="closed()">
      <form method="dialog">
        <header><h2 id="font-heading">Document fonts</h2><button aria-label="Close"><folio-icon name="x"/></button></header>
        <ul id="font-library">
          @for (font of choices(); track font.id) {
            <li><span>{{ font.name }}</span><span>{{ font.builtIn ? 'Built in' : 'Embedded in project' }}</span></li>
          }
        </ul>
        <footer>
          <span id="font-message" role="status">{{ message() }}</span>
          <button id="import-font" type="button" [disabled]="busy()" (click)="file.click()">Import font…</button>
          <input #file id="font-file" type="file" accept=".ttf,font/ttf" hidden (change)="importFont(file)">
        </footer>
      </form>
    </dialog>
  `
})
export class FolioFontLibrary {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private request: FontLibraryRequest | null = null;
  protected readonly choices = signal<ReturnType<FontLibraryRequest['choices']>>([]);
  protected readonly message = signal('');
  protected readonly busy = signal(false);

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.request = (event as CustomEvent<FontLibraryRequest>).detail;
    this.choices.set(this.request.choices());
    this.message.set(this.busy() ? 'Checking the font with OpenNetPDF…' : 'Import an embeddable TrueType font.');
    dialog.showModal();
  }

  protected closed() {
    if (!this.dialog().nativeElement.open) this.request = null;
  }

  protected async importFont(input: HTMLInputElement) {
    const file = input.files?.[0], request = this.request;
    input.value = '';
    if (!file || !request || this.busy()) return;
    this.busy.set(true);
    this.message.set('Checking the font with OpenNetPDF…');
    let message = 'Import an embeddable TrueType font.';
    try {
      const name = await request.importFile(file);
      if (name) message = name + ' is available in the text inspector.';
    } catch (error) {
      message = error instanceof Error && error.message ? error.message : 'Could not import the font.';
    } finally {
      if (this.request) this.choices.set(this.request.choices());
      this.message.set(this.request === request ? message : 'Import an embeddable TrueType font.');
      this.busy.set(false);
    }
  }
}
