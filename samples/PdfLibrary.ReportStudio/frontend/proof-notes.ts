import {afterNextRender, Component, ElementRef, inject, Injector, signal} from '@angular/core';
import {FolioIcon} from './icon';

import type {Point} from '../frontend-runtime/scene-model';
import type {NoteCommand as Command, NoteDraft as Draft, ProofNote as Note} from '../frontend-runtime/proof-notes';

type ReviewPage = {id: string; name: string; width: number; height: number; notes: Note[]};
type NotesState = {
  page: ReviewPage | null; editable: boolean; picking: boolean; maxNotes: number; maxLength: number;
};

@Component({
  selector: 'folio-proof-notes',
  imports: [FolioIcon],
  templateUrl: './proof-notes.html',
  host: {
    '(folio-proof-notes-state)': 'present($event)',
    '(folio-proof-note-select)': 'reveal($event)',
    '(folio-proof-note-position)': 'position($event)',
    '(folio-proof-note-error)': 'reject($event)'
  }
})
export class FolioProofNotes {
  private readonly injector = inject(Injector);
  private readonly element: HTMLElement = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<NotesState | null>(null);
  protected readonly draft = signal<Draft | null>(null);
  protected readonly selected = signal<string | null>(null);
  protected readonly error = signal('');

  present(event: Event) {
    const next = (event as CustomEvent<NotesState | null>).detail;
    if (!next || this.state()?.page?.id !== next.page?.id) {
      this.draft.set(null);
      this.selected.set(null);
      this.error.set('');
    }
    this.state.set(next);
  }

  reveal(event: Event) {
    const id = (event as CustomEvent<string>).detail;
    this.select(id);
    this.focusAfterRender('[data-selected-note]');
  }

  position(event: Event) {
    const point = (event as CustomEvent<Point>).detail;
    this.draft.update(draft => draft && {...draft, ...point});
    this.focusAfterRender('textarea');
  }

  reject(event: Event) {
    this.error.set((event as CustomEvent<string>).detail);
  }

  protected select(id: string) {
    this.cancel();
    this.selected.set(id);
  }

  protected start(note?: Note) {
    const page = this.state()?.page;
    if (!page) return;
    this.error.set('');
    this.draft.set(note ? {id: note.id, x: Math.min(note.x, page.width),
      y: Math.min(note.y, page.height), text: note.text} : {x: page.width / 2, y: page.height / 2, text: ''});
    this.focusAfterRender('textarea');
  }

  protected cancel() {
    if (this.state()?.picking) this.emit({type: 'cancel-pick'});
    this.draft.set(null);
    this.error.set('');
  }

  protected update(key: 'x' | 'y' | 'text', value: number | string) {
    this.draft.update(draft => draft && {...draft, [key]: value});
  }

  protected save(event: SubmitEvent) {
    event.preventDefault();
    const draft = this.draft();
    if (!draft) return;
    this.error.set('');
    this.emit({type: 'save', id: draft.id, note: draft});
    if (!this.error()) this.cancel();
  }

  private focusAfterRender(selector: string) {
    afterNextRender(() => this.element.querySelector<HTMLElement>(selector)?.focus({preventScroll: true}),
      {injector: this.injector});
  }

  protected emit(command: Command) {
    this.element.dispatchEvent(new CustomEvent('folio-proof-note-command', {detail: command}));
  }
}
