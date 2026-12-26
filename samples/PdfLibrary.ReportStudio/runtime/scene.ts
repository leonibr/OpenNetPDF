import {createShadowFilter, shadowBounds, shadowRegion} from './shadows.js';
import {pageLinkAreas} from './navigation.js';
import {baselineGridGeometry, columnGridEdges, columnGridGeometry, masterGeometry, pageView, safeArea} from './page-layout.js';
import {fontFamily, fontForText} from './fonts.js';
import {fieldText} from './masters.js';
import {isPngPhoto, photoUrl} from './image-source.js';
import {colorHex, paintColor} from './paint-colors.js';
import {visibleCaptionItems} from './photo-captions.js';
export {colorHex} from './paint-colors.js';

import type {ColorOverrides, ContentsFrame, LayerVisibility, Link, PageContext, Placement, Rect, SceneLayer, ScenePage, Shadow, SharedGraphic} from './scene-model.js';
import type {PhotoCommand} from './photo-model.js';

type Attributes = Record<string, string | number | boolean>;
type SceneNodes = SVGSVGElement | SVGGElement;
type Node = {outer: SVGGElement; clipBounds: number[] | null};
type Effect = {filter: SVGFilterElement; surface: SVGGElement; shadow: Shadow; item: SceneLayer; height: number};
type Measure = (font: number, text: string, size: number) => number;
type RenderOptions = {
  grid?: boolean;
  guides?: boolean;
  interactive?: boolean;
  images?: Record<string, string>;
  unit?: keyof typeof units;
  frameBounds?: (block: NonNullable<SceneLayer['textBlock']>) => Rect | undefined;
  master?: ScenePage;
  context?: PageContext;
  measure?: Measure;
  linkPreview?: {title: (target: string) => string | null; follow: (target: string) => void} | null;
  layoutContents?: (frame: ContentsFrame, height: number) => {commands: PhotoCommand[]; links: Link[]};
  graphics?: SharedGraphic[];
  graphicParts?: (item: SceneLayer, graphic: SharedGraphic) => SceneLayer[];
  photoArtwork?: (item: SceneLayer) => SceneLayer;
  shadowMask?: boolean;
  scope?: SceneLayer | null;
  colorOverrides?: ColorOverrides;
  hidden?: LayerVisibility;
};
type DrawState = {target: SVGGElement; color: string; stroke: string; alpha: number; transformed: boolean; line?: number[]};

const namespace = 'http://www.w3.org/2000/svg';

let instance = 0;

export const units = {
  in: {step: 72, divisions: 8, label: 1},
  cm: {step: 72 / 2.54, divisions: 10, label: 1},
  px: {step: 75, divisions: 10, label: 100},
  mm: {step: 72 / 2.54, divisions: 10, label: 10},
  pt: {step: 36, divisions: 6, label: 36}
};

export function svg<Tag extends keyof SVGElementTagNameMap>(tag: Tag, attrs: Attributes = {}): SVGElementTagNameMap[Tag] {
  const node = document.createElementNS(namespace, tag);
  for (const [name, value] of Object.entries(attrs)) node.setAttribute(name, String(value));
  return node;
}

export function transform(item: Placement) {
  const basis = item.basis ? ' matrix(' + item.basis.join(' ') + ')' : '';
  return 'translate(' + item.x + ' ' + item.y + ') rotate(' + item.rotation + ') scale(' + item.scaleX + ' ' + item.scaleY + ')' + basis;
}

export function setGradientAxis(node: SVGLinearGradientElement, values: number[]) {
  ['x1', 'y1', 'x2', 'y2'].forEach((key, index) => node.setAttribute(key, String(values[index + 4])));
}

export function parseColor(hex: string) {
  return [1, 3, 5].map(index => Number((parseInt(hex.slice(index, index + 2), 16) / 255).toFixed(6)));
}

export {cmd, rectCommands} from './paint-commands.js';

export function newItem(kind: string, name: string, commands: PhotoCommand[]) {
  return {id: crypto.randomUUID(), kind, name, commands, x: 0, y: 0, scaleX: 1, scaleY: 1,
    rotation: 0, hidden: false, locked: false};
}

