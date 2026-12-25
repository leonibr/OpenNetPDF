import {Component, computed, ElementRef, signal, viewChild} from '@angular/core';
import type {ScenePage} from '../frontend-runtime/scene-model';
import {FolioIcon} from './icon';

const paperSizes = {
  letter: {label: 'Letter', width: 612, height: 792},
  a4: {label: 'A4', width: 595, height: 842},
  legal: {label: 'Legal', width: 612, height: 1008},
  a3: {label: 'A3', width: 842, height: 1191}
} as const;
const minimumPageSize = 72;
const maximumPageSize = 2880;
type TemplateChoice = {key: string; title: string};
type ReportDraft = {title: string; author?: string; subject?: string; pages: ScenePage[]};
type NewReport = {
  templates: TemplateChoice[];
  loadTemplate: (key: string, signal: AbortSignal) => Promise<ReportDraft>;
  create: (report: ReportDraft) => void;
};

function validSize(value: number) {
  return Number.isInteger(value) && value >= minimumPageSize && value <= maximumPageSize;
}

@Component({
  selector: 'folio-new-report',
  imports: [FolioIcon],
  templateUrl: './new-report.html',
  host: {class: 'angular-layout', '(folio-new-report-open)': 'open($event)'}
})
export class FolioNewReport {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly form = viewChild.required<ElementRef<HTMLFormElement>>('form');
  private readonly request = signal<NewReport | null>(null);
  private pending?: AbortController;
  protected readonly templates = computed(() => this.request()?.templates ?? []);
  protected readonly blank = signal(true);
  protected readonly paper = signal('letter');
  protected readonly custom = computed(() => this.blank() && this.paper() === 'custom');
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly paperOptions = Object.entries(paperSizes);
  protected readonly minimum = minimumPageSize;
  protected readonly maximum = maximumPageSize;

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.pending?.abort();
    this.pending = undefined;
    this.form().nativeElement.reset();
    this.request.set((event as CustomEvent<NewReport>).detail);
    this.blank.set(true);
    this.paper.set('letter');
    this.busy.set(false);
    this.error.set('');
    dialog.showModal();
  }

  protected sourceChanged(value: string) {
    this.blank.set(value === 'blank');
    this.error.set('');
  }

  protected paperChanged(value: string) {
    this.paper.set(value);
    this.error.set('');
  }

  protected closed() {
    if (this.dialog().nativeElement.open) return;
    this.pending?.abort();
    this.pending = undefined;
    this.request.set(null);
    this.busy.set(false);
  }

  protected async submit(event: SubmitEvent) {
    event.preventDefault();
    const request = this.request();
    if (!request || this.pending) return;
    const fields = new FormData(this.form().nativeElement);
    const source = String(fields.get('source') ?? '');
    const title = String(fields.get('title') ?? '').trim();
    const operation = new AbortController();
    this.pending = operation;
    this.busy.set(true);
    this.error.set('');
    const dialog = this.dialog().nativeElement;
    try {
      let report: ReportDraft;
      if (source === 'blank') {
        report = this.createBlank(title, fields);
      } else {
        if (!request.templates.some(choice => choice.key === source)) throw Error('Choose a report template.');
        const template = await request.loadTemplate(source, operation.signal);
        report = {...template, title: title || template.title + ' copy'};
      }
      if (!dialog.open || operation.signal.aborted || this.pending !== operation) return;
      request.create(report);
      dialog.close();
    } catch (error) {
      if (dialog.open && this.pending === operation && !operation.signal.aborted)
        this.error.set(error instanceof Error ? error.message : 'The report could not be created.');
    } finally {
      if (this.pending === operation) {
        this.pending = undefined;
        this.busy.set(false);
      }
    }
  }

  private createBlank(title: string, fields: FormData): ReportDraft {
    const paper = String(fields.get('paper') ?? '');
    const preset = Object.hasOwn(paperSizes, paper) ? paperSizes[paper as keyof typeof paperSizes] : undefined;
    let width = preset?.width ?? Number(fields.get('width'));
    let height = preset?.height ?? Number(fields.get('height'));
    if (!validSize(width) || !validSize(height)) throw Error('Enter a whole-point width and height from 72 to 2,880.');
    if (preset && fields.get('orientation') === 'landscape') [width, height] = [height, width];
    return {title: title || 'Untitled report', author: '', subject: '',
      pages: [{name: 'Page 1', width, height, items: []}]};
  }
}
