import {walkItems} from './graphics.js';
import {masterPlacement} from './layer-order.js';
import {conditionResult} from './layer-visibility.js';
import {itemMatrix} from './navigation.js';
import {planObjectTransform, resizeGeometry, type ObjectEdit} from './object-transform.js';
import {pointsPerUnit} from './page-layout.js';
import {captionedItems} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import type {Point, Rect, SceneLayer} from './scene-model.js';
import {selectionGeometry, selectionPivot} from './transform-handles.js';

type Location = {
  report: EditableProject;
  items: SceneLayer[];
  selection: SceneLayer[];
  blocked: boolean;
  master: boolean;
};
type Options = {
  current: () => Location | null;
  localBounds: (id: string) => Rect | null;
  bounds: (id: string) => Rect | null;
  painted: (id: string) => boolean;
  refreshParagraph: (entry: SceneLayer) => void;
  change: (edit: () => void, message?: string) => void;
  present: (state: ObjectInspectorState | null) => void;
  repaint: () => void;
};
export type ObjectInspectorState = {
  id: string;
  name: string;
  locked: boolean;
  layer?: 'under' | 'over';
  position: Point;
  dimensions: {width: number | null; height: number | null} | null;
  scaleX: number;
  scaleY: number;
  rotation: number;
  scalable: boolean;
  hasBounds: boolean;
  conditionHidden: boolean;
  captionAttached: boolean;
  units: typeof pointsPerUnit;
};
export type ObjectInspectorEdit = {id: string; edit: ObjectEdit};

export function canResizeArtwork(entry: SceneLayer) {
  for (const item of walkItems([entry])) if (item.leafSpecimen) return false;
  return true;
}

export function objectInspector(options: Options) {
  let pivot: Point | null = null;

  const geometry = (entry: SceneLayer) => resizeGeometry(entry, options.localBounds(entry.id));

  function position(entry: SceneLayer, local: Rect | null): Point {
    if (pivot && options.painted(entry.id)) return local ? selectionPivot(selectionGeometry(entry, local), pivot)
      : new DOMPoint().matrixTransform(itemMatrix(entry));
    return options.bounds(entry.id) ?? {x: entry.x, y: entry.y};
  }

  function present(entry: SceneLayer | null) {
    const location = options.current();
    if (!location || !entry) {
      options.present(null);
      return;
    }
    const local = !entry.locked ? options.localBounds(entry.id) : null;
    const scalable = canResizeArtwork(entry);
    const dimensions = (local && scalable ? resizeGeometry(entry, local) : null)?.dimensions;
    options.present({
      id: entry.id, name: entry.name, locked: Boolean(entry.locked),
      layer: location.master ? masterPlacement(entry) : undefined,
      position: local ? position(entry, local) : {x: entry.x, y: entry.y},
      scaleX: entry.scaleX * 100, scaleY: entry.scaleY * 100,
      rotation: Math.max(-360, Math.min(360, entry.rotation)), scalable, captionAttached: Boolean(entry.captionAnchor),
      conditionHidden: conditionResult(entry.visibilityRule, location.report.tables) === 'hidden',
      dimensions: dimensions ? {width: dimensions.width || null, height: dimensions.height || null} : null,
      hasBounds: Boolean(local && (local.width > 0 || local.height > 0)), units: pointsPerUnit
    });
  }

  function setPivot(value: Point | null) {
    if (value !== null && (![-1, 0, 1].includes(value?.x) || ![-1, 0, 1].includes(value?.y))) return;
    pivot = value;
    const selection = options.current()?.selection ?? [];
    present(selection.length === 1 ? selection[0] : null);
    options.repaint();
  }

  function editObject({id, edit}: ObjectInspectorEdit) {
    const location = options.current();
    if (!location || location.blocked || location.selection.length !== 1 || location.selection[0].id !== id) return;
    const {selection: [entry]} = location;
    if (edit.kind === 'name') {
      if (typeof edit.value === 'string') options.change(() => {entry.name = edit.value;});
      return;
    }
    if (edit.kind === 'unlock') {
      if (entry.locked) options.change(() => {entry.locked = false;});
      return;
    }
    if (entry.locked || entry.captionAnchor) return;
    if (edit.kind === 'layer') {
      const value = edit.value;
      if (location.master && (value === 'under' || value === 'over')) {
        options.change(() => {
          for (const layer of captionedItems(location.items, [entry])) layer.masterLayer = value;
        });
      }
      return;
    }
    if (edit.kind !== 'number') return;
    const local = options.localBounds(entry.id);
    const plan = planObjectTransform(entry, edit, local, position(entry, local), pivot, canResizeArtwork(entry));
    if (plan) options.change(() => {
      plan.apply();
      if (plan.reflow) options.refreshParagraph(entry);
    }, plan.message);
  }

  return {geometry, present, setPivot, edit: editObject, get pivot() { return pivot; }};
}
