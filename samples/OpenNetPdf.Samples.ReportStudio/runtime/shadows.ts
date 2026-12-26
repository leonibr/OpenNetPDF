import {drawingHeight, walkItems} from './graphics.js';
import {paintColor} from './paint-colors.js';

import type {renderPage, svg} from './scene.js';
import type {ColorOverrides, Rect, SceneLayer, ScenePage, Shadow, ShapeStroke} from './scene-model.js';

type ShadowReport = {pages: ScenePage[]; masters: ScenePage[]; graphics: ScenePage[];
  images: Record<string, string>; colorOverrides?: ColorOverrides};

export const shadowBlurLimit = 36;
export const shadowOffsetLimit = 96;
export const defaultShadow = {x: 0, y: 5, blur: 5, opacity: .32, color: '#192940'};
export const canShadow = (item: SceneLayer) => ['shape', 'vector', 'image'].includes(item.kind)
  && !item.children?.length && !item.graphicId;

export function validShadow(value: unknown): value is Shadow {
  if (!value || typeof value !== 'object') return false;
  const {x, y, blur, opacity, color} = value as Partial<Record<keyof Shadow, unknown>>;
  return [x, y].every(offset => typeof offset === 'number' && Number.isFinite(offset) && Math.abs(offset) <= shadowOffsetLimit)
    && typeof blur === 'number' && Number.isFinite(blur) && blur >= 0 && blur <= shadowBlurLimit
    && typeof opacity === 'number' && Number.isFinite(opacity) && opacity >= 0 && opacity <= 1
    && typeof color === 'string' && /^#[0-9a-f]{6}$/i.test(color);
}

export function createShadowFilter(make: typeof svg, defs: SVGDefsElement, id: string, shadow: Shadow, onlyShadow = false) {
  const filter = make('filter', {id, filterUnits: 'userSpaceOnUse', 'color-interpolation-filters': 'sRGB'});
  filter.append(make('feGaussianBlur', {in: 'SourceAlpha', stdDeviation: shadow.blur, result: 'blur'}),
    make('feOffset', {in: 'blur', dx: shadow.x, dy: shadow.y, result: 'offset'}),
    make('feFlood', {'flood-color': shadow.color, 'flood-opacity': shadow.opacity, result: 'color'}),
    make('feComposite', {in: 'color', in2: 'offset', operator: 'in', result: 'shadow'}));
  if (!onlyShadow) {
    const merge = make('feMerge');
    merge.append(make('feMergeNode', {in: 'shadow'}), make('feMergeNode', {in: 'SourceGraphic'}));
    filter.append(merge);
  }
  defs.append(filter);
  return filter;
}

export function shadowBounds(node: SVGGraphicsElement, cropFrame: number[] | undefined, height: number, stroke?: ShapeStroke) {
  const box = node.getBBox();
  if (stroke && stroke.endWidth == null) {
    const margin = stroke.width * (stroke.join === 'miter' ? 5 : .75);
    return {x: box.x - margin, y: box.y - margin, width: box.width + 2 * margin, height: box.height + 2 * margin};
  }
  if (!cropFrame) return box;
  const [left, bottom, right, top] = cropFrame;
  const x = Math.max(box.x, left), y = Math.max(box.y, height - top);
  return {
    x, y,
    width: Math.max(0, Math.min(box.x + box.width, right) - x),
    height: Math.max(0, Math.min(box.y + box.height, height - bottom) - y)
  };
}

export function shadowRegion(filter: SVGFilterElement, box: Rect, shadow: Shadow) {
  // Include the source even when a large offset moves the shadow beyond it.
  const spread = Math.ceil(4 * shadow.blur) + 2;
  const left = Math.floor(box.x + Math.min(0, shadow.x) - spread);
  const top = Math.floor(box.y + Math.min(0, shadow.y) - spread);
  const right = Math.ceil(box.x + box.width + Math.max(0, shadow.x) + spread);
  const bottom = Math.ceil(box.y + box.height + Math.max(0, shadow.y) + spread);
  const result = {x: left, y: top, width: right - left, height: bottom - top};
  for (const [name, value] of Object.entries(result)) filter.setAttribute(name, String(value));
  return result;
}

