import {afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import type {VersionDetails} from '../frontend-runtime/drafts';
import type {EditableProject} from '../frontend-runtime/project-state';
import type {ProjectVersionsRequest as VersionsRequest, SavedVersion} from '../frontend-runtime/project-versions';
import {FolioIcon} from './icon';
import {FolioSvgPreview} from './svg-preview';

type Page = EditableProject['pages'][number];
type Report = EditableProject;
type Confirmation = 'restore' | 'delete';

@Component({
  selector: 'folio-project-versions',
  imports: [FolioIcon, FolioSvgPreview],
  host: {class: 'angular-layout', '(folio-project-versions-open)': 'open($event)'},
  templateUrl: './project-versions.html'
})
export class FolioProjectVersions {
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly list = viewChild.required<ElementRef<HTMLSelectElement>>('list');
  private readonly confirmBack = viewChild.required<ElementRef<HTMLButtonElement>>('backButton');
  private readonly restore = viewChild.required<ElementRef<HTMLButtonElement>>('restore');
  private readonly remove = viewChild.required<ElementRef<HTMLButtonElement>>('remove');
  private readonly savedPreview = viewChild.required<ElementRef<HTMLDivElement>>('savedPreview');
  private readonly draftPreview = viewChild.required<ElementRef<HTMLDivElement>>('draftPreview');
  private readonly time = new Intl.DateTimeFormat(undefined, {dateStyle: 'medium', timeStyle: 'short'});
  private readonly request = signal<VersionsRequest | null>(null);
  protected readonly title = computed(() => this.request()?.current.title ?? '');
  protected readonly versions = signal<VersionDetails[]>([]);
  protected readonly selected = signal('');
  protected readonly saved = signal<SavedVersion | null>(null);
  protected readonly pageId = signal('');
  protected readonly zoom = signal('1');
  protected readonly name = signal('');
  protected readonly status = signal('');
  protected readonly busy = signal(false);
  protected readonly confirmation = signal<Confirmation | null>(null);
  protected readonly locked = computed(() => this.busy() || !!this.confirmation());
  protected readonly canManage = computed(() => !this.locked() && !!this.saved());
  private readonly draft = computed(() => this.request()?.current);
  private readonly savedReport = computed(() => this.saved()?.scene);
  protected readonly savedDate = computed(() => {
    const saved = this.saved();
    return saved ? this.date(saved.details.updated) : '';
  });
  protected readonly pages = computed(() => {
    const current = this.draft(), saved = this.savedReport();
    if (!current) return [];
    const currentIds = new Set(current.pages.map(page => page.id));
    const savedIds = new Set(saved?.pages.map(page => page.id));
    const choices = current.pages.map((page, index) => ({
      id: page.id,
      label: (index + 1) + ' · ' + page.name + (saved && !savedIds.has(page.id) ? ' (added)' : '')
    }));
    saved?.pages.forEach((page, index) => {
      if (!currentIds.has(page.id)) choices.push({id: page.id, label: (index + 1) + ' · ' + page.name + ' (removed)'});
    });
    return choices;
  });
  private readonly draftPage = computed(() => this.draft()?.pages.find(page => page.id === this.pageId()));
  private readonly savedPage = computed(() => this.savedReport()?.pages.find(page => page.id === this.pageId()));
  private readonly sharedWidth = computed(() => Math.max(this.draftPage()?.width ?? 1, this.savedPage()?.width ?? 1));
  private readonly sharedHeight = computed(() => Math.max(this.draftPage()?.height ?? 1, this.savedPage()?.height ?? 1));
  private readonly draftSvg = computed(() => this.thumbnail(this.draft(), this.draftPage()));
  private readonly savedSvg = computed(() => this.thumbnail(this.savedReport(), this.savedPage()));
  protected readonly draftSheet = computed(() => this.sheet(this.draftPage(), this.draftSvg()));
  protected readonly savedSheet = computed(() => this.sheet(this.savedPage(), this.savedSvg()));

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const request = (event as CustomEvent<VersionsRequest>).detail;
    this.request.set(request);
    this.versions.set([]);
    this.selected.set('');
    this.saved.set(null);
    this.pageId.set(request.initialPage);
    this.alignPage();
    this.name.set('');
    this.status.set('');
    this.zoom.set('1');
    this.busy.set(false);
    this.confirmation.set(null);
    dialog.showModal();
    void this.run((active, isOpen) => this.refresh(active, isOpen), 'Could not list saved versions.');
  }

  protected close() {
    this.dialog().nativeElement.close();
  }

  protected closed() {
    if (this.dialog().nativeElement.open) return;
    this.request.set(null);
    this.saved.set(null);
  }

  protected date(value: number) {
    return this.time.format(value);
  }

  protected save(event: SubmitEvent, input: HTMLInputElement) {
    event.preventDefault();
    if (this.locked()) return;
    const name = input.value.trim();
    if (!name) {
      this.status.set('Enter a name for this version.');
      input.focus();
      return;
    }
    void this.run(async (request, isOpen) => {
      const id = await request.save(name);
      if (!isOpen()) return;
      this.name.set('');
      await this.refresh(request, isOpen, id);
      if (isOpen()) this.status.set('Saved “' + name + '”.');
    }, 'Could not save this version.');
  }

  protected chooseSaved(id: string) {
    if (this.locked()) return;
    void this.run((request, isOpen) => this.load(request, isOpen, id), 'Could not open this version.');
  }

  protected choosePage(id: string) {
    this.pageId.set(id);
    this.resetScroll();
  }

  protected syncScroll(from: HTMLElement, to: HTMLElement) {
    const maxX = from.scrollWidth - from.clientWidth, maxY = from.scrollHeight - from.clientHeight;
    const x = maxX > 0 ? from.scrollLeft / maxX * (to.scrollWidth - to.clientWidth) : 0;
    const y = maxY > 0 ? from.scrollTop / maxY * (to.scrollHeight - to.clientHeight) : 0;
    if (Math.abs(x - to.scrollLeft) > 1 || Math.abs(y - to.scrollTop) > 1) to.scrollTo(x, y);
  }

  protected download() {
    const version = this.saved();
    if (this.canManage() && version) this.request()?.download(version);
  }

  protected ask(action: Confirmation) {
    if (!this.canManage()) return;
    this.confirmation.set(action);
    afterNextRender(() => {
      if (this.dialog().nativeElement.open && this.confirmation() === action) this.confirmBack().nativeElement.focus();
    }, {injector: this.injector});
  }

  protected back(event?: Event) {
    const action = this.confirmation();
    if (!action) return;
    event?.preventDefault();
    this.confirmation.set(null);
    afterNextRender(() => {
      if (this.dialog().nativeElement.open && !this.locked())
        (action === 'restore' ? this.restore() : this.remove()).nativeElement.focus();
    }, {injector: this.injector});
  }

  protected confirm() {
    const action = this.confirmation(), version = this.saved();
    if (!action || !version || this.busy()) return;
    this.confirmation.set(null);
    if (action === 'restore') {
      void this.run(async (request, isOpen) => {
        await request.restore(version, isOpen);
        if (isOpen()) this.close();
      }, 'Could not restore this version.');
    } else {
      void this.run(async (request, isOpen) => {
        await request.remove(version.details.id);
        if (!isOpen()) return;
        await this.refresh(request, isOpen);
        if (isOpen()) this.status.set('Version deleted.');
      }, 'Could not delete this version.');
    }
  }

  private thumbnail(report: Report | undefined, page: Page | undefined) {
    return report && page ? this.request()?.thumbnail(report, page, report.pages.indexOf(page)) : undefined;
  }

  private sheet(page: Page | undefined, svg: SVGSVGElement | undefined) {
    return page && svg ? {
      svg,
      aspectRatio: page.width + ' / ' + page.height,
      width: page.width / this.sharedWidth(),
      heightFit: page.width / this.sharedHeight()
    } : null;
  }

  private alignPage() {
    const pages = this.pages();
    if (!pages.some(page => page.id === this.pageId())) this.pageId.set(pages[0]?.id ?? '');
    this.resetScroll();
  }

  private resetScroll() {
    afterNextRender(() => {
      if (!this.dialog().nativeElement.open) return;
      this.savedPreview().nativeElement.scrollTo(0, 0);
      this.draftPreview().nativeElement.scrollTo(0, 0);
    }, {injector: this.injector});
  }

  private async load(request: VersionsRequest, isOpen: () => boolean, id: string) {
    const details = this.versions().find(version => version.id === id);
    this.selected.set(details?.id ?? '');
    try {
      const scene = details ? await request.load(details.id) : null;
      if (!isOpen()) return;
      this.saved.set(details && scene ? {details, scene} : null);
    } catch (error) {
      if (isOpen()) {
        const previous = this.saved();
        const exists = previous && this.versions().some(entry => entry.id === previous.details.id);
        this.selected.set(exists ? previous.details.id : '');
        this.list().nativeElement.value = this.selected();
        if (!exists) this.saved.set(null);
      }
      throw error;
    } finally {
      if (isOpen()) this.alignPage();
    }
  }

  private async refresh(request: VersionsRequest, isOpen: () => boolean, id?: string) {
    const versions = await request.list();
    if (!isOpen()) return;
    this.versions.set(versions.slice().sort((a, b) => b.updated - a.updated));
    await this.load(request, isOpen, id ?? this.versions()[0]?.id ?? '');
  }

  private async run(operation: (request: VersionsRequest, isOpen: () => boolean) => Promise<void>, fallback: string) {
    const request = this.request(), dialog = this.dialog().nativeElement;
    const isOpen = () => this.request() === request && dialog.open;
    if (!request || this.busy() || !isOpen()) return;
    const owner = dialog.ownerDocument, list = this.list().nativeElement;
    const hadListFocus = owner.activeElement === list;
    this.busy.set(true);
    this.status.set('');
    try {
      await operation(request, isOpen);
    } catch (error) {
      if (isOpen()) this.status.set(error instanceof DOMException && error.name === 'QuotaExceededError'
        ? 'Browser storage is full. Download a project or delete unused versions to free space.'
        : (error instanceof Error && error.message) || fallback);
    } finally {
      if (isOpen()) {
        this.busy.set(false);
        if (hadListFocus) afterNextRender(() => {
          if (isOpen() && owner.activeElement === owner.body) list.focus();
        }, {injector: this.injector});
      }
    }
  }
}
