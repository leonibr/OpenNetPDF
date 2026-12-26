import type {PageViewport} from 'pdfjs-dist';
import type {PDFOperatorList} from 'pdfjs-dist/types/src/display/api.js';
import type {Point, Size} from './scene-model.js';
import type {StrokePattern, VectorShape, VectorStroke} from './vector-model.js';
import {normalizePaintColor} from './paint-colors.js';
import {readSvgPath, strokeCaps, strokeJoins} from './vectors.js';

// PDF.js 6.5 batches geometry into a Float32Array of DrawOPS inside constructPath.
const move = 0, line = 1, cubic = 2, quadratic = 3, close = 4;
const arity = [2, 2, 6, 4, 0];

type RecoveredVector = Omit<VectorShape, 'color' | 'stroke'> & {color: string | null; stroke: VectorStroke | null};
export type PdfSourceVectors = Size & {vectors: RecoveredVector[]; skipped: number};
type PaintState = {
  matrix: DOMMatrixReadOnly; fill: string | null; stroke: string | null;
  opacity: number; strokeOpacity: number; width: number; cap: number; join: number;
  dash: number[]; phase: number; clip: boolean; composite: boolean; mask: boolean; group: boolean;
};

function number(value: unknown): number {
  return typeof value === 'number' ? value : NaN;
}

function transform(value: unknown): DOMMatrixReadOnly {
  if (!Array.isArray(value) || !(value.length === 6 || value.length === 16) || !value.every(Number.isFinite))
    throw Error('This PDF page contains an invalid vector transform.');
  return new DOMMatrixReadOnly(value);
}

function setDash(state: PaintState, args: unknown) {
  if (!Array.isArray(args) || !Array.isArray(args[0]) || !args[0].every(Number.isFinite)) {
    state.dash = [];
    state.phase = NaN;
    return;
  }
  state.dash = args[0];
  state.phase = number(args[1]);
}

function pathPoints(data: unknown, matrix: DOMMatrixReadOnly, shouldClose: boolean, viewport: Size) {
  if (!(data instanceof Float32Array) || data[0] !== move || data.length > 3600) return null;
  let last: Point | undefined, closed = false;
  const commands = [];
  for (let index = 0; index < data.length;) {
    const code = data[index++];
    const count = arity[code];
    if (count === undefined || index + count > data.length || closed || (code === move && commands.length)) return null;
    const points: Point[] = [];
    for (let end = index + count; index < end; index += 2) {
      const point = matrix.transformPoint({x: data[index], y: data[index + 1]});
      if (![point.x, point.y].every(Number.isFinite) || Math.abs(point.x) > 100_000 || Math.abs(point.y) > 100_000)
        return null;
      points.push(point);
    }
    if (code === close) {
      if (index !== data.length) return null;
      closed = true;
      break;
    }
    if (code === quadratic) {
      if (!last) return null;
      const [control, end] = points;
      points.splice(0, 1,
        {x: (last.x + 2 * control.x) / 3, y: (last.y + 2 * control.y) / 3},
        {x: (end.x + 2 * control.x) / 3, y: (end.y + 2 * control.y) / 3});
    }
    last = points.at(-1);
    if (!last) return null;
    // Skip geometry that would change when transplanted because the PDF cropped its path.
    if (last.x < -.01 || last.y < -.01 || last.x > viewport.width + .01 || last.y > viewport.height + .01)
      return null;
    const type = code === move ? 'M' : code === line ? 'L' : 'C';
    commands.push(type + points.flatMap(({x,y}) => [x,y]).join(' '));
  }
  closed ||= shouldClose;
  if (closed) commands.push('Z');
  const points = readSvgPath(commands.join(' '), 512, closed);
  return points ? {points, closed} : null;
}

function strokeFor(state: PaintState): VectorStroke | null {
  const {matrix, width, stroke, cap, join, dash, phase, strokeOpacity} = state;
  const h = Math.hypot(matrix.a,matrix.b), v = Math.hypot(matrix.c,matrix.d);
  if (!(h > 0) || Math.abs(h - v) > 1e-5 * h || Math.abs(matrix.a * matrix.c + matrix.b * matrix.d) > 1e-5 * h * h
    || !stroke || !strokeCaps[cap] || !strokeJoins[join] || !(width > 0) || !Number.isFinite(strokeOpacity)) return null;
  const near = (actual: number, expected: number) => Math.abs(actual - expected) < .00001;
  let pattern: StrokePattern = 'solid';
  if (dash.length) {
    if (dash.length !== 2 || phase !== 0) return null;
    if (near(dash[0],4*width) && near(dash[1],2.5*width)) pattern = 'dashed';
    else if (near(dash[0],.25*width) && near(dash[1],2.25*width)) pattern = 'dotted';
    else return null;
  }
  return {color:stroke, width:width*h, opacity:strokeOpacity, cap:strokeCaps[cap], join:strokeJoins[join], pattern};
}