export async function prepareShadowExport<Report extends ShadowReport>(scene: Report, render: typeof renderPage, make: typeof svg): Promise<Report> {
  if (![...scene.pages, ...scene.masters, ...scene.graphics].some(owner =>
    [...walkItems(owner.items)].some(item => item.shadow?.opacity))) return scene;

  const report = structuredClone(scene);
  const sources = new Map<string | undefined, ScenePage>();
  for (const graphic of report.graphics) sources.set(graphic.id, graphic);
  const owners = new Set(report.pages);
  for (const master of report.masters)
    if (report.pages.some(page => page.masterId === master.id)) owners.add(master);
  for (const owner of owners) {
    for (const item of visibleItems(owner.items)) {
      const graphic = item.graphicId && sources.get(item.graphicId);
      if (graphic) owners.add(graphic);
    }
  }

  let count = 0, payload = 0;
  const stage = document.createElement('div');
  stage.className = 'shadow-render-stage';
  document.body.append(stage);
  try {
    for (const owner of owners) {
      for (const item of visibleItems(owner.items)) {
        if (!item.shadow?.opacity) continue;
        if (++count > 32) throw Error('An export supports up to 32 distinct shadow effects.');
        const height = drawingHeight(item, owner);
        const sample = {...item, shadow: null, x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, basis: null};
        const view = render({name: owner.name, width: owner.width, height, items: [sample]}, {shadowMask: true, images: report.images});
        stage.replaceChildren(view.root);
        const target = view.nodes.get(item.id)?.outer;
        const definitions = view.root.querySelector('defs');
        if (!target || !definitions) throw Error('The shadow artwork is unavailable.');
        const box = shadowBounds(target, item.crop?.frame, height, item.vector?.stroke);
        if (!box.width && !box.height) {delete item.shadow; continue;}
        const shadow = {...item.shadow, color: paintColor(report.colorOverrides, item.shadow.color)};
        const filter = createShadowFilter(make, definitions, 'export-shadow', shadow, true);
        const region = shadowRegion(filter, box, item.shadow);
        target.setAttribute('filter', 'url(#export-shadow)');
        const {width, height: tall} = region;
        const density = Math.min(3, 1600 / Math.max(width, tall), Math.sqrt(1_500_000 / (width * tall)));
        const pixelsX = Math.max(1, Math.floor(width * density));
        const pixelsY = Math.max(1, Math.floor(tall * density));
        view.root.setAttribute('viewBox', [region.x, region.y, width, tall].join(' '));
        view.root.setAttribute('width', String(pixelsX));
        view.root.setAttribute('height', String(pixelsY));
        view.root.setAttribute('preserveAspectRatio', 'none');
        const data = await rasterize(view.root, pixelsX, pixelsY);
        payload += data.length;
        if (data.length > 1_500_000 || payload > 3_000_000)
          throw Error('The report exceeds the shadow image budget.');
        item.shadowRaster = {...region, data};
      }
    }
    return report;
  } finally {
    stage.remove();
  }
}

function* visibleItems(items: SceneLayer[]): Generator<SceneLayer> {
  for (const item of items) {
    if (item.hidden) continue;
    yield item;
    if (item.children?.length) yield* visibleItems(item.children);
  }
}

async function rasterize(root: SVGSVGElement, width: number, height: number) {
  const source = new XMLSerializer().serializeToString(root);
  const url = URL.createObjectURL(new Blob([source], {type: 'image/svg+xml'}));
  const canvas = document.createElement('canvas');
  try {
    const image = new Image();
    image.src = url;
    await image.decode();
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d', {alpha: true, colorSpace: 'srgb'});
    if (!context) throw Error('The browser cannot render the shadow.');
    context.drawImage(image, 0, 0, width, height);
    return canvas.toDataURL('image/png').split(',')[1];
  } finally {
    URL.revokeObjectURL(url);
    canvas.width = 0;
  }
}
