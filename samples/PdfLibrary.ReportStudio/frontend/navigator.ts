import {ChangeDetectorRef, Component, ElementRef, inject, signal} from '@angular/core';
import {EditorControl} from './editor-control';
import {FolioIcon} from './icon';
import {FolioThumbnail} from './thumbnail';
import {FolioProjectFile} from './project-file';

import type {NavigatorCommand, NavigatorState, NavigatorTab} from '../frontend-runtime/navigator';

@Component({
  selector: 'aside[folioNavigator]',
  imports: [EditorControl, FolioIcon, FolioThumbnail, FolioProjectFile],
  templateUrl: './navigator.html',
  host: {'(folio-navigator-state)': 'present($event)'}
})
export class FolioNavigator {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  private readonly changeDetector = inject(ChangeDetectorRef);
  protected readonly state = signal<NavigatorState>({
    tab: 'pages', cards: [], bookmarks: [], layers: [],
    footer: {label: '+ Add page', disabled: true, hidden: false, organize: false, importDisabled: true, contents: false}
  });
  protected readonly tabs: {id: NavigatorTab; label: string}[] = [
    {id: 'pages', label: 'Pages'}, {id: 'layers', label: 'Layers'},
    {id: 'masters', label: 'Masters'}, {id: 'outline', label: 'Outline'}
  ];

  present(event: Event) {
    const previous = this.state(), next = (event as CustomEvent<NavigatorState>).detail;
    this.state.set(next);
    // The drawing engine may restore keyboard focus to a reordered row before the interaction returns.
    this.changeDetector.detectChanges();
    if (next.tab === 'pages' && (previous.tab !== 'pages' ||
        previous.cards.find(card => card.current)?.id !== next.cards.find(card => card.current)?.id)) {
      this.element.querySelector('.page-choice[aria-current="true"]')?.scrollIntoView({block: 'nearest'});
    }
  }

  protected invoke(detail: NavigatorCommand) {
    this.element.dispatchEvent(new CustomEvent<NavigatorCommand>('folio-navigator-command', {bubbles: true, detail}));
  }
}
