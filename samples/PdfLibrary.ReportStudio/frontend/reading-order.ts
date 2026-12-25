import {Component, computed, ElementRef, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {ReadingOrderRequest as Connection, ReadingOrderTag as Tag} from '../frontend-runtime/reading-order-editor';
import type {ReadingRole as Role} from '../frontend-runtime/reading-order';

type DropPosition = {id: string; after: boolean};

@Component({
  selector: 'folio-reading-order',
  imports: [FolioIcon],
  templateUrl: './reading-order.html',
  host: {class: 'angular-layout', '(folio-reading-order-open)': 'open($event)'}
})
export class FolioReadingOrder {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly connection = signal<Connection | null>(null);
  protected readonly language = signal('en');
  protected readonly tags = signal<Tag[]>([]);
  protected readonly status = signal('');
  private draggedId: string | null = null;
  protected readonly dropPosition = signal<DropPosition | null>(null);
  protected readonly labels = computed(() => new Map(this.connection()?.layers.map(layer => [layer.id, layer.name])));
  protected readonly tableLayers = computed(() => new Set(this.connection()?.layers.filter(layer => layer.table).map(layer => layer.id)));
  protected readonly available = computed(() => {
    const included = new Set(this.tags().map(tag => tag.id));
    return this.connection()?.layers.filter(layer => !included.has(layer.id)) ?? [];
  });
  protected readonly roles: {key: Role; label: string}[] = [
    {key: 'P', label: 'Paragraph'}, {key: 'H1', label: 'Heading 1'}, {key: 'H2', label: 'Heading 2'},
    {key: 'H3', label: 'Heading 3'}, {key: 'Caption', label: 'Caption'}, {key: 'Figure', label: 'Figure'},
    {key: 'Table', label: 'Table'}, {key: 'Artifact', label: 'Decorative'}
  ];

  open(event: Event) {
    const connection = (event as CustomEvent<Connection>).detail;
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.connection.set(connection);
    this.language.set(connection.language);
    this.tags.set(connection.tags);
    this.status.set('');
    this.finishDrag();
    dialog.showModal();
  }

  protected add(id: string) {
    const layer = this.available().find(entry => entry.id === id);
    if (layer) this.tags.update(tags => [...tags, {id: layer.id, role: layer.suggestedRole}]);
    this.status.set('');
  }

  protected updateRole(id: string, value: string) {
    const role = this.roles.find(option => option.key === value)?.key;
    if (role) this.tags.update(tags => tags.map(tag => tag.id === id ? {...tag, role} : tag));
    this.status.set('');
  }

  protected updateAlt(id: string, alt: string) {
    this.tags.update(tags => tags.map(tag => tag.id === id ? {...tag, alt} : tag));
    this.status.set('');
  }

  protected move(index: number, distance: number) {
    this.tags.update(tags => {
      const destination = index + distance;
      if (destination < 0 || destination >= tags.length) return tags;
      const ordered = tags.slice();
      [ordered[index], ordered[destination]] = [ordered[destination], ordered[index]];
      return ordered;
    });
  }

  protected startDrag(event: DragEvent, id: string) {
    if (!event.dataTransfer) return;
    this.draggedId = id;
    this.status.set('');
    event.dataTransfer.effectAllowed = 'move';
    event.dataTransfer.setData('text/plain', this.labels().get(id) ?? '');
  }

  protected dragOver(event: DragEvent) {
    if (this.draggedId === null) return;
    event.preventDefault();
    const position = this.positionAt(event);
    if (event.dataTransfer) event.dataTransfer.dropEffect = position ? 'move' : 'none';
    const previous = this.dropPosition();
    if (previous?.id !== position?.id || previous?.after !== position?.after) this.dropPosition.set(position);
  }

  protected leaveList(event: DragEvent) {
    if (!(event.relatedTarget instanceof Node) || !(event.currentTarget instanceof Node)
      || !event.currentTarget.contains(event.relatedTarget)) this.dropPosition.set(null);
  }

  protected drop(event: DragEvent) {
    const id = this.draggedId;
    if (id === null) return;
    event.preventDefault();
    const position = this.positionAt(event);
    this.finishDrag();
    if (!position) return;
    const entries = this.tags();
    const source = entries.findIndex(tag => tag.id === id);
    const target = entries.findIndex(tag => tag.id === position.id);
    if (source < 0 || target < 0) return;
    const index = target + Number(position.after) - Number(target > source);
    if (index === source) return;
    const reordered = entries.slice();
    const [moved] = reordered.splice(source, 1);
    reordered.splice(index, 0, moved);
    this.tags.set(reordered);
    this.status.set(this.labels().get(id) + ' moved to position ' + (index + 1) + '.');
  }

  protected finishDrag() {
    this.draggedId = null;
    this.dropPosition.set(null);
  }

  private positionAt(event: DragEvent): DropPosition | null {
    const row = event.target instanceof Element ? event.target.closest<HTMLElement>('[data-layer-id]') : null;
    const id = row?.dataset['layerId'];
    if (!row || !id || id === this.draggedId) return null;
    const {top, height} = row.getBoundingClientRect();
    return {id, after: event.clientY >= top + height / 2};
  }

  protected remove(id: string) {
    this.tags.update(tags => tags.filter(tag => tag.id !== id));
    this.status.set('');
  }

  protected close() { this.dialog().nativeElement.close(); }

  protected apply(event: Event) {
    event.preventDefault();
    try {
      this.connection()?.apply(this.language().trim(), this.tags().map(({id, role, alt}) =>
        ({id, role, ...(role === 'Figure' ? {alt: alt?.trim()} : {})})));
      this.close();
    } catch (error) { this.status.set(error instanceof Error ? error.message : String(error)); }
  }
}
