import {unionBounds} from './alignment.js';
import {dataTokens, expandDataSelection, referencedDataFields, type DataField, type DataText} from './data-text.js';
import {builtInCount} from './fonts.js';
import {graphicClosure, graphicInset, graphicUseCount, maxGraphics, validGraphicGraph, walkItems} from './graphics.js';
import {canExposeGraphicText, graphicSlots, graphicSlotText, graphicTextItems, maxGraphicSlots, maxGraphicSlotText,
  resolveGraphicSlot, validGraphicSlotText, validGraphicSlotValues} from './graphic-slots.js';
import {masterPlacement} from './layer-order.js';
import {safeArea} from './page-layout.js';
import {uniqueStyleName} from './paragraph-styles.js';
import {captionedItems, renewCaptionItemIds} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import type {Rect, SceneLayer, ScenePage, SharedGraphic, TextOffsets} from './scene-model.js';
import {newItem} from './scene.js';
import {readSvgPath, transformPoints, validStroke, vectorCommands} from './vectors.js';

type FieldDraft<Field extends DataField = DataField> = Field extends DataField ? Omit<Field, 'id'> : never;
type GraphicProject = Pick<EditableProject, 'pages' | 'masters' | 'graphics' | 'tables' | 'fonts'>;
type Scope = {owner: ScenePage; items: SceneLayer[]; trail: readonly string[]; master: boolean};
type GraphicCard = {id: string; name: string; count: number; canPlace: boolean; canDelete: boolean; preview: SVGSVGElement};
export type GraphicAction = 'place' | 'edit' | 'delete';
export type GraphicLibraryState = {cards: GraphicCard[]; command: (action: GraphicAction, id: string) => boolean};

type Slot = {id: string; title: string; shared: string; value?: string; multiline: boolean;
  pattern?: string; fields: number[]; issues: string[]};
export type GraphicSlotsState = {entryId: string; eligible: boolean; exposed: boolean; slots: Slot[];
  maxLength: number; maxFields: number; hasTables: boolean};
export type GraphicSlotEdit = {exposed: boolean} | {slotId: string; value: string | null} | {slotId: string; pattern: string}
  | {slotId: string; field: {id?: number; selection?: TextOffsets}};
type ArtworkPath = {
  name: string; path: string; closed: boolean; color: string; noFill: boolean; opacity: number;
  stroke?: {color: string; width: number; opacity: number; cap: string; join: string; pattern: 'solid'};
};
export type SvgArtwork = {name: string; width: number; height: number; paths: ArtworkPath[]};
export type SvgImport = {read: () => Promise<SvgArtwork>; finish: (error?: string) => void};

const round = (value: number) => Number(value.toFixed(6));

export function stageLayerStack<Page extends ScenePage>(pages: readonly Page[], owner: ScenePage, layers: SceneLayer[],
  trail: readonly string[]): Page[] {
  function replace(entries: SceneLayer[], depth: number): SceneLayer[] {
    if (depth === trail.length) return layers;
    return entries.map(entry => entry.id === trail[depth] && entry.children
      ? {...entry, children: replace(entry.children, depth + 1)} : entry);
  }
  return pages.map(page => page === owner ? {...page, items: replace(page.items, 0)} : page);
}

function validGraphicEdit(project: GraphicProject, {owner, trail}: Scope, items: SceneLayer[], extra?: SharedGraphic) {
  const definitions = extra ? [...project.graphics, extra] : project.graphics;
  return validGraphicGraph(stageLayerStack(project.pages, owner, items, trail),
    stageLayerStack(project.masters, owner, items, trail), stageLayerStack(definitions, owner, items, trail));
}

