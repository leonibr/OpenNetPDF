import {Component, Directive, ElementRef, inject, signal} from '@angular/core';
import type {DetailCommand, InspectorDetails, InspectorScope} from '../frontend-runtime/inspector-details';

type DetailsState = {scope: InspectorScope | null; object: InspectorDetails | null};

@Directive({
  selector: '[folioInspectorHeading]',
  host: {'(folio-inspector-heading)': 'present($event)', '[textContent]': 'heading()'}
})
export class FolioInspectorHeading {
  protected readonly heading = signal('');

  protected present(event: Event) {
    this.heading.set((event as CustomEvent<string>).detail);
  }
}

@Component({
  selector: 'folio-inspector-details',
  templateUrl: './inspector-details.html',
  host: {'(folio-inspector-details-state)': 'present($event)'}
})
export class FolioInspectorDetails {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<DetailsState>({scope: null, object: null});

  protected present(event: Event) {
    this.state.set((event as CustomEvent<DetailsState>).detail);
  }

  protected edit(id: string, command: DetailCommand) {
    this.element.dispatchEvent(new CustomEvent('folio-inspector-details-edit', {detail: {id, command}}));
  }

  protected rename(id: string, input: HTMLInputElement) {
    this.edit(id, {type: 'rename', value: input.value});
    const scope = this.state().scope;
    if (scope?.id === id && input.isConnected) input.value = scope.name;
  }

  protected opacity(id: string, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit(id, {type: 'opacity', value: input.valueAsNumber});
    const object = this.state().object;
    if (object?.id === id && input.isConnected) input.value = String(object.fill?.opacity ?? '');
  }
}