export function renderLayoutGuides(page: ScenePage, view: Rect, master?: ScenePage) {
  const layout = svg('g', {class: 'layout-guides'});
  const trim = {x: 0, y: 0, width: page.width, height: page.height};
  if (view.width !== page.width || view.height !== page.height) {
    layout.append(svg('rect', {...view, class: 'bleed-guide'}));
    layout.append(svg('rect', {...trim, class: 'trim-guide'}));
  }
  layout.append(svg('rect', {...safeArea(page), class: 'margin-guide'}));
  const columns = columnGridGeometry(page, master);
  if (columns) {
    const {area, count, gutter, width, inherited} = columns;
    const lines = svg('g', {class: 'column-grid-guides', 'data-inherited': String(inherited)});
    for (let column = 1; gutter > 0 && column < count; column++) {
      const right = area.x + column * (width + gutter);
      lines.append(svg('rect', {x: right - gutter, y: area.y, width: gutter, height: area.height, class: 'column-grid-gutter'}));
    }
    for (const x of columnGridEdges(columns).slice(1, -1))
      lines.append(svg('line', {x1: x, x2: x, y1: area.y, y2: area.y + area.height, class: 'column-grid-edge'}));
    layout.append(lines);
  }
  const baselines = baselineGridGeometry(page, master);
  if (baselines) {
    const {area, origin, step, inherited} = baselines;
    const guides = [];
    for (let y = origin; y <= area.y + area.height + .000001; y += step)
      guides.push('M ' + area.x + ' ' + y + ' H ' + (area.x + area.width));
    if (guides.length) layout.prepend(svg('path', {d: guides.join(' '), class: 'baseline-grid-guides',
      'data-inherited': String(inherited)}));
  }
  return layout;
}

