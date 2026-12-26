import {Directive, effect, ElementRef, inject, input} from '@angular/core';

@Directive({selector: '[folioSvgPreview]'})
export class FolioSvgPreview {
  readonly folioSvgPreview = input.required<SVGSVGElement>();
  readonly previewPadding = input<number | null>(null);
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;

  constructor() {
    effect(() => {
      const preview = this.folioSvgPreview();
      const padding = this.previewPadding();
      this.host.replaceChildren(preview);
      if (padding == null || typeof preview.getBBox !== 'function') return;
      const {x, y, width, height} = preview.getBBox();
      if (width && height)
        preview.setAttribute('viewBox', [x - padding, y - padding, width + 2 * padding, height + 2 * padding].join(' '));
    });
  }
}
