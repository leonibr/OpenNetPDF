import type {SvgArtwork} from '../frontend-runtime/graphic-authoring';
import {SVGPathData} from 'svg-pathdata';

const ns = 'http://www.w3.org/2000/svg';
const presentation = new Set(['color', 'fill', 'fill-opacity', 'fill-rule', 'stroke', 'stroke-width',
  'stroke-opacity', 'stroke-linecap', 'stroke-linejoin']);
const geometry: Record<string, readonly string[]> = {
  svg: ['viewBox', 'width', 'height', 'version'], g: [], path: ['d'], rect: ['x', 'y', 'width', 'height'],
  circle: ['cx', 'cy', 'r'], ellipse: ['cx', 'cy', 'rx', 'ry'], line: ['x1', 'y1', 'x2', 'y2'],
  polygon: ['points'], polyline: ['points']
};
const defaults = {color: '#000000', fill: '#000000', 'fill-opacity': '1', 'fill-rule': 'nonzero',
  stroke: 'none', 'stroke-width': '1', 'stroke-opacity': '1', 'stroke-linecap': 'butt', 'stroke-linejoin': 'miter'};
type Style = typeof defaults;

type ArtworkPath = SvgArtwork['paths'][number];

const numberSource = '[-+]?(?:\\d+\\.?\\d*|\\.\\d+)(?:e[-+]?\\d+)?';
const numeric = new RegExp('^' + numberSource + '$', 'i');
const listPattern = new RegExp('^' + numberSource + '(?:[\\s,]+' + numberSource + ')*$', 'i');

function number(text: string) {
  if (!numeric.test(text)) throw Error('SVG coordinates and widths must be unitless numbers.');
  const value = Number(text);
  if (!Number.isFinite(value) || Math.abs(value) > 1_000_000) throw Error('An SVG coordinate is out of range.');
  return value;
}

function numbers(text: string) {
  if (!listPattern.test(text.trim())) throw Error('Invalid SVG coordinate list.');
  return text.trim().split(/[\s,]+/).map(number);
}

function pathData(element: Element) {
  const tag = element.localName;
  const get = (name: string) => number(element.getAttribute(name)?.trim() ?? '0');
  if (tag === 'path') return element.getAttribute('d') ?? '';
  if (tag === 'line') return `M ${get('x1')} ${get('y1')} L ${get('x2')} ${get('y2')}`;
  if (tag === 'polyline' || tag === 'polygon') {
    const points = numbers(element.getAttribute('points') ?? '');
    if (points.length < 4 || points.length % 2 !== 0) throw Error('Invalid SVG polygon or polyline.');
    return 'M ' + points.join(' ') + (tag === 'polygon' ? ' Z' : '');
  }
  if (tag === 'rect') {
    const [x, y, width, height] = ['x', 'y', 'width', 'height'].map(get);
    if (width <= 0 || height <= 0) throw Error('SVG rectangles need positive dimensions.');
    return `M ${x} ${y} h ${width} v ${height} h ${-width} Z`;
  }
  const [cx, cy] = ['cx', 'cy'].map(get);
  const [rx, ry] = tag === 'circle' ? [get('r'), get('r')] : ['rx', 'ry'].map(get);
  if (rx <= 0 || ry <= 0) throw Error('SVG ellipses need positive radii.');
  return `M ${cx + rx} ${cy} A ${rx} ${ry} 0 1 1 ${cx - rx} ${cy} A ${rx} ${ry} 0 1 1 ${cx + rx} ${cy} Z`;
}

