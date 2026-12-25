import {convertibleItem} from './graphics.js';
import {masterPlacement, movableLayer, type LayerMove} from './layer-order.js';
import {layerHidden} from './layer-visibility.js';
import {itemMatrix} from './navigation.js';
import {captionedItems} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, Size} from './scene-model.js';
import {newItem} from './scene.js';
import {mergeTextLines} from './text-frame-merge.js';
import {editableWatermark} from './watermark-editor.js';

export const layerMoves: readonly {label: string; move: LayerMove}[] = [
  {label: 'Backward', move: 'backward'}, {label: 'Forward', move: 'forward'},
  {label: 'Send to back', move: 'back'}, {label: 'Bring to front', move: 'front'}
];

export type SelectionCommand =
  | {type: 'group' | 'duplicate' | 'delete' | 'combine' | 'photo-mask' | 'create-graphic' | 'edit-group' | 'ungroup' | 'edit-watermark'}
  | {type: 'order'; move: LayerMove}
  | {type: 'style'; id: string};

export function selectionActions(report: EditableProject, entries: readonly SceneLayer[], scopeSize: Size) {
  const single = entries.length === 1 ? entries[0] : undefined;
  if (!entries.length || single?.locked) return null;
  const multiple = !single;
  return {multiple, ids: entries.map(entry => entry.id), canOrder: entries.some(movableLayer),
    canCombine: multiple && entries.every(item => item.kind === 'text'),
    canMask: entries.length === 2 && entries.some(item => item.vector?.closed) && entries.some(item => item.kind === 'image')
      && entries.every(item => !item.locked),
    canMakeGraphic: entries.every(item => !item.locked && convertibleItem(item)) && (multiple || !single?.graphicId),
    canEditGroup: !!single?.children && !layerHidden(single, report.tables),
    canUngroup: !!single?.children?.length,
    canEditWatermark: Boolean(single && editableWatermark(single, scopeSize.width, single.sourceHeight ?? scopeSize.height)),
    styles: multiple && entries.every(item => item.textBlock && !item.locked) ? report.paragraphStyles : null};
}

export type SelectionActions = NonNullable<ReturnType<typeof selectionActions>>;

function sameMasterPlacement(items: SceneLayer[], master: boolean) {
  return !master || new Set(items.map(masterPlacement)).size <= 1;
}

export function planGroup(items: SceneLayer[], selection: SceneLayer[], master: boolean) {
  const movable = selection.filter(entry => !entry.locked);
  if (movable.length < 2) return;
  const entries = captionedItems(items, movable);
  if (!sameMasterPlacement(entries, master))
    return {error: 'Give the selected objects the same master placement before grouping.'};
  const group: SceneLayer = {...newItem('group', 'Group (' + entries.length + ' objects)', []), children: entries};
  if (master) group.masterLayer = masterPlacement(entries[0]);
  const included = new Set(entries);
  const top = entries.at(-1);
  const next = items.flatMap(item => item === top ? [group] : included.has(item) ? [] : [item]);
  return {entry: group, items: next};
}

export function planUngroup(items: SceneLayer[], group: SceneLayer, master: boolean) {
  const index = items.indexOf(group);
  const children = group.children;
  if (index < 0 || !children?.length || group.locked) return;
  if (group.visibilityRule && children.some(child => child.visibilityRule))
    return {error: 'Remove the group rule or its child rules before ungrouping.'};
  const transform = itemMatrix(group);
  const next = items.slice();
  next.splice(index, 1, ...children);
  const placements = children.map(child => {
    const {a, b, c, d, e, f} = transform.multiply(itemMatrix(child));
    return {child, basis: [a, b, c, d, e, f].map(value => Number(value.toFixed(6)))};
  });
  return {items: next, children, apply() {
    for (const {child, basis} of placements) {
      Object.assign(child, {basis, x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1});
      child.hidden ||= group.hidden;
      if (group.visibilityRule) child.visibilityRule = {...group.visibilityRule};
      child.sourceHeight ??= group.sourceHeight;
      if (master) child.masterLayer = masterPlacement(group);
    }
  }};
}

export function planCombineLines(layers: SceneLayer[], selection: SceneLayer[], master: boolean,
  height: (entry: SceneLayer) => number) {
  const first = layers.indexOf(selection[0]);
  const contiguous = first >= 0 && selection.every((entry, index) => entry === layers[first + index]);
  if (!contiguous || !sameMasterPlacement(selection, master)) return null;
  const frame = mergeTextLines(selection, height);
  if (!frame) return null;
  const items = layers.slice();
  items.splice(first, selection.length, frame);
  return {frame, items};
}
