import {fitPdfPage} from './pdf-text-placement.js';
import type {ProofPlacements} from './proof-model.js';
import type {ScenePage} from './scene-model.js';
import {svg} from './scene.js';
import {maxReportPages} from './template-pagination.js';

type ReferenceSource = Parameters<NonNullable<ProofPlacements['placeReference']>>[0];
export type PdfReferenceState = {label: string; shown: boolean; opacity: number};
type PdfReference = PdfReferenceState & Pick<ReferenceSource, 'width' | 'height' | 'index'> & {
  url: string; file: File; size: number;
};
export type PdfReferenceCommand =
  {type: 'toggle' | 'remove' | 'open-source' | 'sample-color'} | {type: 'opacity'; value: number};

const maxReferenceBytes = 20_000_000;

export function createTracingPage({width, height, index}: ReferenceSource, pageCount: number) {
  if (pageCount >= maxReportPages) throw Error('The report already has ' + maxReportPages + ' pages.');
  if (![width, height].every(size => Number.isFinite(size) && size >= 72 && size <= 2880))
    throw Error('Tracing pages must be between 72 and 2,880 points on each side.');
  return {id: crypto.randomUUID(), name: 'PDF page ' + (index + 1),
    width: Math.round(width), height: Math.round(height), items: []};
}

export class PdfReferences {
  private readonly pages = new Map<string, PdfReference>();

  get size() { return this.pages.size; }

  get(id: string | undefined) {
    return id ? this.pages.get(id) : undefined;
  }

  replace(id: string, file: File, {blob, index, width, height}: ReferenceSource) {
    const previous = this.pages.get(id);
    const total = [...this.pages.values()].reduce((size, entry) => size + entry.size, 0);
    if (total - (previous?.size ?? 0) + blob.size > maxReferenceBytes)
      throw Error('The reference limit is 20 MB. Remove another page reference or reduce the PDF viewer zoom.');
    const reference: PdfReference = {
      url: URL.createObjectURL(blob), label: file.name + ' · Page ' + (index + 1), file, index,
      width, height, size: blob.size, shown: true, opacity: previous?.opacity ?? 45
    };
    this.remove(id);
    this.pages.set(id, reference);
  }

  remove(id: string) {
    const reference = this.pages.get(id);
    if (!reference) return;
    URL.revokeObjectURL(reference.url);
    this.pages.delete(id);
  }

  retain(ids: ReadonlySet<string | undefined>) {
    for (const id of this.pages.keys()) if (!ids.has(id)) this.remove(id);
  }

  clear() {
    for (const id of this.pages.keys()) this.remove(id);
  }

  paint(owner: ScenePage, root: SVGSVGElement, before: Element | null) {
    const image = root.querySelector('.pdf-reference-overlay');
    const reference = this.get(owner.id);
    if (!reference?.shown) {
      image?.remove();
      return;
    }
    if (image?.getAttribute('href') === reference.url) {
      image.setAttribute('opacity', String(reference.opacity / 100));
      return;
    }
    image?.remove();
    const {x, y, width, height} = fitPdfPage(owner, reference);
    root.insertBefore(svg('image', {
      class: 'pdf-reference-overlay', href: reference.url, x, y, width, height, opacity: reference.opacity / 100,
      preserveAspectRatio: 'none', 'pointer-events': 'none', 'aria-hidden': 'true'
    }), before);
  }
}
