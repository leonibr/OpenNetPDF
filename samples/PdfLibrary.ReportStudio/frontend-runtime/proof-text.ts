import type {PDFDocumentProxy, PDFPageProxy, TextContent} from 'pdfjs-dist/types/src/display/api.js';
import type {TextOffsets} from './scene-model.js';
import {textMatches} from './text-matching.js';

export type ProofMatch = TextOffsets & {index: number};
type TextPiece = TextOffsets & {item: number; offset: number};
export type ProofText = {content: TextContent; text: string; pieces: TextPiece[]};
export type TextSnapshot = {document: PDFDocumentProxy; text: Map<number, Promise<ProofText>>};

export function proofPageText(snapshot: TextSnapshot, index: number, page?: PDFPageProxy) {
  const cached = snapshot.text.get(index);
  if (cached) return cached;
  const content = (page ? Promise.resolve(page) : snapshot.document.getPage(index + 1))
    .then(proxy => proxy.getTextContent({includeMarkedContent: true})).then(content => {
      let text = '', itemIndex = 0;
      const pieces: TextPiece[] = [];
      function space() {
        if (text && !text.endsWith(' ')) text += ' ';
      }
      for (const item of content.items) {
        if (!('str' in item)) continue;
        for (const match of item.str.matchAll(/\s+|\S+/gu)) {
          if (/^\s/u.test(match[0])) space();
          else {
            const start = text.length;
            text += match[0];
            pieces.push({start, end: text.length, item: itemIndex, offset: match.index});
          }
        }
        if (item.hasEOL) space();
        itemIndex++;
      }
      return {content, text, pieces};
    });
  snapshot.text.set(index, content);
  return content;
}

export async function findProofText(snapshot: TextSnapshot, query: string, isCurrent: () => boolean): Promise<ProofMatch[]> {
  const matches: ProofMatch[] = [];
  for (let index = 0; index < snapshot.document.numPages; index++) {
    if (!isCurrent()) return [];
    const {text} = await proofPageText(snapshot, index);
    for (const match of textMatches(text, query, {matchCase: false, wholeWords: false}))
      matches.push({...match, index});
  }
  return matches;
}

export function highlightProofText(match: ProofMatch, proofText: ProofText, divs: readonly HTMLElement[], overlay: HTMLElement) {
  const offsets = new Map<number, [number, number]>();
  for (const piece of proofText.pieces) {
    if (piece.start >= match.end) break;
    if (piece.end <= match.start) continue;
    const start = piece.offset + Math.max(match.start, piece.start) - piece.start;
    const end = piece.offset + Math.min(match.end, piece.end) - piece.start;
    const prior = offsets.get(piece.item);
    offsets.set(piece.item, [prior?.[0] ?? start, end]);
  }
  const rects: DOMRect[] = [];
  for (const [item, [start, end]] of offsets) {
    const node = divs[item]?.firstChild;
    if (!(node instanceof Text) || end > node.length) continue;
    const range = overlay.ownerDocument.createRange();
    range.setStart(node, start);
    range.setEnd(node, end);
    rects.push(...range.getClientRects());
  }
  return paintProofRects(rects, overlay, 'proof-match');
}

export function paintProofRects(rects: Iterable<Pick<DOMRectReadOnly, 'left' | 'top' | 'right' | 'bottom'>>, overlay: HTMLElement, className: string) {
  const bounds = overlay.getBoundingClientRect();
  const marks = [];
  for (const rect of rects) {
    const left = Math.max(0, rect.left - bounds.left), top = Math.max(0, rect.top - bounds.top);
    const right = Math.min(bounds.width, rect.right - bounds.left);
    const bottom = Math.min(bounds.height, rect.bottom - bounds.top);
    if (right <= left || bottom <= top) continue;
    const mark = overlay.ownerDocument.createElement('span');
    mark.className = className;
    mark.style.left = left + 'px';
    mark.style.top = top + 'px';
    mark.style.width = right - left + 'px';
    mark.style.height = bottom - top + 'px';
    marks.push(mark);
  }
  return marks;
}
