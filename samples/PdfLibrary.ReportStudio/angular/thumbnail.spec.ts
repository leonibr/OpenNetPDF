import {Component} from '@angular/core';
import {TestBed} from '@angular/core/testing';
import {afterEach, describe, expect, it, vi} from 'vitest';
import {FolioThumbnail} from './thumbnail';

@Component({
  imports: [FolioThumbnail],
  template: '<div #scroller><span [folioThumbnail]="paint" [thumbnailRoot]="scroller" [discardOutside]="true"></span></div>'
})
class ThumbnailHost {
  readonly paint = vi.fn(() => document.createElementNS('http://www.w3.org/2000/svg', 'svg'));
}

afterEach(() => vi.unstubAllGlobals());

describe('Deferred thumbnail', () => {
  it('paints on approach and releases the SVG after scrolling away', () => {
    let intersection!: (visible: boolean) => void;
    const observe = vi.fn(), disconnect = vi.fn();
    let root: Element | Document | null | undefined;
    vi.stubGlobal('IntersectionObserver', class {
      constructor(callback: IntersectionObserverCallback, options: IntersectionObserverInit) {
        root = options.root;
        intersection = visible => callback([{isIntersecting: visible} as IntersectionObserverEntry], this as unknown as IntersectionObserver);
      }
      observe = observe;
      disconnect = disconnect;
    });
    const fixture = TestBed.createComponent(ThumbnailHost);
    fixture.detectChanges();
    const host: HTMLElement = fixture.nativeElement;
    const paint = fixture.componentInstance.paint;
    expect(root).toBe(host.querySelector('div'));
    expect(observe).toHaveBeenCalledWith(host.querySelector('span'));
    expect(paint).not.toHaveBeenCalled();

    intersection(true);
    expect(host.querySelectorAll('svg')).toHaveLength(1);
    expect(paint).toHaveBeenCalledOnce();
    intersection(false);
    expect(host.querySelector('svg')).toBeNull();
    intersection(true);
    expect(paint).toHaveBeenCalledTimes(2);
    fixture.destroy();
    expect(disconnect).toHaveBeenCalledOnce();
  });
});
