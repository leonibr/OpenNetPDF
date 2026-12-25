import {Component, computed, ElementRef, signal, viewChild} from '@angular/core';
import {FolioIcon} from './icon';

import type {PaletteCommand as Command} from '../frontend-runtime/editor-shortcuts';

@Component({
  selector: 'folio-command-palette',
  imports: [FolioIcon],
  host: {class: 'angular-layout', '(folio-command-palette-open)': 'open($event)'},
  templateUrl: './command-palette.html'
})
export class FolioCommandPalette {
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');
  private readonly search = viewChild.required<ElementRef<HTMLInputElement>>('search');
  private readonly results = viewChild.required<ElementRef<HTMLUListElement>>('results');
  private readonly commands = signal<readonly Command[]>([]);
  protected readonly query = signal('');
  private readonly activeId = signal<string | null>(null);

  protected readonly matches = computed(() => {
    const query = this.query().toLowerCase().trim();
    if (!query) return this.commands();
    const words = query.split(/\s+/);
    return this.commands().map(command => {
      const label = command.label.toLowerCase();
      const search = `${label} ${command.group} ${command.keywords}`.toLowerCase();
      const rank = label === query ? 0 : label.startsWith(query) ? 1 : words.every(word => label.includes(word)) ? 2 : 3;
      return {command, rank, matches: words.every(word => search.includes(word))};
    }).filter(result => result.matches).sort((a, b) => a.rank - b.rank).map(result => result.command);
  });
  private readonly enabled = computed(() => this.matches().filter(command => command.enabled));
  protected readonly active = computed(() => this.enabled().find(command => command.id === this.activeId()) ?? this.enabled()[0]);

  protected open(event: Event) {
    const dialog = this.dialog().nativeElement;
    if (dialog.open) return;
    this.commands.set((event as CustomEvent<readonly Command[]>).detail);
    this.filter('');
    dialog.showModal();
    this.search().nativeElement.focus();
  }

  protected filter(value: string) {
    this.query.set(value);
    this.activeId.set(null);
    this.results().nativeElement.scrollTop = 0;
  }

  protected handleKey(event: KeyboardEvent) {
    if (event.isComposing || event.altKey || event.ctrlKey || event.metaKey || event.shiftKey) return;
    if (event.key === 'Enter') {
      event.preventDefault();
      const command = this.active();
      if (command) this.run(command);
      return;
    }
    const step = event.key === 'ArrowDown' ? 1 : event.key === 'ArrowUp' ? -1 : 0;
    const commands = this.enabled();
    if (!step || !commands.length) return;
    event.preventDefault();
    const index = commands.findIndex(command => command.id === this.active()?.id);
    const next = commands[(index + step + commands.length) % commands.length];
    this.activeId.set(next.id);
    const list = this.results().nativeElement;
    list.querySelector(`#command-${CSS.escape(next.id)}`)?.scrollIntoView({block: 'nearest'});
  }

  protected run(command: Command) {
    if (!command.enabled) return;
    this.close();
    command.run();
  }

  protected close() { this.dialog().nativeElement.close(); }
}
