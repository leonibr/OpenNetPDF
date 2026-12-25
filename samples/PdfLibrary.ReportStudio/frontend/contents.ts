import {Component, ElementRef, inject, signal} from '@angular/core';

type ContentsFrame = {width: number; height: number; font: number; size: number; leading: number;
  maxLevel: number; color: string; leaders: boolean};
type ContentsState = {id: string; frame: ContentsFrame; fonts: [number, string][]; shown: number; overflow: number};

@Component({
  selector: 'folio-contents',
  templateUrl: './contents.html',
  host: {class: 'angular-layout', '(folio-contents-state)': 'present($event)'}
})
export class FolioContents {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<ContentsState | null>(null);

  present(event: Event) {
    this.state.set((event as CustomEvent<ContentsState | null>).detail);
  }

  protected change<K extends keyof ContentsFrame>(key: K, value: ContentsFrame[K]) {
    this.element.dispatchEvent(new CustomEvent('folio-contents-edit', {detail: {id: this.state()?.id, key, value}}));
  }

  protected number(key: 'width' | 'height' | 'size' | 'leading', input: HTMLInputElement) {
    if (!input.validity.valid || !Number.isFinite(input.valueAsNumber)) {
      input.reportValidity();
      return;
    }
    this.change(key, input.valueAsNumber);
  }
}