export function createGraphicPlan(project: GraphicProject, scope: Scope, selection: readonly SceneLayer[],
  bounds: (entry: SceneLayer) => Rect | null, height: number) {
  const {owner, items, master} = scope;
  const entries = captionedItems(items, selection);
  if (project.graphics.length >= maxGraphics) throw Error('The project supports up to ' + maxGraphics + ' reusable graphics.');
  if (master && new Set(entries.map(masterPlacement)).size > 1)
    throw Error('Give the selected objects the same master placement.');
  const boxes = entries.map(bounds).filter(box => box !== null);
  if (!boxes.length) throw Error('Select visible artwork to make a graphic.');
  const area = unionBounds(boxes);
  if (area.width <= 0 || area.height <= 0) throw Error('Select visible artwork to make a graphic.');
  const id = crypto.randomUUID();
  const preferred = entries.length === 1 ? entries[0].name.trim().slice(0, 60) : '';
  const name = uniqueStyleName(project.graphics, preferred || 'Reusable artwork');
  const x = round(area.x - graphicInset), y = round(area.y - graphicInset);
  const graphic: SharedGraphic = {id, name, width: owner.width, height, items: structuredClone(entries)};
  for (const entry of graphic.items) {
    entry.x = round(entry.x - x);
    entry.y = round(entry.y - y);
    delete entry.masterLayer;
  }
  const instance: SceneLayer = {...newItem('graphic', name, []), graphicId: id, x, y};
  if (master) instance.masterLayer = masterPlacement(entries[0]);
  const included = new Set(entries), front = entries.at(-1);
  const replacement = items.flatMap(entry => entry === front ? [instance] : included.has(entry) ? [] : [entry]);
  if (!validGraphicEdit(project, scope, replacement, graphic))
    throw Error('This graphic would exceed the drawing or group nesting limit.');
  return {graphic, instance, replacement};
}

function wouldRecurse(project: GraphicProject, graphic: SharedGraphic, activeGraphicId?: string) {
  return !!activeGraphicId && (graphic.id === activeGraphicId ||
    graphicClosure(graphic.items, project.graphics).some(candidate => candidate.id === activeGraphicId));
}

export function graphicPlacement(project: GraphicProject, scope: Scope, graphic: SharedGraphic, activeGraphicId?: string): SceneLayer {
  if (wouldRecurse(project, graphic, activeGraphicId)) throw Error('A reusable graphic cannot contain itself.');
  const {x, y} = safeArea(scope.owner);
  const instance = {...newItem('graphic', graphic.name, []), graphicId: graphic.id,
    x: round(x - graphicInset), y: round(y - graphicInset)};
  if (!validGraphicEdit(project, scope, [...scope.items, instance]))
    throw Error('This placement would exceed the drawing or group nesting limit.');
  return instance;
}

export function detachGraphicInstance(entry: SceneLayer, graphic: SharedGraphic, project: GraphicProject) {
  const children = structuredClone(graphicTextItems(entry, graphic, project));
  renewCaptionItemIds(children, () => crypto.randomUUID());
  for (const child of walkItems(children)) {
    delete child.textSlotId;
    delete child.textSlotKey;
  }
  entry.kind = 'group';
  entry.sourceHeight = graphic.height;
  entry.children = children;
  delete entry.graphicId;
  delete entry.graphicText;
}

export function graphicCanDelete(project: GraphicProject, id: string, editing: ReadonlySet<string>) {
  return !editing.has(id) && !graphicUseCount(project, id);
}

export function graphicCards(project: GraphicProject, editing: ReadonlySet<string>, active: string | undefined,
  preview: (graphic: SharedGraphic) => SVGSVGElement): GraphicCard[] {
  return project.graphics.map(graphic => {
    const count = graphicUseCount(project, graphic.id);
    return {id: graphic.id, name: graphic.name, count, canPlace: !wouldRecurse(project, graphic, active),
      canDelete: !count && !editing.has(graphic.id), preview: preview(graphic)};
  });
}

export function svgArtworkPlacement(project: GraphicProject, scope: Scope, artwork: SvgArtwork, height: number,
  maxOutlineAnchors: number): SceneLayer {
  const {name, width, height: sourceHeight, paths} = artwork;
  const area = safeArea(scope.owner);
  const scale = Math.min(.75, area.width / width, area.height / sourceHeight);
  const matrix = new DOMMatrix().translate(area.x + (area.width - scale * width) / 2,
    area.y + (area.height - scale * sourceHeight) / 2).scale(scale);
  const children = paths.map(({name, path, closed, color, noFill, opacity, stroke}) => {
    const points = readSvgPath(path, maxOutlineAnchors, closed);
    if (!points) throw Error('An SVG path cannot be represented as an editable Folio outline.');
    const pen = stroke ? {...stroke, width: round(stroke.width * scale)} : undefined;
    if (pen && !validStroke(pen)) throw Error('The imported stroke must be between 0.25 and 72 points.');
    const vector = {points: transformPoints(points, matrix), closed, color, noFill, opacity, stroke: pen};
    return {...newItem('vector', name, vectorCommands(vector, height)), vector};
  });
  const entry: SceneLayer = {...newItem('group', name, []), children};
  if (scope.master) entry.masterLayer = 'over';
  if (!validGraphicEdit(project, scope, [...scope.items, entry])) throw Error('The SVG would exceed the drawing limit.');
  return entry;
}

