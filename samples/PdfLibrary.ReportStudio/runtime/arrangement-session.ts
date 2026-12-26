import {arrangeObjects} from './alignment.js';
import {planCombineLines, planGroup, planUngroup} from './object-arrangement.js';
import {planObjectResize, type resizeGeometry} from './object-transform.js';
import {safeArea} from './page-layout.js';
import type {Rect, SceneLayer, ScenePage, Size} from './scene-model.js';

type Location = {
  items: SceneLayer[];
  selected: ReadonlySet<string>;
  owner: ScenePage;
  inGroup: boolean;
  master: boolean;
  blocked: boolean;
  dragging: boolean;
};
type Options = {
  current: () => Location | null;
  painted: (id: string) => boolean;
  bounds: (id: string) => Rect | null;
  geometry: (entry: SceneLayer) => ReturnType<typeof resizeGeometry>;
  canResize: (entry: SceneLayer) => boolean;
  layerHeight: (entry: SceneLayer) => number;
  refresh: (entry: SceneLayer) => void;
  replace: (items: SceneLayer[], selection: readonly SceneLayer[]) => void;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
  repaint: () => void;
};

function selectedLayers({items, selected}: Location) {
  return items.filter(entry => selected.has(entry.id));
}

export function arrangementSession(options: Options) {
  let key: string | null = null;

  function select(location = options.current()) {
    if (!location) return [];
    const layers = new Map(selectedLayers(location).map(entry => [entry.id, entry]));
    return [...location.selected].map(id => layers.get(id)).filter((entry): entry is SceneLayer =>
      Boolean(entry && !entry.hidden && entry.kind !== 'paper' && options.painted(entry.id)));
  }

  function setKey(value: string | null) {
    if (key === value) return;
    key = value;
    options.repaint();
  }

  function arrange(action: string, reference: string, key: string | null) {
    const location = options.current();
    if (!location || location.blocked) return;
    const selection = select(location), {owner, inGroup} = location;
    const objects = selection.flatMap(entry => {
      const box = options.bounds(entry.id);
      return box ? [{id: entry.id, locked: entry.locked || Boolean(entry.captionAnchor), box}] : [];
    });
    const page = inGroup ? null : {x: 0, y: 0, width: owner.width, height: owner.height};
    const moves = arrangeObjects(objects, action, reference, key, page, inGroup ? null : safeArea(owner))
      .filter(move => Math.abs(move.delta) >= .000001);
    if (!moves.length) return;
    const byId = new Map(selection.map(entry => [entry.id, entry]));
    options.change(() => {
      for (const {id, axis, delta} of moves) {
        const entry = byId.get(id);
        if (entry) entry[axis] = Number((entry[axis] + delta).toFixed(6));
      }
    }, 'Objects arranged');
  }

  function match(axis: keyof Size, key: string, proportional: boolean) {
    const location = options.current();
    if (!location || location.blocked || location.dragging || (axis !== 'width' && axis !== 'height')) return;
    const selection = select(location);
    const source = selection.find(entry => entry.id === key);
    const size = source && options.geometry(source)?.dimensions[axis];
    if (size == null || !Number.isFinite(size) || size <= 0) return;
    const edits: {entry: SceneLayer; edit: NonNullable<ReturnType<typeof planObjectResize>>}[] = [];
    for (const entry of selection) {
      if (entry === source || entry.locked || entry.captionAnchor || !options.canResize(entry)) continue;
      const geometry = options.geometry(entry);
      if (!geometry?.dimensions[axis]) continue;
      const edit = planObjectResize(entry, geometry, axis, size, proportional === true, {x: 0, y: 0});
      if (!edit || !Number.isFinite(edit.size) || Math.abs(edit.size - size) > .01) {
        options.feedback('The key ' + axis + ' is outside the resize limits for ' + entry.name + '.');
        return;
      }
      if (edit.changed) edits.push({entry, edit});
    }
    if (!edits.length) return;
    options.change(() => {
      for (const {entry, edit} of edits) {
        edit.apply();
        if (edit.reflow) options.refresh(entry);
      }
    }, axis === 'width' ? 'Widths matched' : 'Heights matched');
  }

  function group() {
    const location = options.current();
    if (!location || location.blocked) return;
    const plan = planGroup(location.items, selectedLayers(location), location.master);
    if (!plan) return;
    if (plan.error !== undefined) {options.feedback(plan.error); return;}
    options.change(() => options.replace(plan.items, [plan.entry]), 'Objects grouped');
  }

  function ungroup(entry: SceneLayer) {
    const location = options.current();
    if (!location || location.blocked) return;
    const plan = planUngroup(location.items, entry, location.master);
    if (!plan) return;
    if (plan.error !== undefined) {options.feedback(plan.error); return;}
    options.change(() => {
      plan.apply();
      options.replace(plan.items, plan.children);
    }, 'Group expanded');
  }

  function combine() {
    const location = options.current();
    if (!location || location.blocked) return;
    const plan = planCombineLines(location.items, selectedLayers(location), location.master, options.layerHeight);
    if (!plan) {
      options.feedback('Choose consecutive text layers with a common alignment, size, and regular line spacing.');
      return;
    }
    options.change(() => options.replace(plan.items, [plan.frame]), 'Text lines combined into one frame');
  }

  return {get key() { return key; }, select, setKey, arrange, match, group, ungroup, combine};
}
