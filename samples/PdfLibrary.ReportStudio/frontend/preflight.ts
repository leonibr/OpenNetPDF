import {Component, computed, ElementRef, inject, signal} from '@angular/core';
import {FolioIcon} from './icon';

import type {PreflightAction, PreflightReview} from '../frontend-runtime/editor-output';
import type {IssueKind} from '../frontend-runtime/report-output';

const categories = [
  {kind: 'layout', label: 'Layout'},
  {kind: 'data', label: 'Data'},
  {kind: 'links', label: 'Links'},
  {kind: 'report', label: 'Report'}
] as const;

@Component({
  selector: 'folio-preflight',
  imports: [FolioIcon],
  templateUrl: './preflight.html',
  host: {'(folio-preflight-open)': 'show($event)'}
})
export class FolioPreflight {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly review = signal<PreflightReview>({mode: 'check', issues: [], canExport: false});
  protected readonly filter = signal<IssueKind | 'all'>('all');
  protected readonly groups = computed(() => {
    const issues = this.review().issues;
    return categories.map(category => ({...category, count: issues.filter(issue => issue.kind === category.kind).length}))
      .filter(group => group.count > 0);
  });
  protected readonly results = computed(() => {
    const filter = this.filter();
    const issues = this.review().issues;
    return filter === 'all' ? issues : issues.filter(issue => issue.kind === filter);
  });
  protected readonly onlyOverset = computed(() => !!this.review().issues.length &&
    this.review().issues.every(issue => issue.kind === 'layout' && !issue.warning));

  show(event: Event) {
    this.review.set((event as CustomEvent<PreflightReview>).detail);
    this.filter.set('all');
    const dialog = this.element.querySelector('dialog');
    if (dialog && !dialog.open) {
      dialog.returnValue = '';
      dialog.showModal();
    }
  }

  protected locate(dialog: HTMLDialogElement, id: number) {
    dialog.close();
    this.emit('locate', id);
  }

  protected export(dialog: HTMLDialogElement) {
    if (!this.review().canExport) return;
    dialog.close();
    this.emit('export');
  }

  private emit(action: 'locate' | 'export', id?: number) {
    this.element.dispatchEvent(new CustomEvent<PreflightAction>('folio-preflight-action', {detail: {action, id}}));
  }
}
