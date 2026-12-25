import {afterNextRender, Component, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';
import {FolioSvgImport} from './svg-import';
import {FolioSvgPreview} from './svg-preview';

import type {GraphicAction, GraphicLibraryState} from '../frontend-runtime/graphic-authoring';
type GraphicCard = GraphicLibraryState['cards'][number];

@Component({
  selector: 'folio-graphic-library',
  imports: [FolioIcon, FolioSvgImport, FolioSvgPreview],
  templateUrl: './graphic-library.html',
  host: {class: 'angular-layout', '(folio-graphic-library-open)': 'open($event)'}
})
export class FolioGraphicLibrary {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly injector = inject(Injector);
  protected readonly state = signal<GraphicLibraryState | null>(null);

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    this.state.set((event as CustomEvent<GraphicLibraryState>).detail);
    if (!dialog.open) dialog.showModal();
  }

  protected clear() {
    if (!this.dialog().nativeElement.open) this.state.set(null);
  }

  protected command(action: GraphicAction, graphic: GraphicCard) {
    const state = this.state();
    const dialog = this.dialog().nativeElement;
    if (!state || !dialog.open) return;
    if (action === 'place' && !graphic.canPlace || action === 'delete' && !graphic.canDelete) return;
    if (action === 'edit') dialog.close();
    if (!state.command(action, graphic.id)) return;
    if (action === 'place') dialog.close();
    if (action === 'delete') {
      afterNextRender(() => {
        if (dialog.open && !dialog.contains(dialog.ownerDocument.activeElement))
          dialog.querySelector<HTMLButtonElement>('button[aria-label="Close"]')?.focus();
      }, {injector: this.injector});
    }
  }
}