export function renderPage(page: ScenePage, {
  grid = false, guides = false, interactive = false, images = {}, unit = 'in', frameBounds, master, context, measure,
  linkPreview, layoutContents, graphics = [], graphicParts, photoArtwork, shadowMask = false, scope = null,
  colorOverrides, hidden = item => item.hidden
}: RenderOptions = {}) {
  const view = pageView(page, guides);
  const root = svg('svg', {viewBox: [view.x, view.y, view.width, view.height].join(' '), 'aria-hidden': String(!linkPreview)});
  const defs = svg('defs');
  root.append(defs);
  const prefix = 'page-' + ++instance + '-';
  let artwork: SceneNodes = root;
  if (interactive) {
    // Selection handles may extend onto the pasteboard while printed artwork stays clipped.
    root.setAttribute('overflow', 'visible');
    // The canvas and rulers share each grid track, including fractional CSS pixels.
    root.setAttribute('preserveAspectRatio', 'none');
    const clipId = prefix + 'page-clip';
    const clip = svg('clipPath', {id: clipId});
    clip.append(svg('rect', view));
    defs.append(clip);
    artwork = svg('g', {'clip-path': 'url(#' + clipId + ')'});
    root.append(artwork);
  }
  if (page.backgroundColor && !shadowMask)
    artwork.append(svg('rect', {...pageView(page, true), class: 'page-background',
      fill: paintColor(colorOverrides, page.backgroundColor), 'pointer-events': 'none'}));
  if (grid) {
    const {step, divisions} = units[unit];
    const minor = step / divisions;
    const fine = svg('pattern', {id: prefix + 'fine', width: minor, height: minor, patternUnits: 'userSpaceOnUse'});
    fine.append(svg('path', {d: 'M ' + minor + ' 0 H 0 V ' + minor, fill: 'none',
      stroke: '#738dbc', 'stroke-opacity': .20, 'stroke-width': .35}));
    defs.append(fine);
    const pattern = svg('pattern', {id: prefix + 'grid', width: step, height: step, patternUnits: 'userSpaceOnUse'});
    pattern.append(svg('rect', {width: step, height: step, fill: 'url(#' + prefix + 'fine)'}));
    pattern.append(svg('path', {d: 'M ' + step + ' 0 H 0 V ' + step, fill: 'none',
      stroke: '#5272a6', 'stroke-opacity': .48, 'stroke-width': .7}));
    defs.append(pattern);
  }

  const nodes = new Map<string, Node>();
  const itemSurfaces = new Map<SceneLayer, () => void>();
  const frameNodes = new Map<SceneLayer, SVGGElement>();
  const effects: Effect[] = [];
  const contentsLinks = new Map<SceneLayer, Link[]>();
  let editRoot: SceneNodes = root;
  function append(item: SceneLayer, parent: SceneNodes, level: boolean, height = page.height, inside = false) {
    if (hidden(item)) return;
    height = item.sourceHeight ?? height;
    const outer = svg('g', {transform: transform(item)});
    if (item === scope) editRoot = outer;
    const editable = level && interactive && !item.locked;
    if (editable) {
      outer.dataset.item = item.id;
      outer.classList.add('scene-node');
      if (scope) outer.style.pointerEvents = 'auto';
    } else if (level || (scope && !inside)) {
      outer.style.pointerEvents = 'none';
    }
    function frame() {
      const box = item.contents ?? item.tableFrame ?? (item.textBlock?.height == null ? null : frameBounds?.(item.textBlock));
      if (!box) return null;
      const {x, y, width, height} = box;
      return {x, y, width, height};
    }
    const hitBounds = editable ? frame() : null;
    const hit = hitBounds ? svg('rect', {...hitBounds, fill: 'transparent', 'pointer-events': 'all'}) : null;
    if (hit) outer.append(hit);
    const native = svg('g', {transform: 'translate(0 ' + height + ') scale(1 -1)'});
    let effect: Effect | undefined;
    if (item.shadow?.opacity && !shadowMask) {
      const effectId = prefix + 'shadow-' + effects.length;
      const shadow = item.shadow;
      const filter = createShadowFilter(svg, defs, effectId,
        {...shadow, color: paintColor(colorOverrides, shadow.color)});
      const surface = svg('g', {filter: 'url(#' + effectId + ')'});
      surface.append(native);
      outer.append(surface);
      effect = {filter, surface, shadow, item, height};
      effects.push(effect);
    } else outer.append(native);
    let defsStart = defs.children.length;
    const contents = item.contents && layoutContents?.(item.contents, height);
    if (contents && linkPreview) contentsLinks.set(item, contents.links);
    const actual = photoArtwork?.(item) ?? item;
    const clipBounds = drawItem(contents ? {...actual, commands: contents.commands} : actual,
      native, defs, prefix, images, context, measure, shadowMask, colorOverrides);
    if (interactive && (item.textBlock || item.tableFrame)) frameNodes.set(item, outer);
    if (interactive && (item.textBlock || item.tableFrame || item.vector || item.kind === 'image' && item.crop)) {
      let frameDefs = [...defs.children].slice(defsStart);
      itemSurfaces.set(item, () => {
        native.replaceChildren();
        for (const definition of frameDefs) definition.remove();
        defsStart = defs.children.length;
        const repaintPrefix = 'page-' + ++instance + '-';
        const clipBounds = drawItem(photoArtwork?.(item) ?? item, native, defs, repaintPrefix, images, context, measure, shadowMask, colorOverrides);
        const node = level ? nodes.get(item.id) : undefined;
        if (node) node.clipBounds = clipBounds;
        if (effect) updateShadowRegion(effect);
        frameDefs = [...defs.children].slice(defsStart);
        const bounds = hit && frame();
        if (hit && bounds) for (const [key, value] of Object.entries(bounds)) hit.setAttribute(key, String(value));
      });
    }
    if (interactive && !linkPreview && item.kind === 'link' && item.link) {
      const {x, y, width, height} = item.link;
      outer.append(svg('rect', {x, y, width, height, class: 'link-edit-area'}));
    }
    if (level) nodes.set(item.id, {outer, clipBounds});
    const graphic = item.graphicId && graphics.find(candidate => candidate.id === item.graphicId);
    if (graphic) {
      const painted = svg('g');
      for (const child of visibleCaptionItems(graphicParts?.(item, graphic) ?? graphic.items, hidden))
        append(child, painted, false, graphic.height, level || inside);
      outer.append(painted);
    }
    if (item.children?.length)
      for (const child of visibleCaptionItems(item.children, hidden))
        append(child, outer, item === scope, height, level || inside);
    parent.append(outer);
  }
  function appendMaster(master: ScenePage, under: boolean) {
    const entries = visibleCaptionItems(master.items, hidden)
      .filter(item => !hidden(item) && (item.masterLayer === 'under') === under);
    if (!entries.length) return;
    const {x, y, width, height} = masterGeometry(page, master);
    const mount = svg('svg', {x, y, width, height, class: 'master-layer',
      viewBox: '0 0 ' + master.width + ' ' + master.height, overflow: 'hidden', 'pointer-events': 'none'});
    for (const item of entries) append(item, mount, false, master.height);
    artwork.append(mount);
  }
  const entries = visibleCaptionItems(page.items, hidden);
  if (master) {
    for (const item of entries.filter(item => item.kind === 'paper')) append(item, artwork, !scope);
    appendMaster(master, true);
    for (const item of entries.filter(item => item.kind !== 'paper')) append(item, artwork, !scope);
    appendMaster(master, false);
  } else {
    for (const item of entries) append(item, artwork, !scope);
  }
  if (grid)
    artwork.append(svg('rect', {class: 'grid-lines', width: page.width, height: page.height, fill: 'url(#' + prefix + 'grid)'}));
  if (guides) artwork.append(renderLayoutGuides(page, view, master));
  if (linkPreview) {
    for (const {x, y, width, height, target} of pageLinkAreas(page, master, graphics, hidden, contentsLinks)) {
      if (!target) continue;
      const title = linkPreview.title(target);
      if (title == null) continue;
      const jump = svg('a', {href: '#page-' + target, 'aria-label': 'Go to ' + title, class: 'link-preview-area'});
      jump.append(svg('rect', {x, y, width, height, fill: 'transparent'}));
      jump.addEventListener('pointerdown', event => event.stopPropagation());
      jump.addEventListener('dblclick', event => event.stopPropagation());
      jump.addEventListener('click', event => {
        event.preventDefault();
        linkPreview.follow(target);
      });
      artwork.append(jump);
    }
  }
  const overlay = svg('g', {class: 'selection-box'});
  root.append(overlay);
  if (effects.length) requestAnimationFrame(() => {
    if (!root.isConnected) return;
    for (const effect of effects) updateShadowRegion(effect);
  });
  return {root, editRoot, nodes, overlay, itemSurfaces, frameNodes};
}

