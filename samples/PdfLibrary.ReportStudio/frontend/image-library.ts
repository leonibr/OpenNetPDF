import {afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import type {LibraryAsset, PhotoSize, PhotoUse} from '../frontend-runtime/photo-model';
import type {ImageLibraryRequest} from '../frontend-runtime/photo-library';
import {FolioIcon} from './icon';

type Upload = {mode: 'place' | 'library'} | {mode: 'relink'; key: string};
@Component({
  selector: 'folio-image-library',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-image-library-open)': 'open($event)'},
  templateUrl: './image-library.html'
})
export class FolioImageLibrary {
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly file = viewChild.required<ElementRef<HTMLInputElement>>('file');
  private readonly searchField = viewChild.required<ElementRef<HTMLInputElement>>('searchField');
  private readonly request = signal<ImageLibraryRequest | null>(null);
  private readonly assets = signal<LibraryAsset[]>([]);
  private readonly dimensions = new WeakMap<LibraryAsset, Promise<PhotoSize>>();
  private upload: Upload = {mode: 'place'};
  protected readonly replacement = computed(() => this.request()?.replacement ?? false);
  protected readonly busy = signal(false);
  protected readonly status = signal('');
  protected readonly error = signal(false);
  protected readonly search = signal('');
  protected readonly scope = signal('all');
  protected readonly quality = signal('standard');
  protected readonly selected = signal<LibraryAsset | null>(null);
  private readonly selectedSize = signal<PhotoSize | null>(null);
  protected readonly name = signal('');
  protected readonly visible = computed(() => {
    const search = this.search().trim().toLowerCase(), scope = this.scope();
    return this.assets().filter(asset => asset.name.toLowerCase().includes(search)
      && (scope === 'all' || (scope === 'sample' ? asset.sample : !asset.sample)));
  });
  protected readonly information = computed(() => {
    const asset = this.selected(), size = this.selectedSize();
    if (!asset) return '';
    const origin = asset.sample ? 'Sample photo' : 'Embedded in this project';
    return size ? size.width + ' × ' + size.height + ' px · ' + origin : origin;
  });

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.request.set((event as CustomEvent<ImageLibraryRequest>).detail);
    this.search.set('');
    this.scope.set('all');
    this.upload = {mode: 'place'};
    this.busy.set(false);
    this.message();
    this.refresh();
    dialog.showModal();
  }

  protected close() {
    this.dialog().nativeElement.close();
  }

  protected closed() {
    if (this.dialog().nativeElement.open) return;
    this.request.set(null);
    this.assets.set([]);
    this.selected.set(null);
    this.selectedSize.set(null);
  }

  protected chooseFile(mode: Upload['mode'], asset?: LibraryAsset) {
    if (!this.request() || this.busy()) return;
    if (mode === 'relink') {
      if (!asset) return;
      this.upload = {mode, key: asset.key};
    } else this.upload = {mode};
    this.file().nativeElement.click();
  }

  protected acceptFile(control: HTMLInputElement) {
    const file = control.files?.[0];
    control.value = '';
    if (!file) return;
    const upload = this.upload;
    this.upload = {mode: 'place'};
    const print = this.quality() === 'print';
    void this.operate('Preparing image…', async (request, isOpen) => {
      const image = await request.prepare(file, print, upload.mode === 'relink' ? upload.key : undefined);
      if (!isOpen()) return;
      if (upload.mode === 'place') {
        request.place(image);
        this.close();
        return;
      }
      const key = upload.mode === 'relink' ? request.relink(upload.key, image) : request.add(image);
      this.scope.set('project');
      this.search.set('');
      this.refresh(key);
      this.message(upload.mode === 'relink' ? 'Image source replaced across the report.' : 'Image added to the library.');
    });
  }

  protected place(asset: LibraryAsset) {
    void this.operate('Opening image…', async (request, isOpen) => {
      const size = await this.measure(asset, request);
      if (!isOpen()) return;
      request.place({...asset, ...size});
      this.close();
    });
  }

  protected inspect(asset: LibraryAsset) {
    const request = this.request();
    if (!request) return;
    this.selected.set(asset);
    this.selectedSize.set(null);
    this.name.set(asset.name);
    void this.measure(asset, request).then(size => {
      if (this.request() === request && this.selected() === asset && this.dialog().nativeElement.open)
        this.selectedSize.set(size);
    }).catch(() => {});
  }

  protected hideDetails() {
    const asset = this.selected();
    this.selected.set(null);
    this.selectedSize.set(null);
    this.name.set('');
    const request = this.request();
    afterNextRender(() => {
      const dialog = this.dialog().nativeElement;
      if (!dialog.open || this.request() !== request || this.selected()) return;
      const buttons = dialog.querySelectorAll<HTMLButtonElement>('#image-library [data-asset] button[data-details]');
      const details = [...buttons].find(button => button.dataset['details'] === asset?.key);
      (details ?? this.searchField().nativeElement).focus();
    }, {injector: this.injector});
  }

  protected rename(event: SubmitEvent, asset: LibraryAsset) {
    event.preventDefault();
    if (asset.sample) return;
    void this.operate('', request => {
      request.rename(asset.key, this.name());
      this.refresh(asset.key);
      this.message('Image renamed.');
    });
  }

  protected remove(asset: LibraryAsset) {
    if (asset.sample || asset.uses.length || asset.recordUses.length) return;
    void this.operate('', request => {
      request.remove(asset.key);
      this.refresh();
      this.message('Unused image removed.');
    });
  }

  protected locate(usage: PhotoUse) {
    const request = this.request();
    if (!request || this.busy() || !usage.shown || usage.parentLocked) return;
    this.close();
    request.locate(usage);
  }

  private refresh(key?: string) {
    const assets = this.request()?.catalog() ?? [];
    this.assets.set(assets);
    const selected = assets.find(asset => asset.key === key);
    if (selected) this.inspect(selected);
    else {
      this.selected.set(null);
      this.selectedSize.set(null);
      this.name.set('');
    }
  }

  private measure(asset: LibraryAsset, request: ImageLibraryRequest) {
    const cached = this.dimensions.get(asset);
    if (cached) return cached;
    const reading = request.dimensions(asset.url).catch(error => {
      this.dimensions.delete(asset);
      throw error;
    });
    this.dimensions.set(asset, reading);
    return reading;
  }

  private message(text = '', error = false) {
    this.status.set(text);
    this.error.set(error);
  }

  private async operate(progress: string, task: (request: ImageLibraryRequest, isOpen: () => boolean) => void | Promise<void>) {
    const request = this.request(), dialog = this.dialog().nativeElement;
    if (!request || !dialog.open || this.busy()) return;
    const isOpen = () => this.request() === request && dialog.open;
    this.busy.set(true);
    this.message(progress);
    try {
      await task(request, isOpen);
    } catch (error) {
      if (isOpen()) this.message(error instanceof Error ? error.message : 'The image operation failed.', true);
    } finally {
      if (isOpen()) this.busy.set(false);
    }
  }
}
