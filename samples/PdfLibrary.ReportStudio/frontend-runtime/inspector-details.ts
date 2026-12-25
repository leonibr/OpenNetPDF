import {validPaintColor} from './paint-colors.js';
import {uniqueStyleName} from './paragraph-styles.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer} from './scene-model.js';
import {colorHex, parseColor} from './scene.js';
import {editablePath} from './vectors.js';

export type InspectorScope =
  | {kind: 'group'; id: string; name: string}
  | {kind: 'graphic' | 'master'; id: string; name: string};

export type DetailCommand =
  | {type: 'fill'; value: string}
  | {type: 'opacity'; value: number}
  | {type: 'edit-path' | 'edit-graphic' | 'detach-graphic' | 'back' | 'delete-master'}
  | {type: 'rename'; value: string};
type AppearanceEdit = Exclude<DetailCommand, {type: 'rename'}>;

function layerPaint(entry: SceneLayer) {
  if (entry.locked || entry.chart || entry.textBlock || entry.figure || entry.tableFrame || entry.specimenResults || entry.vector) return null;
  const colors = entry.commands.filter(command => command.op === 'rgb');
  if (!colors.length) return null;
  return {colors, alpha: entry.commands.find(command => command.op === 'alpha')};
}

export function inspectorDetails(report: EditableProject, entry: SceneLayer, height: number) {
  const paint = layerPaint(entry);
  const fill = paint ? {color: colorHex(paint.colors[0].values),
    opacity: paint.alpha ? Number((paint.alpha.values[0] * 100).toFixed(6)) : null,
    canEditPath: entry.kind === 'shape' && !!editablePath(entry.commands, height)} : null;
  const instance = !entry.locked && !!entry.graphicId && report.graphics.some(graphic => graphic.id === entry.graphicId);
  return fill || instance ? {id: entry.id, fill, instance} : null;
}

export type InspectorDetails = NonNullable<ReturnType<typeof inspectorDetails>>;

export function planBasicAppearance(entry: SceneLayer, edit: AppearanceEdit, height: number) {
  const paint = layerPaint(entry);
  if (!paint) return;
  if (edit.type === 'fill' && validPaintColor(edit.value)) {
    const color = parseColor(edit.value);
    return {apply() { for (const command of paint.colors) command.values = color.slice(); }};
  }
  if (edit.type === 'opacity' && Number.isFinite(edit.value)) {
    const alpha = paint.alpha;
    if (!alpha) return;
    const opacity = Number((Math.max(0, Math.min(1, edit.value / 100))).toFixed(6));
    return {apply() { alpha.values[0] = opacity; }};
  }
  if (edit.type === 'edit-path' && entry.kind === 'shape') {
    const vector = editablePath(entry.commands, height);
    if (vector) return {message: 'Path nodes and gradient controls available', apply() { entry.vector = vector; }};
  }
}

export function renameDefinition(report: EditableProject, scope: Extract<InspectorScope, {kind: 'graphic' | 'master'}>, value: string) {
  if (scope.kind === 'master') return value.trim().slice(0, 100) || 'Untitled master';
  return uniqueStyleName(report.graphics.filter(graphic => graphic.id !== scope.id),
    value.trim().slice(0, 60) || 'Untitled graphic');
}
