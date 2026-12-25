import {layerHidden} from './layer-visibility.js';
import {itemMatrix} from './navigation.js';
import {masterGeometry, pageView} from './page-layout.js';
import {photoDimensions, photoUrl, samplePhotos} from './photo-assets.js';

import type {PhotoCommand} from './photo-model.js';
import type {Rect, SceneLayer, ScenePage, SharedGraphic, Size} from './scene-model.js';

type Bounds = [left: number, top: number, right: number, bottom: number];
type ImageAxes = [xU: number, yU: number, xV: number, yV: number];
type PlacementTarget = {entry: SceneLayer; trail: string[]; owner: ScenePage};
type PrintedImage = {key: string; axes: ImageAxes; index: number; entry: SceneLayer; target: PlacementTarget};
type DrawState = {matrix: DOMMatrixReadOnly; clip: Bounds | null; opacity: number};
export type ResolutionReport = {
  title: string; pages: ScenePage[]; graphics: SharedGraphic[]; masters: ScenePage[];
  images: Record<string, string>; imageNames?: Record<string, string>; tables?: Parameters<typeof layerHidden>[1];
};
export type PhotoPlacement = PrintedImage & {
  name: string; pixels: Size | null; width: number; height: number; ppi: number | null;
};

function rect({x, y, width, height}: Rect): Bounds {
  return [x, y, x + width, y + height];
}

function intersection(a: Bounds, b: Bounds) {
  const result: Bounds = [Math.max(a[0], b[0]), Math.max(a[1], b[1]), Math.min(a[2], b[2]), Math.min(a[3], b[3])];
  return result[2] > result[0] && result[3] > result[1] ? result : null;
}

function addPoint(box: Bounds, matrix: DOMMatrixReadOnly, x: number, y: number) {
  const u = matrix.a * x + matrix.c * y + matrix.e;
  const v = matrix.b * x + matrix.d * y + matrix.f;
  box[0] = Math.min(box[0], u);
  box[1] = Math.min(box[1], v);
  box[2] = Math.max(box[2], u);
  box[3] = Math.max(box[3], v);
}

function emptyBounds(): Bounds { return [Infinity, Infinity, -Infinity, -Infinity]; }

function imageBounds(matrix: DOMMatrixReadOnly, x: number, y: number, width: number, height: number) {
  const box = emptyBounds();
  for (const u of [x, x + width]) for (const v of [y, y + height]) addPoint(box, matrix, u, v);
  return box;
}

function collectImages(commands: readonly PhotoCommand[], matrix: DOMMatrixReadOnly, clip: Bounds,
  addImage: (key: string, axes: ImageAxes) => void) {
  let state: DrawState = {matrix, clip, opacity: 1};
  let path = emptyBounds();
  const stack: DrawState[] = [];
  for (const command of commands) {
    const {op, values} = command;
    switch (op) {
      case 'push': stack.push(state); break;
      case 'pop': state = stack.pop() ?? state; break;
      case 'matrix': state = {...state, matrix: state.matrix.multiply(new DOMMatrix(values))}; break;
      case 'alpha': state = {...state, opacity: values[0]}; break;
      case 'move':
      case 'line':
      case 'curve':
        for (let index = 0; index < values.length; index += 2) addPoint(path, state.matrix, values[index], values[index + 1]);
        break;
      case 'clip':
        state = {...state, clip: state.clip && intersection(state.clip, path)};
        break;
      case 'end':
      case 'fill':
      case 'stroke':
      case 'gradient-fill':
      case 'gradient-alpha-fill':
        path = emptyBounds();
        break;
      case 'image': {
        const [x, y, width, height] = values;
        const {a, b, c, d} = state.matrix;
        if (typeof command.text === 'string' && width > 0 && height > 0 && state.opacity > 0 && state.clip
          && a * d !== b * c
          && intersection(state.clip, imageBounds(state.matrix, x, y, width, height))) {
          addImage(command.text, [a * width, b * width, c * height, d * height]);
        }
        break;
      }
    }
  }
}

export function printedImages(scene: Pick<ResolutionReport, 'graphics' | 'masters' | 'pages' | 'tables'>) {
  const graphics = new Map(scene.graphics.map(graphic => [graphic.id, graphic]));
  const masters = new Map(scene.masters.map(master => [master.id, master]));
  const placements: PrintedImage[] = [];

  function visit(owner: ScenePage, items: readonly SceneLayer[], height: number, parent: DOMMatrixReadOnly,
    clip: Bounds, index: number, trail: string[], anchor: PlacementTarget | null, graphicPath: ReadonlySet<string>) {
    for (const entry of items) {
      if (layerHidden(entry, scene.tables)) continue;
      const matrix = parent.multiply(itemMatrix(entry));
      const sourceHeight = entry.sourceHeight ?? height;
      const target = anchor ?? {entry, trail, owner};
      if (entry.commands.some(command => command.op === 'image')) {
        collectImages(entry.commands, matrix.translate(0, sourceHeight).flipY(), clip, (key, axes) => {
          placements.push({key, axes, index, entry, target});
        });
      }
      if (entry.children?.length) {
        visit(owner, entry.children, sourceHeight, matrix, clip, index, [...trail, entry.id],
          entry.locked ? target : anchor, graphicPath);
      }
      const graphic = entry.graphicId ? graphics.get(entry.graphicId) : undefined;
      if (graphic && !graphicPath.has(graphic.id)) {
        const path = new Set(graphicPath).add(graphic.id);
        visit(graphic, graphic.items, graphic.height, matrix, clip, index, [], target, path);
      }
    }
  }

  scene.pages.forEach((page, index) => {
    const clip = rect(pageView(page, true));
    visit(page, page.items, page.height, new DOMMatrix(), clip, index, [], null, new Set());
    const master = masters.get(page.masterId);
    if (!master) return;
    const geometry = masterGeometry(page, master);
    const inside = intersection(clip, rect(geometry));
    if (inside) visit(master, master.items, master.height, new DOMMatrix().translate(geometry.x, geometry.y).scale(geometry.scale),
      inside, index, [], null, new Set());
  });

  return placements;
}

function effectivePpi([xU, yU, xV, yV]: ImageAxes, {width, height}: Size) {
  const a = xU / width, b = yU / width, c = xV / height, d = yV / height;
  // The largest singular value gives the greatest printed spread of a pixel, including shear.
  const pointsPerPixel = (Math.hypot(a + d, b - c) + Math.hypot(a - d, b + c)) / 2;
  return pointsPerPixel > 0 && Number.isFinite(pointsPerPixel) ? 72 / pointsPerPixel : null;
}

export async function photoResolution(scene: ResolutionReport, signal: AbortSignal): Promise<PhotoPlacement[]> {
  const images = printedImages(scene);
  const sources = [...new Set(images.map(image => image.key))];
  const dimensions = new Map<string, Size | null>();
  for (let index = 0; index < sources.length; index += 2) {
    signal.throwIfAborted();
    await Promise.all(sources.slice(index, index + 2).map(async key => {
      try { dimensions.set(key, await photoDimensions(photoUrl(scene.images, key))); }
      catch { dimensions.set(key, null); }
    }));
  }
  signal.throwIfAborted();
  return images.map(placement => {
    const {key, axes, entry} = placement;
    const pixels = dimensions.get(key) ?? null;
    const [a, b, c, d] = axes;
    return {...placement, pixels, width: Math.hypot(a, b) / 72, height: Math.hypot(c, d) / 72,
      ppi: pixels ? effectivePpi(axes, pixels) : null,
      name: scene.imageNames?.[key] ?? samplePhotos[key] ?? entry.name};
  });
}
