import {afterNextRender, Component, computed, ElementRef, inject, Injector, signal, viewChild} from '@angular/core';
import {dropPages, pageFlowEdits, samePageOrder, stepPages} from '../frontend-runtime/page-order';
import type {PageOrganizerSession} from '../frontend-runtime/page-authoring';
import {FolioIcon} from './icon';
import {FolioThumbnail} from './thumbnail';

type Page = PageOrganizerSession['pages'][number];
type SelectionKeys = Partial<Pick<MouseEvent, 'shiftKey' | 'ctrlKey' | 'metaKey'>>;
type DropTarget = {id: string; after: boolean};

@Component({
  selector: 'folio-page-organizer',
  imports: [FolioIcon, FolioThumbnail],
  templateUrl: './page-organizer.html',
  host: {class: 'angular-layout', '(folio-page-organizer-open)': 'open($event)'}
})
export class FolioPageOrganizer {
  private readonly injector = inject(Injector);
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly list = viewChild.required<ElementRef<HTMLDivElement>>('list');
  private readonly session = signal<PageOrganizerSession | null>(null);
  private readonly arranged = signal<Page[][]>([]);
  private readonly selected = signal<ReadonlySet<string>>(new Set());
  protected readonly focused = signal('');
  protected readonly reflow = signal(false);
  protected readonly drop = signal<DropTarget | null>(null);
  private anchor = '';
  private dragged: ReadonlySet<string> | null = null;

