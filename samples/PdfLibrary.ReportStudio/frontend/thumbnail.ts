import {AfterViewInit, Directive, ElementRef, inject, input, OnChanges, OnDestroy} from '@angular/core';

@Directive({selector: '[folioThumbnail]'})
export class FolioThumbnail implements AfterViewInit, OnChanges, OnDestroy {
  readonly folioThumbnail = input.required<() => SVGSVGElement>();
  readonly thumbnailRoot = input<HTMLElement>();
  readonly discardOutside = input(false);
  private readonly host = inject(ElementRef<HTMLElement>).nativeElement;
  private observer?: IntersectionObserver;
  private visible = false;
  private painted?: () => SVGSVGElement;

  ngAfterViewInit() {
    this.observer = new IntersectionObserver(([entry]) => {
      this.visible = entry.isIntersecting;
      if (!this.visible && this.discardOutside()) {
        this.host.replaceChildren();
        this.painted = undefined;
      } else {
        this.paint();
      }
    }, {root: this.thumbnailRoot() ?? this.host.closest('.nav-scroll'), rootMargin: '100px 0px'});
    this.observer.observe(this.host);
  }

  ngOnChanges() {
    this.paint();
  }

  ngOnDestroy() {
    this.observer?.disconnect();
  }

  private paint() {
    const thumbnail = this.folioThumbnail();
    if (!this.visible || this.painted === thumbnail || !this.host.isConnected) return;
    this.host.replaceChildren(thumbnail());
    this.painted = thumbnail;
  }
}
