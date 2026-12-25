import {Directive, ElementRef, inject} from '@angular/core';
import type {EditorControlEvent} from '../frontend-runtime/editor-commands';

@Directive({
  selector: '[data-action],[data-tool]',
  host: {'(click)': 'invoke()'}
})
export class EditorControl {
  private readonly button = inject(ElementRef<HTMLButtonElement>).nativeElement;

  invoke() {
    const {action, tool} = this.button.dataset;
    this.button.dispatchEvent(new CustomEvent<EditorControlEvent>('folio-editor-control', {bubbles: true, detail: {action, tool}}));
  }
}