  protected readonly title = computed(() => this.session()?.title ?? '');
  protected readonly active = computed(() => this.session()?.active ?? '');
  protected readonly width = computed(() => Math.min(1230, Math.max(660, this.pages().length * 205 + 25)) + 'px');
  protected readonly pages = computed(() => this.arranged().at(-1) ?? []);
  private readonly flows = computed(() => pageFlowEdits(this.pages()));
  protected readonly flowNote = computed(() => {
    const {stories, tables} = this.flows();
    const reversed = [
      stories.length && stories.length + (stories.length === 1 ? ' text story' : ' text stories'),
      tables.length && tables.length + (tables.length === 1 ? ' table' : ' tables')
    ].filter(Boolean);
    return reversed.length ? 'Continuation frames appear before earlier frames in ' + reversed.join(' and ') + '.' : '';
  });
  protected readonly cards = computed(() => {
    const session = this.session();
    if (!session) return [];
    return session.preview(this.pages(), this.reflow() && !!this.flowNote()).map(page => {
      const fit = Math.min(160 / page.width, 190 / page.height);
      return {...page, artworkWidth: page.width * fit + 'px', artworkHeight: page.height * fit + 'px'};
    });
  });
  protected readonly count = computed(() => {
    const count = this.pages().length;
    return this.selected().size + ' selected · ' + count + (count === 1 ? ' page' : ' pages');
  });
  protected readonly earlier = computed(() => stepPages(this.pages(), this.selected(), -1));
  protected readonly later = computed(() => stepPages(this.pages(), this.selected(), 1));
  protected readonly canUndo = computed(() => this.arranged().length > 1);
  protected readonly canApply = computed(() => {
    const session = this.session();
    return !!session && (!samePageOrder(session.pages, this.pages()) || (!!this.flowNote() && this.reflow()));
  });
  protected readonly samePageOrder = samePageOrder;

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    const session = (event as CustomEvent<PageOrganizerSession>).detail;
    if (dialog.open || !session.pages.length) return;
    this.session.set(session);
    this.arranged.set([session.pages]);
    this.reflow.set(false);
    this.select(session.active);
    dialog.showModal();
    this.focusAfterRender(session.active, true, true);
  }

  protected onClose() {
    if (this.dialog().nativeElement.open) return;
    this.endDrag();
    this.session.set(null);
    this.arranged.set([]);
    this.selected.set(new Set());
  }

  protected apply() {
    const session = this.session();
    if (!session || !this.canApply()) return;
    session.apply(this.pages(), this.reflow() && !!this.flowNote());
    this.dialog().nativeElement.close();
  }

  protected isSelected(id: string) {
    return this.selected().has(id);
  }

  protected select(id: string, {shiftKey, ctrlKey, metaKey}: SelectionKeys = {}) {
    if (shiftKey) {
      const pages = this.pages();
      const from = pages.findIndex(page => page.id === this.anchor);
      const to = pages.findIndex(page => page.id === id);
      this.selected.set(new Set(pages.slice(Math.min(from, to), Math.max(from, to) + 1).map(page => page.id)));
    } else if (ctrlKey || metaKey) {
      const next = new Set(this.selected());
      if (next.has(id)) next.delete(id);
      else next.add(id);
      this.selected.set(next);
      this.anchor = id;
    } else {
      this.selected.set(new Set([id]));
      this.anchor = id;
    }
    this.focused.set(id);
  }

  protected move(next: Page[], focus = false) {
    if (samePageOrder(next, this.pages())) return;
    this.arranged.update(history => [...history, next]);
    this.focusAfterRender(this.focused(), focus, true);
  }

  protected undo(focus = false) {
    if (!this.canUndo()) return;
    this.arranged.update(history => history.slice(0, -1));
    if (focus) this.focusAfterRender(this.focused(), true, false);
  }

  protected beginDrag(event: DragEvent, id: string) {
    if (!event.dataTransfer) return;
    if (!this.isSelected(id)) this.select(id);
    this.dragged = this.selected();
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData('text/plain', this.pages().filter(page => this.dragged?.has(page.id)).map(page => page.name).join(', '));
  }

  protected endDrag() {
    this.drop.set(null);
    this.dragged = null;
  }

  protected leaveList(event: DragEvent, list: HTMLElement) {
    if (!(event.relatedTarget instanceof Node) || !list.contains(event.relatedTarget)) this.drop.set(null);
  }

  protected showDrop(event: DragEvent, button: HTMLButtonElement, id: string) {
    if (!this.dragged || this.dragged.has(id) || !event.dataTransfer) {
      this.drop.set(null);
      return;
    }
    event.preventDefault();
    event.dataTransfer.dropEffect = 'move';
    this.drop.set({id, after: this.afterCenter(event, button)});
  }

  protected finishDrop(event: DragEvent, button: HTMLButtonElement, id: string) {
    if (!this.dragged) return;
    event.preventDefault();
    const pages = this.pages();
    const target = pages.find(page => page.id === id);
    const next = target && dropPages(pages, this.dragged, target, this.afterCenter(event, button));
    this.endDrag();
    if (next) this.move(next, true);
  }

  private afterCenter(event: DragEvent, button: HTMLButtonElement) {
    const bounds = button.getBoundingClientRect();
    const rightHalf = event.clientX >= bounds.left + bounds.width / 2;
    return getComputedStyle(button).direction === 'rtl' ? !rightHalf : rightHalf;
  }

  protected keydown(event: KeyboardEvent) {
    const list = this.list().nativeElement;
    const inList = event.target instanceof Node && list.contains(event.target);
    const key = event.key.toLowerCase();
    const shortcut = event.ctrlKey || event.metaKey;
    if (key === 'z' && shortcut && !event.shiftKey) {
      event.preventDefault();
      this.undo(inList);
    } else if (key === 'a' && shortcut && inList) {
      event.preventDefault();
      this.selected.set(new Set(this.pages().map(page => page.id)));
    } else if (key === 'arrowleft' || key === 'arrowright') {
      if (!event.altKey && !inList) return;
      event.preventDefault();
      if (event.altKey) this.move(key === 'arrowleft' ? this.earlier() : this.later(), true);
      else this.focusPage(key === 'arrowleft' ? -1 : 1, event.shiftKey);
    } else if ((key === 'arrowup' || key === 'arrowdown') && inList) {
      event.preventDefault();
      const columns = getComputedStyle(list).gridTemplateColumns.split(' ').length;
      this.focusPage(key === 'arrowup' ? -columns : columns, event.shiftKey);
    }
  }

  private focusPage(step: number, extend: boolean) {
    const pages = this.pages();
    const index = pages.findIndex(page => page.id === this.focused());
    const candidate = pages[Math.max(0, Math.min(index + step, pages.length - 1))];
    if (!candidate) return;
    if (extend) this.select(candidate.id, {shiftKey: true});
    this.card(candidate.id)?.focus();
  }

  private focusAfterRender(id: string, focus: boolean, scroll: boolean) {
    const session = this.session();
    afterNextRender(() => {
      if (session !== this.session() || !this.dialog().nativeElement.open) return;
      const card = this.card(id);
      if (focus) card?.focus({preventScroll: true});
      if (scroll) card?.scrollIntoView({block: 'nearest', inline: 'nearest'});
    }, {injector: this.injector});
  }

  private card(id: string) {
    return this.list().nativeElement.querySelector<HTMLButtonElement>('button[data-page-id="' + CSS.escape(id) + '"]');
  }
}
