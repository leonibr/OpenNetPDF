import type {SceneLayer, ScenePage, SharedGraphic} from './scene-model.js';

type ItemOwner = {items: SceneLayer[]};
type GraphicReport = {pages: ItemOwner[]; masters: ItemOwner[]; graphics: ItemOwner[]};
type Metrics = {count: number; depth: number};
const maxCommands = 180000;
const maxDepth = 13;

export const maxGraphics = 24;
export const graphicInset = 12;

export function* walkItems(items: readonly SceneLayer[]): Generator<SceneLayer> {
  for (const item of items) {
    yield item;
    if (item.children?.length) yield* walkItems(item.children);
  }
}

export function graphicClosure<Graphic extends SharedGraphic>(items: readonly SceneLayer[], graphics: readonly Graphic[]) {
  const found = new Map<string, Graphic>();
  function collect(entries: readonly SceneLayer[]) {
    for (const entry of walkItems(entries)) {
      if (!entry.graphicId || found.has(entry.graphicId)) continue;
      const graphic = graphics.find(candidate => candidate.id === entry.graphicId);
      if (!graphic) continue;
      found.set(graphic.id, graphic);
      collect(graphic.items);
    }
  }
  collect(items);
  return [...found.values()];
}

export function graphicUseCount(scene: GraphicReport, id: string) {
  let count = 0;
  for (const owner of [...scene.pages, ...scene.masters, ...scene.graphics])
    for (const item of walkItems(owner.items)) if (item.graphicId === id) count++;
  return count;
}

export function convertibleItem(item: SceneLayer) {
  return [...walkItems([item])].every(entry => !entry.tableFrame && !entry.contents && !entry.textBlock?.thread
    && !entry.textBlock?.binding && !entry.figure?.linked && !entry.figure?.dispatchId
    && !entry.chart?.dispatchSource && !entry.dispatchTotalSource && !entry.reserveStudy && !entry.leafSpecimen
    && !entry.specimenResults && entry.kind !== 'paper');
}

export function drawingHeight(item: SceneLayer, owner: Pick<ScenePage, 'height'> & Partial<ItemOwner>) {
  if (item.sourceHeight != null) return item.sourceHeight;
  function inherited(items: SceneLayer[], height: number): number | null {
    for (const entry of items) {
      if (entry === item) return height;
      if (!entry.children?.length) continue;
      const nested = inherited(entry.children, entry.sourceHeight ?? height);
      if (nested != null) return nested;
    }
    return null;
  }
  return inherited(owner.items ?? [], owner.height) ?? owner.height;
}

export function importGraphics<Graphic extends SharedGraphic>(source: readonly Graphic[], destination: readonly SharedGraphic[], sameProject: boolean) {
  const ids = new Map<string, string>(), copies: Graphic[] = [];
  const names = new Set(destination.map(graphic => graphic.name.toLowerCase()));
  for (const graphic of source) {
    if (sameProject && destination.some(candidate => candidate.id === graphic.id)) continue;
    const copy = structuredClone(graphic);
    const id = sameProject ? copy.id : crypto.randomUUID();
    ids.set(graphic.id, id);
    copy.id = id;
    for (let number = 2; names.has(copy.name.toLowerCase()); number++) {
      const suffix = ' ' + number;
      copy.name = graphic.name.slice(0, 60 - suffix.length) + suffix;
    }
    names.add(copy.name.toLowerCase());
    copies.push(copy);
  }
  if (destination.length + copies.length > maxGraphics)
    throw Error('The project has reached its 24 reusable graphics limit.');
  return {copies, ids};
}

export function validGraphicGraph(pages: readonly ScenePage[], masters: readonly ScenePage[], graphics: readonly SharedGraphic[]) {
  const definitions = new Map(graphics.map(graphic => [graphic.id, graphic]));
  const cache = new Map<string, Metrics>(), active = new Set<string>();
  function measure(items: readonly SceneLayer[]): Metrics {
    let count = 0, depth = 0;
    for (const item of items) {
      const nested = item.graphicId ? template(item.graphicId) : measure(item.children || []);
      count += 1 + item.commands.length + nested.count;
      depth = Math.max(depth, nested.depth + 1);
      if (count > maxCommands || depth > maxDepth) throw Error();
    }
    return {count, depth};
  }
  function template(id: string): Metrics {
    if (active.has(id)) throw Error();
    const known = cache.get(id);
    if (known) return known;
    const definition = definitions.get(id);
    if (!definition) throw Error();
    active.add(id);
    const metrics = measure(definition.items);
    active.delete(id);
    cache.set(id, metrics);
    return metrics;
  }
  try {
    let total = 0;
    for (const graphic of graphics) total += template(graphic.id).count;
    for (const master of masters) total += measure(master.items).count;
    for (const page of pages) {
      total += measure(page.items).count;
      if (page.masterId) total += measure(masters.find(master => master.id === page.masterId)?.items || []).count;
      if (total > maxCommands) return false;
    }
    return total <= maxCommands;
  } catch {
    return false;
  }
}
