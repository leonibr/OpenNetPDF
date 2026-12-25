import type {SceneLayer} from './scene-model.js';

type Layer = Pick<SceneLayer, 'id' | 'kind' | 'locked' | 'masterLayer'>;
export type LayerMove = 'front' | 'back' | 'forward' | 'backward';

// Scene order runs back to front. The layer list displays that order in reverse.
export const masterPlacement = (item: Layer) => item.masterLayer === 'under' ? 'under' : 'over';
export const movableLayer = (item: Layer) => !item.locked && item.kind !== 'paper';

export function orderLayers<Item extends Layer>(items: readonly Item[], ids: ReadonlySet<string>, move: LayerMove, master: boolean) {
  const next = items.slice();
  const placements = master ? ['under', 'over'] : [null];
  for (const placement of placements) {
    const positions: number[] = [];
    const layers: Item[] = [];
    for (const [index, item] of items.entries()) {
      if (item.kind === 'paper' || (master && masterPlacement(item) !== placement)) continue;
      positions.push(index);
      layers.push(item);
    }
    const chosen = (item: Layer) => ids.has(item.id) && movableLayer(item);
    if (move === 'front' || move === 'back') {
      const moving = layers.filter(chosen), stationary = layers.filter(item => !chosen(item));
      const ordered = move === 'front' ? [...stationary, ...moving] : [...moving, ...stationary];
      for (const [index, position] of positions.entries()) next[position] = ordered[index];
    } else {
      const step = move === 'forward' ? 1 : -1;
      for (let index = step > 0 ? layers.length - 2 : 1; index >= 0 && index < layers.length; index -= step) {
        if (chosen(layers[index]) && layers[index + step] && !chosen(layers[index + step]))
          [layers[index], layers[index + step]] = [layers[index + step], layers[index]];
      }
      for (const [index, position] of positions.entries()) next[position] = layers[index];
    }
  }
  return next;
}

export function dropLayers<Item extends Layer>(items: readonly Item[], ids: ReadonlySet<string>, target: Item, above: boolean, master: boolean) {
  if (ids.has(target.id) || (target.kind === 'paper' && !above)) return null;
  const placement = masterPlacement(target);
  const moving = items.filter(item => ids.has(item.id));
  if (!moving.length || moving.some(item => !movableLayer(item)
    || (master && masterPlacement(item) !== placement))) return null;
  const next = items.filter(item => !ids.has(item.id));
  const position = next.indexOf(target);
  if (position === -1) return null;
  next.splice(position + (above ? 1 : 0), 0, ...moving);
  return next;
}
