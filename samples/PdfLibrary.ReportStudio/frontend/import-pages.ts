import {afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import type {PageImportRequest as PageImport} from '../frontend-runtime/page-import-session';
import {FolioIcon} from './icon';

@Component({
  selector: 'folio-import-pages',
  imports: [FolioIcon],
  templateUrl: './import-pages.html',
  host: {class: 'angular-layout', '(folio-import-pages-open)': 'open($event)'}
})
export class FolioImportPages {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly injector = inject(Injector);
  protected readonly request = signal<PageImport | null>(null);
  private readonly selected = signal<ReadonlySet<number>>(new Set());
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly canImport = computed(() => !this.busy() && this.selected().size > 0);

  protected open(event: Event) {
    const request = (event as CustomEvent<PageImport>).detail;
    const dialog = this.dialog().nativeElement;
    this.request.set(request);
    this.selected.set(new Set(request.pages.map(page => page.index)));
    this.busy.set(false);
    this.error.set('');
    if (!dialog.open) dialog.showModal();
    afterNextRender(() => {
      if (dialog.open && this.request() === request)
        dialog.querySelector<HTMLInputElement>('#import-page-choices input')?.focus();
    }, {injector: this.injector});
  }

  protected clear() {
    if (this.dialog().nativeElement.open) return;
    this.request.set(null);
    this.selected.set(new Set());
    this.busy.set(false);
  }

  protected isSelected(index: number) {
    return this.selected().has(index);
  }

  protected select(index: number, checked: boolean) {
    if (this.busy()) return;
    const selected = new Set(this.selected());
    if (checked) selected.add(index);
    else selected.delete(index);
    this.selected.set(selected);
    this.error.set('');
  }

  protected async submit(event: SubmitEvent) {
    event.preventDefault();
    const request = this.request();
    if (!request || !this.canImport()) return;
    const dialog = this.dialog().nativeElement;
    const isCurrent = () => this.request() === request && dialog.open;
    const selection = new Set(request.pages.filter(page => this.isSelected(page.index)).map(page => page.index));
    this.busy.set(true);
    this.error.set('');
    try {
      await request.apply(selection, isCurrent);
      if (isCurrent()) dialog.close();
    } catch (error) {
      if (isCurrent()) this.error.set(error instanceof Error ? error.message : 'The selected pages could not be imported.');
    } finally {
      if (isCurrent()) this.busy.set(false);
    }
  }
}
