import {Component, computed, effect, ElementRef, signal, viewChild} from '@angular/core';
import {normalizePaintColor, paintColor, reportColors, sameColorOverrides} from '../frontend-runtime/paint-colors';
import type {ReportSwatch} from '../frontend-runtime/paint-colors';
import type {ColorOverrides} from '../frontend-runtime/scene-model';
import {maxTemplateColorInputs, validTemplateColorInputs} from '../frontend-runtime/template-keys';
import {FolioColorInput} from './color-input';
import {FolioIcon} from './icon';
import {FolioSvgPreview} from './svg-preview';

import type {ReportColorRequest as ReportColorEdit} from '../frontend-runtime/report-color-session';

@Component({
  selector: 'folio-report-colors',
  imports: [FolioColorInput, FolioIcon, FolioSvgPreview],
  host: {class: 'angular-layout', '(folio-report-colors-open)': 'open($event)'},
  templateUrl: './report-colors.html'
})
export class FolioReportColors {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly request = signal<ReportColorEdit | null>(null);
  private readonly original = computed(() => this.request()?.report.colorOverrides ?? {});
  private readonly originalInputs = computed(() => this.request()?.report.templateColorInputs ?? {});
  private readonly draft = signal<ColorOverrides>({});
  private readonly inputs = signal<Readonly<Record<string, string>>>({});
  private readonly entries = computed(() => {
    const report = this.request()?.report;
    return report ? reportColors(report) : [];
  });
  protected readonly title = computed(() => this.request()?.report.title ?? '');
  protected readonly selection = signal<ReportSwatch | null>(null);
  protected readonly hexValue = signal('');
  protected readonly invalid = signal(false);
  protected readonly key = signal('');
  protected readonly keyError = signal('');
  protected readonly applyError = signal('');
  protected readonly proposed = signal(true);
  protected readonly pageIndex = signal(0);
  protected readonly preview = signal<SVGSVGElement | null>(null);
  protected readonly replacement = computed(() => {
    const swatch = this.selection();
    return swatch ? paintColor(this.draft(), swatch.color) : '#000000';
  });
  protected readonly swatches = computed(() => {
    const draft = this.draft();
    return this.entries().map(swatch => ({swatch, color: swatch.color, mapped: paintColor(draft, swatch.color)}));
  });
  protected readonly pageGroups = computed(() => {
    const entries = this.request()?.report.pages ?? [];
    const selection = this.selection();
    const used: {index: number; label: string}[] = [], other: typeof used = [];
    entries.forEach((entry, index) => (selection?.pages.has(index) ? used : other)
      .push({index, label: (index + 1) + ' · ' + entry.name}));
    return {used, other};
  });
  protected readonly usage = computed(() => {
    if (this.invalid()) return 'Enter a six-digit hex color, such as #2457d6.';
    const swatch = this.selection();
    if (!swatch) return 'This report has no painted colors yet.';
    const pages = swatch.pages.size;
    return swatch.color + ' · ' + (pages ? pages + (pages === 1 ? ' page' : ' pages') : 'Unused on visible pages');
  });
  private readonly changeCount = computed(() => {
    const original = this.original(), draft = this.draft();
    return [...new Set([...Object.keys(original), ...Object.keys(draft)])].filter(key => original[key] !== draft[key]).length;
  });
  private readonly inputsChanged = computed(() => !sameColorOverrides(this.originalInputs(), this.inputs()));
  protected readonly summary = computed(() => {
    const count = this.changeCount();
    if (count) return count + (count === 1 ? ' color changed' : ' colors changed');
    return this.inputsChanged() ? 'Template color keys changed' : '';
  });
  protected readonly canApply = computed(() =>
    (this.changeCount() > 0 || this.inputsChanged()) && !this.invalid() && !this.keyError());
  protected readonly canReset = computed(() => {
    const swatch = this.selection();
    return !!swatch && Object.hasOwn(this.draft(), swatch.color);
  });
  private readonly visiblePalette = computed(() => this.proposed() ? this.draft() : this.original());

  constructor() {
    effect(onCleanup => {
      const request = this.request(), index = this.pageIndex(), palette = this.visiblePalette();
      const page = request?.report.pages[index];
      if (!request || !page) return;
      const frame = requestAnimationFrame(() => {
        if (!this.dialog().nativeElement.open || this.request() !== request) return;
        const svg = request.thumbnail(page, index, palette);
        svg.style.setProperty('--preview-ratio', String(page.width / page.height));
        svg.style.aspectRatio = page.width + ' / ' + page.height;
        this.preview.set(svg);
      });
      onCleanup(() => cancelAnimationFrame(frame));
    });
  }

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    const request = (event as CustomEvent<ReportColorEdit>).detail;
    this.request.set(request);
    this.draft.set({...this.original()});
    this.inputs.set({...this.originalInputs()});
    this.proposed.set(true);
    this.preview.set(null);
    this.applyError.set('');
    const initial = request.report.pages[request.initialPage] ? request.initialPage : 0;
    this.pageIndex.set(initial);
    this.select(this.entries().find(entry => entry.pages.has(initial)) ?? this.entries()[0] ?? null, false);
    dialog.showModal();
  }

  protected select(swatch: ReportSwatch | null, seek = true) {
    this.selection.set(swatch);
    this.invalid.set(false);
    this.hexValue.set(swatch ? this.replacement() : '');
    this.key.set(swatch ? this.inputs()[swatch.color] ?? '' : '');
    this.keyError.set('');
    if (seek && swatch?.pages.size && !swatch.pages.has(this.pageIndex())) {
      for (const page of swatch.pages) {
        this.pageIndex.set(page);
        break;
      }
    }
  }

  protected choosePage(value: string) {
    const page = Number(value);
    if (this.request()?.report.pages[page]) this.pageIndex.set(page);
  }

  protected changeHex(raw: string, normalize: boolean) {
    const swatch = this.selection();
    if (!swatch) return;
    const valid = normalizePaintColor(raw);
    this.invalid.set(!valid);
    this.hexValue.set(valid && normalize ? valid : raw);
    if (!valid || valid === this.replacement()) return;
    const draft = {...this.draft()};
    if (valid === swatch.color) delete draft[swatch.color];
    else draft[swatch.color] = valid;
    this.draft.set(draft);
    this.proposed.set(true);
  }

  protected setKey(value: string) {
    const swatch = this.selection();
    if (!swatch) return;
    this.key.set(value);
    const next = {...this.inputs()};
    if (value) next[swatch.color] = value;
    else delete next[swatch.color];
    if (Object.keys(next).length > maxTemplateColorInputs)
      this.keyError.set('A template supports up to ' + maxTemplateColorInputs + ' color keys.');
    else if (!validTemplateColorInputs(next))
      this.keyError.set('Use a unique key beginning with a letter. Use only letters, numbers, or underscores.');
    else {
      this.inputs.set(next);
      this.keyError.set('');
    }
  }

  protected apply() {
    const request = this.request();
    if (!request || !this.canApply()) return;
    const issue = request.apply(this.draft(), this.inputs());
    if (issue) this.applyError.set(issue);
    else this.close();
  }

  protected close() {
    this.dialog().nativeElement.close();
  }

  protected closed() {
    if (this.dialog().nativeElement.open) return;
    this.request.set(null);
    this.preview.set(null);
  }
}