export function graphicSlotsPanel(project: GraphicProject, entry: SceneLayer | null, inGraphic: boolean, maxFields: number): GraphicSlotsState | null {
  if (!entry) return null;
  const graphic = entry.graphicId && project.graphics.find(candidate => candidate.id === entry.graphicId);
  const eligible = inGraphic && canExposeGraphicText(entry);
  const slots = graphic ? graphicSlots(graphic).flatMap(slot => {
    if (!slot.textSlotId) return [];
    const override = entry.graphicText?.[slot.textSlotId];
    const resolved = override === undefined ? null : resolveGraphicSlot(override, project.tables);
    const data = typeof override === 'object' ? override : undefined;
    return [{id: slot.textSlotId, title: slot.name, shared: graphicSlotText(slot), multiline: !!slot.textBlock,
      value: resolved?.text, pattern: data?.source, fields: (data?.fields ?? []).map(field => field.id),
      issues: resolved?.issues ?? []}];
  }) : [];
  return eligible || slots.length ? {entryId: entry.id, eligible, exposed: !!entry.textSlotId, slots,
    maxLength: maxGraphicSlotText, maxFields, hasTables: Object.keys(project.tables).length > 0} : null;
}

export function setGraphicSlotExposure(entry: SceneLayer, owner: SharedGraphic, project: GraphicProject, expose: boolean) {
  if (expose) {
    if (graphicSlots(owner).length >= maxGraphicSlots) throw Error('A reusable graphic supports up to ' + maxGraphicSlots + ' text slots.');
    entry.textSlotId = crypto.randomUUID();
    return;
  }
  const previous = entry.textSlotId;
  if (!previous) return;
  delete entry.textSlotId;
  delete entry.textSlotKey;
  for (const page of [...project.pages, ...project.masters, ...project.graphics]) {
    for (const instance of walkItems(page.items)) {
      if (instance.graphicId !== owner.id || !instance.graphicText) continue;
      delete instance.graphicText[previous];
      if (!Object.keys(instance.graphicText).length) delete instance.graphicText;
    }
  }
}

export function graphicTextPattern(source: string, fields: DataField[]): string | DataText {
  const text = source.normalize('NFC');
  const used = new Set(dataTokens(text).map(token => Number(token[1])));
  const validIds = new Set(fields.map(field => field.id));
  if ([...used].some(id => !validIds.has(id))) throw Error('Insert a data field to add it to the placement pattern.');
  return used.size ? {source: text, fields: referencedDataFields({source: text, fields})} : text;
}

export function editGraphicDataField(data: DataText, field: DataField | undefined, binding: FieldDraft, selection?: TextOffsets) {
  if (field) return graphicTextPattern(data.source, data.fields.map(candidate =>
    candidate === field ? {...binding, id: field.id} : candidate));
  const used = new Set(data.fields.map(candidate => candidate.id));
  let nextId = 1;
  while (used.has(nextId)) nextId++;
  const {start, end} = expandDataSelection(data, selection?.start ?? data.source.length, selection?.end ?? data.source.length);
  const pattern = data.source.slice(0, start) + '{{' + nextId + '}}' + data.source.slice(end);
  return graphicTextPattern(pattern, [...data.fields, {...binding, id: nextId}]);
}

export function prepareGraphicSlot(project: GraphicProject, entry: SceneLayer, slots: readonly SceneLayer[],
  slot: SceneLayer & {textSlotId: string}, replacement: DataText | string | null) {
  const slotId = slot.textSlotId;
  if (replacement !== null) {
    if (!validGraphicSlotValues({[slotId]: replacement}, builtInCount + project.fonts.length))
      throw Error('This replacement exceeds the placement text or data field limits.');
    const {text} = resolveGraphicSlot(replacement, project.tables);
    if (!validGraphicSlotText(slot, text)) throw Error('This replacement uses unsupported text or exceeds its length limit.');
  }
  const values: NonNullable<SceneLayer['graphicText']> = {};
  for (const {textSlotId} of slots) {
    if (!textSlotId) continue;
    const current = entry.graphicText?.[textSlotId];
    if (current !== undefined) values[textSlotId] = current;
  }
  if (replacement === null) delete values[slotId];
  else values[slotId] = replacement;
  return Object.keys(values).length ? values : undefined;
}
