import {Component, ElementRef, inject, signal} from '@angular/core';

type NamedStyle = {id: string; name: string};
type StyleState = {
  styles: NamedStyle[]; style: NamedStyle | null; single: boolean; mixed: boolean; canSave: boolean;
  overridden: boolean; useCount: number;
};
import type {ShapeStyleCommand as StyleCommand} from '../frontend-runtime/vector-editor';

@Component({
  selector: 'folio-shape-style',
  templateUrl: './shape-style.html',
  host: {class: 'angular-layout', '(folio-shape-style-state)': 'present($event)'}
})
export class FolioShapeStyle {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<StyleState | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<StyleState | null>).detail);
  }

  protected edit(command: StyleCommand, value?: string) {
    this.element.dispatchEvent(new CustomEvent('folio-shape-style-edit', {detail: {command, value}}));
  }

  protected rename(input: HTMLInputElement) {
    this.edit('rename', input.value);
    const style = this.state()?.style;
    if (style && input.isConnected) input.value = style.name;
  }
}
