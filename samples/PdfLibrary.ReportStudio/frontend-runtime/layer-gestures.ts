import {dropLayers, masterPlacement, movableLayer, type LayerMove} from './layer-order.js';
import type {SceneLayer} from './scene-model.js';

type LayerScope = {owner: object; items: readonly SceneLayer[]; selected: ReadonlySet<string>; master: boolean};
type Options = {
  nav: HTMLElement; scope: () => LayerScope | null;
  move: (move: LayerMove, ids: ReadonlySet<string>) => void;
  apply: (items: SceneLayer[], ids: ReadonlySet<string>) => void;
};
type Position = {row: HTMLElement; above: boolean; next: SceneLayer[]};
type Drag = {
  owner: object; ids: ReadonlySet<string>; master: boolean; marker: HTMLElement | null;
  frame: number | null; x: number; y: number; speed: number;
};

const keyboardMoves = new Map<string, LayerMove>([
  ['ArrowUp', 'forward'], ['ArrowDown', 'backward'], ['Home', 'front'], ['End', 'back']
]);

export function layerGestures({nav, scope, move, apply}: Options) {
  let drag: Drag | null = null;

  function dropAt(element: EventTarget | null, y: number): Position | null {
    const current = scope();
    if (!drag || !current || current.owner !== drag.owner || !(element instanceof Element)) return null;
    const row = element.closest<HTMLElement>('.layer[data-layer-id]');
    if (!row || !nav.contains(row)) return null;
    const target = current.items.find(item => item.id === row.dataset.layerId);
    if (!target) return null;
    const box = row.getBoundingClientRect();
    const above = y < box.top + box.height / 2;
    const next = dropLayers(current.items, drag.ids, target, above, drag.master);
    return next && {row, above, next};
  }

  function markDrop(drop: Position | null) {
    if (!drag) return;
    drag.marker?.classList.remove('layer-drop-above', 'layer-drop-below');
    drag.marker = drop?.row ?? null;
    if (drop) drop.row.classList.add(drop.above ? 'layer-drop-above' : 'layer-drop-below');
  }

  function stopScroll() {
    if (!drag) return;
    if (drag.frame !== null) cancelAnimationFrame(drag.frame);
    drag.frame = null;
    drag.speed = 0;
  }

  function scroll() {
    if (!drag) return;
    if (scope()?.owner !== drag.owner) { clear(); return; }
    const before = nav.scrollTop;
    nav.scrollTop += drag.speed;
    if (nav.scrollTop === before) { stopScroll(); return; }
    const {x, y} = drag;
    markDrop(dropAt(nav.ownerDocument.elementFromPoint(x, y), y));
    drag.frame = requestAnimationFrame(scroll);
  }

  function clear() {
    if (!drag) return;
    stopScroll();
    markDrop(null);
    drag = null;
    for (const row of nav.querySelectorAll('.layer-dragging')) row.classList.remove('layer-dragging');
  }

  return {
    key(event: KeyboardEvent, layer: SceneLayer) {
      const action = keyboardMoves.get(event.key);
      if (!event.altKey || !action) return;
      const current = scope();
      if (!current) return;
      event.preventDefault();
      event.stopPropagation();
      move(action, current.selected.has(layer.id) ? current.selected : new Set([layer.id]));
      const row = [...nav.querySelectorAll<HTMLElement>('.layer')].find(candidate => candidate.dataset.layerId === layer.id);
      row?.querySelector<HTMLElement>('.layer-name')?.focus({preventScroll: true});
      row?.scrollIntoView({block: 'nearest'});
    },
    begin(event: DragEvent, layer: SceneLayer) {
      clear();
      const current = scope(), transfer = event.dataTransfer;
      if (!current || !transfer || !movableLayer(layer)) return;
      const {owner, items, selected, master} = current;
      const candidates = selected.has(layer.id) ? items.filter(entry => selected.has(entry.id)) : [layer];
      const ids = new Set(candidates.filter(entry => movableLayer(entry)
        && (!master || masterPlacement(entry) === masterPlacement(layer))).map(entry => entry.id));
      drag = {owner, ids, master, marker: null, frame: null, x: 0, y: 0, speed: 0};
      transfer.effectAllowed = 'move';
      transfer.setData('application/x-folio-layer', layer.id);
      const preview = event.currentTarget instanceof Element && event.currentTarget.closest('.layer');
      if (preview) transfer.setDragImage(preview, 14, 14);
      for (const row of nav.querySelectorAll<HTMLElement>('.layer'))
        if (row.dataset.layerId && ids.has(row.dataset.layerId)) row.classList.add('layer-dragging');
    },
    over(event: DragEvent) {
      if (!drag) return;
      if (scope()?.owner !== drag.owner) { clear(); return; }
      const drop = dropAt(event.target, event.clientY);
      markDrop(drop);
      drag.x = event.clientX;
      drag.y = event.clientY;
      const box = nav.getBoundingClientRect();
      const speed = drag.y < box.top + 30 ? -8 : drag.y > box.bottom - 30 ? 8 : 0;
      if (!speed) stopScroll();
      else {
        drag.speed = speed;
        if (drag.frame === null) drag.frame = requestAnimationFrame(scroll);
      }
      event.preventDefault();
      if (event.dataTransfer) event.dataTransfer.dropEffect = drop ? 'move' : 'none';
    },
    leave(event: DragEvent) {
      if (!(event.relatedTarget instanceof Node) || !nav.contains(event.relatedTarget)) {
        stopScroll();
        markDrop(null);
      }
    },
    drop(event: DragEvent) {
      if (!drag) return;
      const {ids} = drag;
      const drop = dropAt(event.target, event.clientY);
      clear();
      if (!drop) return;
      event.preventDefault();
      apply(drop.next, ids);
    },
    clear
  };
}