function resolveColor(context: CanvasRenderingContext2D, text: string, current: string) {
  if (text === 'none') return null;
  if (text.toLowerCase() === 'currentcolor') return current;
  // Ignore color functions the scene cannot represent instead of changing their color or alpha.
  if (!CSS.supports('color', text)) throw Error('SVG paints must be solid colors.');
  context.fillStyle = '#010203';
  context.fillStyle = text;
  const first = context.fillStyle;
  context.fillStyle = '#040506';
  context.fillStyle = text;
  if (typeof first !== 'string' || first !== context.fillStyle || !/^#[0-9a-f]{6}$/i.test(first))
    throw Error('Use opaque sRGB colors and separate fill or stroke opacity.');
  return first;
}

function opacity(text: string) {
  const alpha = text.endsWith('%') ? number(text.slice(0, -1)) / 100 : number(text);
  if (alpha < 0 || alpha > 1) throw Error('SVG opacity must be between zero and one.');
  return alpha;
}

export function parseSvgArtwork(text: string, name: string): SvgArtwork {
  if (/<!doctype\s/i.test(text)) throw Error('Remove the SVG document type before importing.');
  const tree = new DOMParser().parseFromString(text, 'image/svg+xml');
  const root = tree.documentElement;
  if (tree.doctype || root.namespaceURI !== ns || root.localName !== 'svg' ||
      Array.from(tree.childNodes).some(node => node.nodeType === Node.PROCESSING_INSTRUCTION_NODE))
    throw Error('Choose a valid standalone SVG without a document type or external stylesheet.');
  const box = root.getAttribute('viewBox');
  const length = (key: string) => number((root.getAttribute(key) ?? '').trim().replace(/px$/i, ''));
  const bounds = box ? numbers(box) : [0, 0, length('width'), length('height')];
  const [left, top, width, height] = bounds;
  if (bounds.length !== 4 || width <= 0 || height <= 0) throw Error('The SVG needs a positive viewBox or pixel size.');
  const context = document.createElement('canvas').getContext('2d')!;
  const paths: ArtworkPath[] = [];
  let elements = 0;

  function visit(element: Element, inherited: Style, parent: DOMMatrixReadOnly, depth: number) {
    if (++elements > 128 || depth > 12) throw Error('The SVG contains too many objects or nested groups.');
    if (element.namespaceURI !== ns) throw Error('Only SVG vector elements are supported.');
    const tag = element.localName;
    if (['title', 'desc', 'metadata'].includes(tag)) return;
    if (!Object.hasOwn(geometry, tag) || (depth > 0 && tag === 'svg'))
      throw Error('Unsupported SVG element: ' + tag + '.');
    const style = {...inherited};
    for (const {name, value} of Array.from(element.attributes)) {
      if (presentation.has(name)) style[name as keyof Style] = value.trim();
      else if (!geometry[tag].includes(name) && !['xmlns', 'id', 'transform', 'style'].includes(name))
        throw Error('Unsupported SVG attribute: ' + name + '.');
    }
    const inline = element.getAttribute('style');
    for (const rule of (inline ?? '').split(';').filter(rule => rule.trim())) {
      const [key, value, ...extra] = rule.split(':').map(part => part.trim());
      if (!presentation.has(key) || !value || extra.length) throw Error('Unsupported SVG style: ' + key + '.');
      style[key as keyof Style] = value;
    }
    const color = resolveColor(context, style.color, inherited.color);
    if (!color) throw Error('Invalid SVG current color.');
    style.color = color;
    const transforms = (element as SVGGraphicsElement).transform.baseVal;
    let matrix = parent;
    if (element.hasAttribute('transform') && !transforms.numberOfItems) throw Error('Invalid SVG transform.');
    for (let i = 0; i < transforms.numberOfItems; i++) matrix = matrix.multiply(transforms.getItem(i).matrix);
    if (tag === 'svg' || tag === 'g') {
      for (const child of Array.from(element.children)) visit(child, style, matrix, depth + 1);
      return;
    }
    if (element.children.length) throw Error('SVG shapes cannot contain child elements.');
    const data = pathData(element);
    if (!data || data.length > 32_768) throw Error('The SVG path is empty or too long.');
    const path = new SVGPathData(data).toAbs().normalizeHVZ(false).normalizeST().qtToC().aToC()
      .matrix(matrix.a, matrix.b, matrix.c, matrix.d, matrix.e, matrix.f);
    if (path.commands.length > 512) throw Error('The SVG path has too many segments.');
    const fill = tag === 'line' ? null : resolveColor(context, style.fill, style.color);
    if (fill && style['fill-rule'] !== 'nonzero') throw Error('SVG fills must use the nonzero fill rule.');
    const strokeColor = resolveColor(context, style.stroke, style.color);
    const cap = style['stroke-linecap'], join = style['stroke-linejoin'];
    let stroke: ArtworkPath['stroke'];
    if (strokeColor) {
      const scale = Math.hypot(matrix.a, matrix.b);
      if (!['butt', 'round', 'square'].includes(cap) || !['miter', 'round', 'bevel'].includes(join)
          || !(scale > 0) || Math.abs(scale - Math.hypot(matrix.c, matrix.d)) > 1e-6 * scale
          || Math.abs(matrix.a * matrix.c + matrix.b * matrix.d) > 1e-6 * scale * scale)
        throw Error('SVG strokes require standard caps and joins and uniform scaling.');
      const strokeWidth = number(style['stroke-width']);
      if (strokeWidth < 0) throw Error('SVG stroke widths must be positive.');
      if (strokeWidth) stroke = {color: strokeColor, width: strokeWidth * scale,
        opacity: opacity(style['stroke-opacity']), cap, join, pattern: 'solid'};
    }
    if (!fill && !stroke) return;
    const commands = path.commands;
    if (commands.filter(command => command.type === SVGPathData.MOVE_TO).length !== 1)
      throw Error('Split compound SVG paths into individual contours before importing.');
    const closed = commands.at(-1)?.type === SVGPathData.CLOSE_PATH;
    if (fill && stroke && !closed) throw Error('Close SVG paths that use both fill and stroke.');
    if (fill && !closed) commands.push({type: SVGPathData.CLOSE_PATH});
    const encoded = path.encode().replace(/z$/, 'Z');
    const label = element.getAttribute('id')?.trim().slice(0, 80) || tag;
    paths.push({name: label, path: encoded, closed: closed || Boolean(fill),
      color: fill ?? stroke!.color, noFill: !fill, opacity: opacity(style['fill-opacity']), stroke});
  }

  visit(root, defaults, new DOMMatrix().translate(-left, -top), 0);
  if (!paths.length) throw Error('The SVG contains no visible vector artwork.');
  return {name, width, height, paths};
}