export function pdfPageVectors(list: PDFOperatorList, viewport: PageViewport, ops: typeof import('pdfjs-dist').OPS): PdfSourceVectors {
  const fillOps = new Set([ops.fill, ops.fillStroke, ops.closeFillStroke]);
  const strokeOps = new Set([ops.stroke, ops.closeStroke, ops.fillStroke, ops.closeFillStroke]);
  const unsupported = new Set([ops.eoFill, ops.eoFillStroke, ops.closeEOFillStroke]);
  const vectors: RecoveredVector[] = [], saved: PaintState[] = [], marked: boolean[] = [];
  let skipped = 0, hidden = false;
  let state: PaintState = {matrix:new DOMMatrixReadOnly(viewport.transform), fill:'#000000', stroke:'#000000',
    opacity:1, strokeOpacity:1, width:1, cap:0, join:0, dash:[], phase:0, clip:false, composite:false, mask:false, group:false};

  for (const [index, operation] of list.fnArray.entries()) {
    const args: unknown[] = list.argsArray[index] ?? [];
    switch (operation) {
      case ops.save: saved.push({...state}); break;
      case ops.restore: state = saved.pop() ?? state; break;
      case ops.transform: state.matrix = state.matrix.multiply(transform(args)); break;
      case ops.paintFormXObjectBegin:
        saved.push({...state});
        if (args[1]) state.clip = true;
        if (args[0]) state.matrix = state.matrix.multiply(transform(args[0]));
        break;
      case ops.paintFormXObjectEnd:
      case ops.endGroup: state = saved.pop() ?? state; break;
      case ops.beginGroup:
        saved.push({...state});
        state.group = true;
        break;
      case ops.beginMarkedContent:
      case ops.beginMarkedContentProps: marked.push(hidden); hidden ||= args[0] === 'OC'; break;
      case ops.endMarkedContent: hidden = marked.pop() ?? false; break;
      case ops.clip:
      case ops.eoClip: state.clip = true; break;
      case ops.setFillRGBColor: state.fill = typeof args[0] === 'string' ? normalizePaintColor(args[0]) : null; break;
      case ops.setStrokeRGBColor: state.stroke = typeof args[0] === 'string' ? normalizePaintColor(args[0]) : null; break;
      case ops.setFillColor:
      case ops.setFillColorN:
      case ops.setFillTransparent: state.fill = null; break;
      case ops.setStrokeColor:
      case ops.setStrokeColorN:
      case ops.setStrokeTransparent: state.stroke = null; break;
      case ops.setLineWidth: state.width = number(args[0]); break;
      case ops.setLineCap: state.cap = number(args[0]); break;
      case ops.setLineJoin: state.join = number(args[0]); break;
      case ops.setDash: setDash(state, args); break;
      case ops.setGState:
        for (const entry of Array.isArray(args[0]) ? args[0] as unknown[] : []) {
          if (!Array.isArray(entry)) continue;
          const [name, value]: unknown[] = entry;
          if (name === 'ca') state.opacity = number(value);
          else if (name === 'CA') state.strokeOpacity = number(value);
          else if (name === 'BM') state.composite = value !== 'source-over';
          else if (name === 'SMask') state.mask = Boolean(value);
          else if (name === 'LW') state.width = number(value);
          else if (name === 'LC') state.cap = number(value);
          else if (name === 'LJ') state.join = number(value);
          else if (name === 'D') setDash(state, value);
        }
        break;
      case ops.shadingFill: if (!hidden) skipped++; break;
      case ops.constructPath: {
        const [paint, data] = args;
        if (hidden || paint === ops.endPath) break;
        if (typeof paint !== 'number') { skipped++; break; }
        const fill = fillOps.has(paint), drawStroke = strokeOps.has(paint);
        if (unsupported.has(paint) || (!fill && !drawStroke) ||
            state.clip || state.composite || state.mask || state.group || (fill && !state.fill)) {
          skipped++;
          break;
        }
        const stroke = drawStroke ? strokeFor(state) : null;
        const shouldClose = paint === ops.fill || paint === ops.closeStroke || paint === ops.closeFillStroke;
        const path = pathPoints(Array.isArray(data) ? data[0] : undefined, state.matrix, shouldClose, viewport);
        if (!path || (fill && !path.closed) || (drawStroke && !stroke)) {
          skipped++;
          break;
        }
        if (vectors.length === 400) throw Error('This PDF page has too many vector shapes to import at once.');
        vectors.push({...path, color: fill ? state.fill : state.stroke, noFill: !fill, opacity: state.opacity, stroke});
        break;
      }
    }
  }
  return {vectors, skipped, width:viewport.width, height:viewport.height};
}
