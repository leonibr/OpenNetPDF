import {svg} from './scene.js';

import type {SearchMatch} from './find-text.js';
import type {TextOffsets} from './scene-model.js';

type PaintedRange = TextOffsets & {text: SVGTextElement};

function paintedRanges(outer: Element, match: SearchMatch): PaintedRange[] {
  const nodes = [...outer.querySelectorAll('text')];
  const {document, entry, offset, start, end} = match;
  if (document.kind === 'line') {
    const commands = entry.commands.filter(command => command.op === 'text');
    const text = nodes[commands.indexOf(document.command)];
    return text ? [{text, start, end}] : [];
  }

  const source = entry.textBlock?.text;
  if (!source) return [];
  const ranges = [];
  let cursor = 0;
  for (const text of nodes) {
    const content = text.textContent ?? '';
    if (!content) continue;
    const from = source.indexOf(content, cursor);
    if (from === -1) continue;
    cursor = from + content.length;
    const first = Math.max(start - offset, from);
    const last = Math.min(end - offset, cursor);
    if (first < last) ranges.push({text, start: first - from, end: last - from});
  }
  return ranges;
}

export function drawMatchHighlight(outer: Element, overlay: SVGGraphicsElement, match: SearchMatch) {
  const overlayMatrix = overlay.getScreenCTM();
  if (!overlayMatrix) return;
  const screen = overlayMatrix.inverse();
  for (const {text, start, end} of paintedRanges(outer, match)) {
    const transform = text.getScreenCTM();
    if (!transform || start < 0 || end <= start || end > text.getNumberOfChars()) continue;
    const first = text.getExtentOfChar(start), last = text.getExtentOfChar(end - 1);
    const left = Math.min(first.x, last.x), right = Math.max(first.x + first.width, last.x + last.width);
    const top = Math.min(first.y, last.y), bottom = Math.max(first.y + first.height, last.y + last.height);
    const matrix = screen.multiply(transform);
    const points = [[left, top], [right, top], [right, bottom], [left, bottom]]
      .map(([x, y]) => new DOMPoint(x, y).matrixTransform(matrix)).map(({x, y}) => x + ',' + y).join(' ');
    const mark = svg('polygon', {points, class: 'find-highlight', 'aria-hidden': 'true'});
    overlay.prepend(mark);
  }
}
