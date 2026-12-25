import {Component, computed, ElementRef, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {PhotoPlacement, ResolutionReport} from '../frontend-runtime/photo-resolution';

type Request = {scene: ResolutionReport; index: number | null;
  locate: ((owner: ResolutionReport, item: PhotoPlacement) => void) | null};

const pageSize = 50;
const inches = new Intl.NumberFormat(undefined, {maximumFractionDigits: 2});

@Component({
  selector: 'folio-photo-resolution',
  imports: [FolioIcon],
  templateUrl: './photo-resolution.html',
  host: {class: 'angular-layout', '(folio-photo-resolution-open)': 'open($event)'}
})
export class PhotoResolution {
  readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  protected readonly scene = signal<ResolutionReport | null>(null);
  protected readonly page = signal('');
  protected readonly threshold = signal(300);
  protected readonly flagged = signal(false);
  protected readonly offset = signal(0);
  protected readonly allPlacements = signal<PhotoPlacement[] | null>(null);
  protected readonly failure = signal('');
  protected readonly canLocate = signal(false);
  private request?: Request;
  private controller?: AbortController;

  protected readonly placements = computed(() =>
    (this.allPlacements() ?? []).filter(item => this.page() === '' || item.index === Number(this.page())));
  protected readonly matching = computed(() =>
    this.flagged() ? this.placements().filter(item => this.below(item)) : this.placements());
  protected readonly visible = computed(() => this.matching().slice(this.offset(), this.offset() + pageSize));
  protected readonly previous = computed(() => this.offset() > 0);
  protected readonly next = computed(() => this.offset() + pageSize < this.matching().length);
  protected readonly status = computed(() => {
    if (this.failure()) return this.failure();
    if (this.allPlacements() === null) return 'Measuring printed images…';
    const placements = this.placements();
    if (!placements.length) return 'No printed photos on the selected pages.';
    const low = placements.filter(item => item.ppi !== null && this.below(item)).length;
    const unknown = placements.filter(item => item.ppi === null).length;
    const count = this.matching().length;
    return low + ' of ' + placements.length + ' below ' + this.threshold() + ' ppi'
      + (unknown ? ' · ' + unknown + ' could not be measured' : '')
      + (count > pageSize ? ' · Showing ' + (this.offset() + 1) + '–' + Math.min(this.offset() + pageSize, count) + ' of ' + count : '');
  });

  async open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const request = this.request = (event as CustomEvent<Request>).detail;
    const controller = this.controller = new AbortController();
    this.scene.set(request.scene);
    this.canLocate.set(!!request.locate);
    this.page.set(request.index === null ? '' : String(request.index));
    this.offset.set(0);
    this.failure.set('');
    this.allPlacements.set(null);
    dialog.showModal();
    try {
      const moduleUrl = '/photo-resolution.js';
      const engine = await import(moduleUrl) as typeof import('../frontend-runtime/photo-resolution');
      const placements = await engine.photoResolution(request.scene, controller.signal);
      if (!dialog.open || this.controller !== controller) return;
      this.allPlacements.set(placements.sort((a, b) => (a.ppi ?? -1) - (b.ppi ?? -1) || a.index - b.index));
    } catch (error) {
      if (dialog.open && this.controller === controller)
        this.failure.set(error instanceof Error ? error.message : 'Photo resolution could not be measured.');
    }
  }

  protected close() { this.dialog().nativeElement.close(); }

  protected closed() {
    if (!this.dialog().nativeElement.open) this.controller?.abort();
  }

  protected locate(item: PhotoPlacement) {
    const request = this.request;
    if (!request?.locate) return;
    this.close();
    request.locate(request.scene, item);
  }

  protected below(item: PhotoPlacement) { return item.ppi === null || item.ppi + 1e-8 < this.threshold(); }
  protected ppi(item: PhotoPlacement) { return item.ppi === null ? 'Unavailable' : Math.floor(item.ppi + 1e-8) + ' ppi'; }
  protected dimensions(item: PhotoPlacement) { return inches.format(item.width) + ' × ' + inches.format(item.height) + ' in'; }
  protected layer(item: PhotoPlacement) {
    return item.entry === item.target.entry ? item.entry.name : item.target.entry.name + ' / ' + item.entry.name;
  }

  protected changePage(event: Event) {
    this.page.set((event.target as HTMLSelectElement).value);
    this.offset.set(0);
  }

  protected changeThreshold(event: Event) {
    this.threshold.set(Number((event.target as HTMLSelectElement).value));
    this.offset.set(0);
  }

  protected filter(event: Event) {
    this.flagged.set((event.target as HTMLInputElement).checked);
    this.offset.set(0);
  }

  protected step(direction: number) { this.offset.update(offset => offset + direction * pageSize); }
}
