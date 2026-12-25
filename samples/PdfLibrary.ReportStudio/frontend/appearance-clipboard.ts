import {Component, signal} from '@angular/core';
import {EditorControl} from './editor-control';

import type {AppearanceState} from '../frontend-runtime/appearance-clipboard';

@Component({
  selector: 'folio-appearance-clipboard',
  imports: [EditorControl],
  host: {class: 'angular-layout', '(folio-appearance-state)': 'present($event)'},
  template: `
    @if (state(); as current) {
      <section class="property-group button-row appearance-clipboard" aria-label="Appearance" data-command-group="Appearance">
        <button type="button" data-action="copy-appearance" [disabled]="!current.canCopy"
          aria-keyshortcuts="Control+Alt+C Meta+Alt+C" title="Copy appearance (Ctrl+Alt+C or ⌘⌥C)">Copy appearance</button>
        <button type="button" data-action="paste-appearance" [disabled]="current.targets === 0"
          aria-keyshortcuts="Control+Alt+V Meta+Alt+V" title="Paste appearance (Ctrl+Alt+V or ⌘⌥V)">Paste appearance</button>
      </section>
    }
  `
})
export class FolioAppearanceClipboard {
  protected readonly state = signal<AppearanceState | null>(null);

  protected present(event: Event) {
    this.state.set((event as CustomEvent<AppearanceState | null>).detail);
  }
}
