import type {MoveOrigin} from './canvas-move.js';
import {captionPhotos} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {reflowTables, tableFrames} from './tables.js';
import {reflowText} from './text-layout.js';

type DragArtwork = {type: string; entry?: SceneLayer; entries?: readonly MoveOrigin[]};
type ReflowPlan = {
  caption: boolean;
  refreshSelection: boolean;
  text?: SceneLayer;
  tableId?: string;
  divider: boolean;
};
type Surfaces = ReadonlyMap<SceneLayer, () => void>;
type ReflowContext = {
  plan: ReflowPlan;
  report: EditableProject;
  active: Surfaces;
  facing?: Surfaces;
};
type ReflowOptions = {
  paper: Element;
  current: () => ReflowContext | null;
  recordRow: (owner: ScenePage) => number | undefined;
  refreshParagraph: (entry: SceneLayer) => void;
  drawSelection: () => void;
};

function containsWrapSource(items: readonly SceneLayer[], graphics: readonly ScenePage[]): boolean {
  const pending = [...items], seen = new Set<SceneLayer>();
  for (let entry = pending.pop(); entry; entry = pending.pop()) {
    if (seen.has(entry)) continue;
    seen.add(entry);
    if (entry.textWrap) return true;
    if (entry.children) pending.push(...entry.children);
    if (entry.graphicId) {
      const graphic = graphics.find(candidate => candidate.id === entry.graphicId);
      if (graphic) pending.push(...graphic.items);
    }
  }
  return false;
}

export function planCanvasReflow(drag: DragArtwork, items: SceneLayer[], graphics: readonly ScenePage[]): ReflowPlan | null {
  const {type, entry} = drag;
  if (type === 'table-divider') {
    const tableId = entry?.tableFrame?.tableId;
    return tableId ? {divider: true, caption: false, refreshSelection: true, tableId} : null;
  }

  const moving = entry ? [entry] : drag.entries?.map(record => record.entry) ?? [];
  if (!moving.length) return null;
  const resizing = type === 'frame';
  const text = (type === 'gutter' || resizing) && entry?.textBlock ? entry : undefined;
  const tableId = resizing ? entry?.tableFrame?.tableId : undefined;
  const rotatingText = type === 'rotate' && entry?.textBlock;
  const alignedText = moving.some(item => item.textBlock?.alignToBaselineGrid);
  const movingSet = new Set(moving);
  const caption = [...captionPhotos(items).values()].some(photo => photo && movingSet.has(photo));
  if (!resizing && !text && !rotatingText && !alignedText && !caption && !containsWrapSource(moving, graphics)) return null;
  return {divider: false, caption, refreshSelection: resizing || !!text, text, tableId};
}

export function canvasReflow({paper, current, recordRow, refreshParagraph, drawSelection}: ReflowOptions) {
  let pending: {plan: ReflowPlan; frame: number} | null = null;

  function cancel() {
    if (pending) cancelAnimationFrame(pending.frame);
    pending = null;
  }

  function schedule(plan: ReflowPlan | null, pointerId?: number) {
    if (!plan || pending?.plan === plan) return;
    cancel();
    if (!plan.divider && pointerId != null && !paper.hasPointerCapture(pointerId)) paper.setPointerCapture(pointerId);
    pending = {plan, frame: requestAnimationFrame(() => {
      pending = null;
      const context = current();
      if (context?.plan !== plan) return;
      const {report, active, facing} = context;
      const {tableId, text, divider} = plan;
      if (tableId) reflowTables(report);
      const changed = divider ? new Set<SceneLayer>() : reflowText(report, recordRow);
      if (text && !changed.has(text)) {
        refreshParagraph(text);
        changed.add(text);
      }
      if (tableId) for (const {item} of tableFrames(report, tableId)) changed.add(item);
      for (const entry of changed) {
        active.get(entry)?.();
        if (divider) facing?.get(entry)?.();
      }
      if (plan.refreshSelection) drawSelection();
    })};
  }

  function prepareTransfer() {
    const context = current();
    if (!context?.plan.caption) return;
    cancel();
    for (const entry of reflowText(context.report, recordRow)) context.active.get(entry)?.();
  }

  return {schedule, cancel, prepareTransfer};
}