function updateShadowRegion({filter, surface, shadow, item, height}: Effect) {
  // The wrapper reports the top-down bounds including the native y flip.
  shadowRegion(filter, shadowBounds(surface, item.crop?.frame, height, item.vector?.stroke), shadow);
}

function drawItem(item: SceneLayer, native: SVGGElement, defs: SVGDefsElement, prefix: string,
  images: Record<string, string>, context: PageContext | undefined, measure: Measure | undefined,
  shadowMask: boolean, colorOverrides?: ColorOverrides) {
  let state: DrawState = {target: native, color: '#000000', stroke: '#000000', alpha: 1, transformed: false};
  const stack: DrawState[] = [];
  let path: string[] = [];
  let points: number[][] = [];
  let clipBounds: number[] | null = null;
  for (const {op, values: v, text} of item.commands) {
    switch (op) {
      case 'rgb': state.color = paintColor(colorOverrides, colorHex(v)); break;
      case 'stroke-rgb': state.stroke = paintColor(colorOverrides, colorHex(v)); break;
      case 'stroke-style': state.line = v; break;
      case 'alpha': state.alpha = v[0]; break;
      case 'push': stack.push({...state}); break;
      case 'pop': {
        const saved = stack.pop();
        if (!saved) throw Error('Unbalanced drawing state.');
        state = saved;
        break;
      }
      case 'matrix': {
        const group = svg('g', {transform: 'matrix(' + v.join(' ') + ')'});
        state.target.append(group);
        state.target = group;
        state.transformed = true;
        break;
      }
      case 'move': path.push('M' + v.join(' ')); points.push(v); break;
      case 'line': path.push('L' + v.join(' ')); points.push(v); break;
      case 'curve': path.push('C' + v.join(' ')); points.push(v.slice(0,2),v.slice(2,4),v.slice(4,6)); break;
      case 'close': path.push('Z'); break;
      case 'fill':
        state.target.append(svg('path', {d: path.join(' '), fill: state.color, 'fill-opacity': state.alpha}));
        path = []; points = [];
        break;
      case 'gradient-fill':
      case 'gradient-alpha-fill': {
        const stride = op === 'gradient-alpha-fill' ? 5 : 4;
        const id = prefix + item.id + '-gradient-' + defs.children.length;
        const gradient = svg('linearGradient', {id, gradientUnits: 'userSpaceOnUse', 'color-interpolation': 'sRGB'});
        setGradientAxis(gradient, v);
        for (let index = 8; index < v.length; index += stride) {
          gradient.append(svg('stop', {offset: v[index], 'stop-color': paintColor(colorOverrides, colorHex(v.slice(index + 1, index + 4))),
            'stop-opacity': stride === 5 ? v[index + 4] : 1}));
        }
        defs.append(gradient);
        const painted = svg('path', {d: path.join(' '), fill: 'url(#' + id + ')', 'fill-opacity': state.alpha});
        painted.dataset.gradient = id;
        state.target.append(painted);
        path = []; points = [];
        break;
      }
      case 'stroke': {
        const [width, opacity, cap, join, dash, gap] = state.line ?? [1, state.alpha, 0, 0, 0, 0];
        const line = svg('path', {d: path.join(' '), fill: 'none', stroke: state.stroke,
          'stroke-opacity': opacity, 'stroke-width': width});
        if (state.line) {
          line.setAttribute('stroke-linecap', ['butt', 'round', 'square'][cap]);
          line.setAttribute('stroke-linejoin', ['miter', 'round', 'bevel'][join]);
          line.setAttribute('stroke-miterlimit', '10');
          if (dash || gap) line.setAttribute('stroke-dasharray', dash + ' ' + gap);
        }
        state.target.append(line);
        path = []; points = [];
        break;
      }
      case 'clip': {
        const id = prefix + item.id + '-clip-' + defs.children.length;
        const clip = svg('clipPath', {id, clipPathUnits: 'userSpaceOnUse'});
        clip.append(svg('path', {d: path.join(' ')}));
        defs.append(clip);
        const group = svg('g', {'clip-path': 'url(#' + id + ')'});
        state.target.append(group);
        state.target = group;
        if (!state.transformed && points.length) {
          const xs = points.map(point => point[0]);
          const ys = points.map(point => point[1]);
          clipBounds = [Math.min(...xs), Math.min(...ys), Math.max(...xs), Math.max(...ys)];
        }
        break;
      }
      case 'end': path = []; points = []; break;
      case 'text': {
        const field = context && item.pageField;
        const content = field ? fieldText(field, context) : text || '';
        const font = field ? fontForText(v[0], content) ?? v[0] : v[0];
        const width = field && measure ? measure(font, content, v[3]) : v[4];
        const offset = field?.alignment === 'right' ? width : field?.alignment === 'center' ? width / 2 : 0;
        const t = svg('text', {transform: 'translate(' + (v[1] - offset) + ' ' + v[2] + ') scale(1 -1)',
          'font-family': fontFamily(font), 'font-size': v[3], fill: state.color, 'fill-opacity': state.alpha,
          style: 'white-space: pre'});
        t.setAttributeNS('http://www.w3.org/XML/1998/namespace', 'xml:space', 'preserve');
        if (width > 0) {
          t.setAttribute('textLength', String(width));
          t.setAttribute('lengthAdjust', 'spacingAndGlyphs');
        }
        t.textContent = content;
        state.target.append(t);
        break;
      }
      case 'image':
        if (text == null) break;
        if (shadowMask && !isPngPhoto(images[text])) {
          state.target.append(svg('rect', {x: v[0], y: v[1], width: v[2], height: v[3], opacity: state.alpha}));
          break;
        }
        state.target.append(svg('image', {href: photoUrl(images, text),
          transform: 'translate(' + v[0] + ' ' + (v[1] + v[3]) + ') scale(1 -1)',
          width: v[2], height: v[3], preserveAspectRatio: 'none', opacity: state.alpha}));
        break;
    }
  }
  return clipBounds;
}
