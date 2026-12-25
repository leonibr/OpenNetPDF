import {Component, ElementRef, inject, signal} from '@angular/core';

import type {PhotoPlacementState as PlacementState} from '../frontend-runtime/photo-edit-session';
import type {Rect as Position} from '../frontend-runtime/scene-model';

@Component({
  selector: 'folio-photo-placement',
  templateUrl: './photo-placement.html',
  host: {class: 'angular-layout', '(folio-photo-placement-state)': 'present($event)'}
})
export class FolioPhotoPlacement {
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<PlacementState | null>(null);
  protected readonly fields: readonly {key: keyof Position; label: string}[] = [
    {key: 'x', label: 'Photo left (pt)'}, {key: 'y', label: 'Photo top (pt)'},
    {key: 'width', label: 'Photo width (pt)'}, {key: 'height', label: 'Photo height (pt)'}
  ];
  protected readonly error = signal('');

  present(event: Event) {
    const state = (event as CustomEvent<PlacementState | null>).detail;
    this.error.set('');
    this.state.set(state);
  }

  protected edit(key: keyof Position, input: HTMLInputElement) {
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      this.error.set(input.validationMessage || 'Enter a number.');
      return;
    }
    this.send({key, value: input.valueAsNumber});
  }

  protected toggle(enabled: boolean) { this.send({enabled}); }

  protected fill(target: 'trim' | 'bleed') { this.send({target}); }

  private send(changes: {key: keyof Position; value: number} | {enabled: boolean} | {target: 'trim' | 'bleed'}) {
    const current = this.state();
    if (current) this.host.dispatchEvent(new CustomEvent('folio-photo-placement-edit', {
      detail: {id: current.id, ...changes}
    }));
  }
}
