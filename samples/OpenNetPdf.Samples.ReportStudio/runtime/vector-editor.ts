import {applyCrop, beginCrop, photoPositionLimit, validPhotoPlacement} from './crop.js';
import {itemMatrix} from './navigation.js';
import {uniqueStyleName} from './paragraph-styles.js';
import {revisePathAppearance, type PathAppearanceCommand} from './path-appearance.js';
import {geometryState, maxOutlineAnchors, revisedOutline, revisedVectorGeometry, type PathGeometryEdit} from './path-geometry.js';
import type {PhotoCommand} from './photo-model.js';
import type {EditableProject} from './project-state.js';
import {newItem, svg} from './scene.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {applyShapeStyle, hasShapeOverrides, maxShapeStyles, shapeAppearance, shapeStyleSelection, styledShapes, validShapeStyleName} from './shape-styles.js';
import type {VectorAnchor, VectorFade, VectorShape} from './vector-model.js';
import {closedPathPoints, maxFadeLayers, pathCommands, pathData, svgPath, transformPoints, validFade, vectorCommands} from './vectors.js';

type NodeSelection = {id: string; index: number};
export type ShapeStyleCommand = 'apply' | 'save' | 'rename' | 'update' | 'reset' | 'delete';
type Location = {
  report: EditableProject;
  owner: ScenePage;
  selection: readonly SceneLayer[];
  root: SVGSVGElement;
  tool: string;
  picked: NodeSelection | null;
  blocked: boolean;
  dragging: boolean;
};
type Options = {
  current: () => Location;
  layerHeight: (entry: SceneLayer) => number;
  layerItems: () => SceneLayer[];
  replaceLayers: (items: SceneLayer[], selected: SceneLayer) => void;
  useTool: (tool: 'select' | 'nodes' | 'gradient') => void;
  pick: (node: NodeSelection | null) => void;
  repaintInspector: () => void;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
};

const round = (value: number) => Number(value.toFixed(6));

export function completePenPath(points: VectorAnchor[], closed: boolean, height: number) {
  if (points.length < (closed ? 3 : 2)) return null;
  const vector: VectorShape = {points, closed, color: '#2457d6'};
  return {...newItem('vector', closed ? 'Vector shape' : 'Vector line', vectorCommands(vector, height)), vector};
}

function measureMask(root: SVGSVGElement, points: readonly VectorAnchor[], height: number) {
  const outline = pathCommands(points, true, height);
  if (outline.some(command => command.values.some(value => !Number.isFinite(value) || Math.abs(value) > photoPositionLimit))) return null;
  const measure = svg('path', {d: pathData(outline), visibility: 'hidden'});
  root.append(measure);
  try {
    const {x, y, width, height} = measure.getBBox();
    if (width < 1 || height < 1) return null;
    const frame = [x, y, x + width, y + height].map(round);
    return frame.every(value => Number.isFinite(value) && Math.abs(value) <= photoPositionLimit) ? {outline, frame} : null;
  } finally {
    measure.remove();
  }
}

export function shapeStylePanelState(report: EditableProject, entries: readonly SceneLayer[]) {
  const shapes = shapeStyleSelection(entries);
  const [first] = shapes;
  if (!first) return null;
  const single = shapes.length === 1;
  const styles = report.shapeStyles.filter(style => style.appearance.closed === first.vector.closed);
  const mixed = shapes.some(entry => entry.shapeStyleId !== first.shapeStyleId);
  const style = mixed ? null : styles.find(candidate => candidate.id === first.shapeStyleId) ?? null;
  return {single, mixed, styles, style, canSave: report.shapeStyles.length < maxShapeStyles,
    overridden: !!(single && style && hasShapeOverrides(first, style)),
    useCount: single && style ? [...styledShapes(report, style.id)].length : 0};
}

export function vectorEditor(options: Options) {
  const {current, layerHeight, change, feedback} = options;

  function maskPoints(entry: SceneLayer) {
    const crop = entry.crop;
    if (entry.kind !== 'image' || crop?.mask !== 'original' || !Array.isArray(crop.outline)
      || crop.outline.length > maxOutlineAnchors + 2) return null;
    return closedPathPoints(crop.outline, layerHeight(entry));
  }

  function reviseMask(entry: SceneLayer, points: readonly VectorAnchor[], image: PhotoCommand) {
    if (!entry.crop) return null;
    const placement = entry.crop.placement ?? image.values;
    if (!validPhotoPlacement(placement)) return null;
    const mask = measureMask(current().root, points, layerHeight(entry));
    return mask ? {...entry.crop, ...mask, placement: placement.slice()} : null;
  }

  function geometry(entry: SceneLayer) {
    if (entry.vector) return entry.vector;
    const points = maskPoints(entry);
    return points ? {points, closed: true} : null;
  }

  function panels(entry: SceneLayer | null, editing: boolean, picked: NodeSelection | null) {
    if (!entry || entry.locked) return {geometry: null, appearance: null, fade: null};
    const {id, vector} = entry;
    const path = geometry(entry);
    const settings = vector?.closed && !vector.noFill ? vector.fade : null;
    return {
      geometry: path ? geometryState(id, path, vector, editing, picked?.id === id ? picked.index : undefined) : null,
      appearance: vector ? {id, vector} : null,
      fade: settings ? {id, settings, maxLayers: maxFadeLayers} : null
    };
  }

  function target(id: string, allowDrag = true) {
    const location = current();
    const [entry, extra] = location.selection;
    return !location.blocked && (allowDrag || !location.dragging) && !extra && entry?.id === id && !entry.locked
      ? {entry, location} : null;
  }

  function editGeometry(id: string, command: PathGeometryEdit) {
    const selected = target(id, false);
    if (!selected) return;
    const {entry, location: {tool, picked}} = selected;
    const path = geometry(entry);
    if (!path) return;
    if (command.type === 'nodes') {
      options.useTool(tool === 'nodes' ? 'select' : 'nodes');
      options.repaintInspector();
      return;
    }
    if (command.type === 'select-point') {
      if (tool !== 'nodes' || !Number.isInteger(command.index) || !path.points[command.index]) return;
      options.pick({id, index: command.index});
      options.repaintInspector();
      return;
    }
    if ('index' in command && (tool !== 'nodes' || picked?.id !== id || picked.index !== command.index)) return;
    if (command.type === 'replace' && command.value === svgPath(path.points, path.closed)) return;
    const resetPoint = command.type === 'replace' || command.type === 'remove-point';
    if (entry.vector) {
      const result = revisedVectorGeometry(entry.vector, command);
      if (!result) {
        if (command.type === 'replace') feedback('Use one path with matching closure and absolute M, L, C, and Z commands.');
        else if (command.type === 'move-point') feedback('Enter a point within the supported path coordinates.');
        return;
      }
      const {vector, message} = result;
      const commands = vectorCommands(vector, layerHeight(entry));
      change(() => {
        entry.vector = vector;
        entry.commands = commands;
        if (command.type === 'toggle-closed') {
          delete entry.shapeStyleId;
          if (!vector.closed) delete entry.textWrap;
        }
        if (resetPoint) options.pick(null);
      }, message);
      return;
    }
    if (command.type !== 'replace' && !('index' in command)) return;
    const points = revisedOutline(path, command);
    const image = entry.commands.find(candidate => candidate.op === 'image');
    const crop = points && image && reviseMask(entry, points, image);
    const key = image?.text;
    if (!crop || !key) {
      feedback(command.type === 'replace' ? 'Use one closed mask path with a visible area and absolute M, L, C, and Z commands.'
        : 'The edited mask needs a visible area within the supported path coordinates.');
      return;
    }
    change(() => {
      entry.crop = crop;
      applyCrop(entry, key);
      if (resetPoint) options.pick(null);
    }, 'Photo mask updated');
  }

  function editAppearance(id: string, command: PathAppearanceCommand) {
    const entry = target(id)?.entry;
    if (!entry?.vector) return;
    if (command.type === 'draw-direction') {
      if (entry.vector.closed && !entry.vector.noFill && entry.vector.gradient) options.useTool('gradient');
      return;
    }
    const vector = revisePathAppearance(entry.vector, command);
    if (!vector) return;
    const commands = vectorCommands(vector, layerHeight(entry));
    change(() => {
      entry.vector = vector;
      entry.commands = commands;
    }, 'Path appearance updated');
  }

  function editFade(id: string, updates: Partial<VectorFade>) {
    const entry = target(id)?.entry, vector = entry?.vector;
    if (!entry || !vector?.closed || !vector.fade || vector.noFill) return;
    const fade = {...vector.fade, ...updates};
    if (!validFade(fade)) return;
    change(() => {
      vector.fade = fade;
      entry.commands = vectorCommands(vector, layerHeight(entry));
    }, 'Stacked fade updated');
  }

  function maskSelection() {
    const {selection, root, blocked} = current();
    if (blocked) return;
    const vector = selection.find(entry => entry.vector?.closed);
    const photo = selection.find(entry => entry.kind === 'image');
    const image = photo?.commands.find(command => command.op === 'image');
    const key = image?.text;
    if (!vector?.vector || !photo || !image || !key) return;
    const points = transformPoints(vector.vector.points, itemMatrix(photo).inverse().multiply(itemMatrix(vector)));
    const mask = measureMask(root, points, layerHeight(photo));
    if (!mask) {
      feedback('The path mask needs a visible area.');
      return;
    }
    change(() => {
      const crop = beginCrop(photo, image, mask.frame);
      const previous = photo.crop;
      photo.crop = {...crop, outline: mask.outline, mask: 'original', focusX: .5, focusY: .5,
        aspect: previous?.aspect || crop.aspect, ...(previous?.placement ? {placement: previous.placement.slice()} : {})};
      applyCrop(photo, key);
      options.replaceLayers(options.layerItems().filter(entry => entry !== vector), photo);
    }, 'Photo clipped to the drawn path');
  }

  function shapeStyle(command: ShapeStyleCommand, value?: string) {
    const {selection, report, owner, blocked} = current();
    if (blocked) return;
    const shapes = shapeStyleSelection(selection), [first] = shapes;
    if (!first) return;
    const style = report.shapeStyles.find(candidate => candidate.id === first.shapeStyleId);
    if (command === 'apply') {
      const choice = report.shapeStyles.find(candidate => candidate.id === value);
      if (value && choice?.appearance.closed !== first.vector.closed) return;
      change(() => {
        for (const entry of shapes) {
          if (choice) applyShapeStyle(entry, owner, choice);
          else delete entry.shapeStyleId;
        }
      }, choice ? 'Shape style applied' : 'Shape style detached');
      return;
    }
    if (shapes.length !== 1) return;
    if (command === 'save' && report.shapeStyles.length < maxShapeStyles) {
      const definition = {id: crypto.randomUUID(), name: uniqueStyleName(report.shapeStyles, 'Shape style'), appearance: shapeAppearance(first)};
      change(() => {
        report.shapeStyles.push(definition);
        first.shapeStyleId = definition.id;
      }, 'Shape style created');
      return;
    }
    if (!style) return;
    if (command === 'rename') {
      const name = value?.trim();
      if (!validShapeStyleName(name) || report.shapeStyles.some(candidate => candidate !== style
        && candidate.name.toLowerCase() === name.toLowerCase())) {
        feedback('Enter a unique shape style name.');
        return;
      }
      if (name !== style.name) change(() => { style.name = name; }, 'Shape style renamed');
    } else if (command === 'reset' && hasShapeOverrides(first, style)) {
      change(() => applyShapeStyle(first, owner, style), 'Shape appearance reset');
    } else if (command === 'update' && hasShapeOverrides(first, style)) {
      change(() => {
        const previous = style.appearance;
        style.appearance = shapeAppearance(first);
        for (const {entry, owner} of styledShapes(report, style.id))
          if (entry !== first) applyShapeStyle(entry, owner, style, previous);
      }, 'Shape style updated');
    } else if (command === 'delete') {
      change(() => {
        for (const {entry} of styledShapes(report, style.id)) delete entry.shapeStyleId;
        report.shapeStyles = report.shapeStyles.filter(candidate => candidate !== style);
      }, 'Shape style deleted');
    }
  }

  return {maskPoints, reviseMask, panels, editGeometry, editAppearance, editFade, maskSelection, shapeStyle};
}
