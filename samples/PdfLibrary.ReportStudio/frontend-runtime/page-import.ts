import {recordPhotoUses, remapRecordPhotoKeys} from './record-photo-inputs.js';
import {importPhotoAssets} from './photo-assets.js';
import {builtInCount, fontIndices, remapFonts} from './fonts.js';
import {graphicClosure, importGraphics, walkItems} from './graphics.js';
import {importParagraphStyles, uniqueStyleName} from './paragraph-styles.js';
import {ensureColumnIds, tableBindings} from './tables.js';
import {importShapeStyles} from './shape-styles.js';
import {copyPrintedTable} from './table-print-view.js';
import {remapTableCalculations, tableCalculationSources} from './table-calculations.js';
import {renewCaptionItemIds} from './photo-captions.js';

import type {DataField} from './data-text.js';
import type {FontAsset} from './fonts.js';
import type {ParagraphStyle} from './paragraph-styles.js';
import type {SceneLayer, ScenePage, SharedGraphic, TableFrame, TextStyle} from './scene-model.js';
import type {Table} from './table-model.js';
import type {TemplateInput} from './template-data.js';
import type {ShapeStyle} from './vector-model.js';

type ImportReport = {
  pages: ScenePage[];
  masters: SharedGraphic[];
  graphics: SharedGraphic[];
  tables: Record<string, Table>;
  images: Record<string, string>;
  imageNames: Record<string, string>;
  stories: Record<string, string>;
  storyStyles: Record<string, TextStyle[]>;
  storyFields?: Record<string, DataField[]>;
  templateInputs?: TemplateInput[];
  fonts: FontAsset[];
  paragraphStyles: ParagraphStyle[];
  shapeStyles?: ShapeStyle[];
};

const leafNarrative = new Set(['leaf-results', 'leaf-heat', 'leaf-title', 'leaf-recommendation']);
const uuid = () => crypto.randomUUID();
const itemsOf = (owners: readonly ScenePage[]) => owners.flatMap(owner => [...walkItems(owner.items)]);

function counts(items: SceneLayer[], keyOf: (item: SceneLayer) => string | null | undefined) {
  const count = new Map<string, number>();
  for (const item of items) {
    const key = keyOf(item);
    if (key) count.set(key, (count.get(key) ?? 0) + 1);
  }
  return count;
}

function importFonts(destination: readonly FontAsset[], source: readonly FontAsset[], used: ReadonlySet<number>) {
  const fonts = [...destination], mapping = new Map<number, number>();
  for (const index of used) {
    if (index < builtInCount) continue;
    const font = source[index - builtInCount];
    if (!font) throw Error('An imported page references an unavailable font.');
    let slot = fonts.findIndex(candidate => candidate.data === font.data);
    if (slot < 0) {
      slot = fonts.length;
      // Scope imported IDs to this document, including the browser font cache.
      fonts.push({...font, id: uuid()});
    }
    mapping.set(index, slot + builtInCount);
  }
  return {fonts, mapping};
}

function importStories(target: ImportReport, source: ImportReport, items: SceneLayer[], all: SceneLayer[]) {
  const keyOf = (item: SceneLayer) => item.textBlock?.thread;
  const selected = counts(items, keyOf);
  const original = counts(all, keyOf);
  const ids = new Map<string, string>();
  for (const [id, count] of selected) {
    if (count !== original.get(id) || typeof source.stories?.[id] !== 'string') continue;
    const copy = uuid();
    ids.set(id, copy);
    target.stories[copy] = source.stories[id];
    if (source.storyStyles?.[id]) target.storyStyles[copy] = structuredClone(source.storyStyles[id]);
    if (source.storyFields && Object.hasOwn(source.storyFields, id))
      (target.storyFields ??= {})[copy] = structuredClone(source.storyFields[id]);
  }
  for (const {textBlock: block} of items) {
    if (!block?.thread) continue;
    const thread = ids.get(block.thread);
    if (thread) block.thread = thread;
    else {
      // A frame outside the selection may contain the beginning of this story.
      // Keep the selected frame's stored text and character styles at its original position.
      delete block.thread;
      block.order = 0;
      block.overflow = 0;
    }
  }
  return ids;
}

function importTables(target: ImportReport, source: ImportReport, items: SceneLayer[], all: SceneLayer[],
  pages: ScenePage[], storyIds: ReadonlyMap<string, string>) {
  const ids = new Map<string, string>(), copied: Table[] = [];
  const keyOf = (item: SceneLayer) => item.tableFrame?.tableId;
  const selected = counts(items, keyOf);
  const original = counts(all, keyOf);
  function copy(id: string, range?: TableFrame) {
    if (!Object.hasOwn(source.tables ?? {}, id)) throw Error('An imported page references an unavailable table.');
    const table = range ? copyPrintedTable(source.tables[id], range) : structuredClone(source.tables[id]);
    ensureColumnIds(table);
    const next = uuid();
    target.tables[next] = table;
    copied.push(table);
    return next;
  }
  function full(id: string) {
    const existing = ids.get(id);
    if (existing) return existing;
    const imported = copy(id);
    ids.set(id, imported);
    return imported;
  }
  const repeatTables = new Set<string>();
  for (const page of pages) {
    const repeat = page.repeatFor;
    if (repeat && Object.hasOwn(source.tables ?? {}, repeat.tableId)) {
      repeatTables.add(repeat.tableId);
      repeat.tableId = full(repeat.tableId);
    }
    const rule = page.visibilityRule;
    if (rule && Object.hasOwn(source.tables ?? {}, rule.tableId)) rule.tableId = full(rule.tableId);
  }
  for (const item of items) {
    for (const binding of tableBindings(item))
      if (Object.hasOwn(source.tables ?? {}, binding.tableId)) binding.tableId = full(binding.tableId);
    const frame = item.tableFrame;
    if (!frame) continue;
    const id = frame.tableId;
    if (selected.get(id) === original.get(id)) frame.tableId = full(id);
    else Object.assign(frame, {tableId: copy(id, frame), order: 0, first: 0, end: 0, overflow: 0});
  }
  for (const id of storyIds.values()) {
    for (const field of target.storyFields?.[id] ?? [])
      if (Object.hasOwn(source.tables ?? {}, field.tableId)) field.tableId = full(field.tableId);
  }
  for (const table of copied)
    for (const id of tableCalculationSources(table)) if (Object.hasOwn(source.tables ?? {}, id)) full(id);
  for (const table of copied) remapTableCalculations(table, ids);
  const inputs = (source.templateInputs ?? []).filter(input => input.mode === 'dataset' && repeatTables.has(input.tableId));
  if (inputs.length) {
    target.templateInputs = [...(target.templateInputs ?? [])];
    const keys = new Set(target.templateInputs.map(input => input.key));
    for (const input of inputs) {
      let key = input.key;
      for (let suffix = 2; keys.has(key); suffix++) key = input.key.slice(0, 58) + suffix;
      keys.add(key);
      target.templateInputs.push({...structuredClone(input), tableId: full(input.tableId), key});
    }
  }
}

function remapReportBindings(items: SceneLayer[]) {
  const dispatch = new Map<string, string>(), reserve = new Map<string, string>(), specimen = new Map<string, string>();
  const trials = new Map<string | null, {id: string; figures: Set<string>}>();
  for (const {figure, reserveStudy} of items) {
    if (figure?.dispatchId) dispatch.set(figure.dispatchId, uuid());
    if (reserveStudy?.id) reserve.set(reserveStudy.id, uuid());
    if (figure?.leafResultsId) specimen.set(figure.leafResultsId, uuid());
    if (figure?.linked && (figure.type === 'canopy' || figure.type === 'leaf-results')) {
      const key = figure.leafTrialId ?? null;
      let trial = trials.get(key);
      if (!trial) {
        trial = {id: uuid(), figures: new Set()};
        trials.set(key, trial);
      }
      trial.figures.add(figure.type);
    }
  }
  function remap<Key extends string>(owner: Partial<Record<Key, string>> | undefined, key: Key, ids: ReadonlyMap<string, string>) {
    if (!owner) return;
    const old = owner[key];
    if (!old) return;
    const next = ids.get(old);
    if (next) owner[key] = next;
    else delete owner[key];
  }
  for (const item of items) {
    const {figure, reserveStudy, leafSpecimen, textBlock, chart} = item;
    remap(figure, 'dispatchId', dispatch);
    remap(figure, 'leafResultsId', specimen);
    remap(reserveStudy, 'id', reserve);
    remap(reserveStudy, 'dispatchSource', dispatch);
    remap(chart, 'dispatchSource', dispatch);
    remap(item, 'dispatchTotalSource', dispatch);
    remap(leafSpecimen, 'resultsSource', specimen);
    if (figure?.linked && (figure.type === 'canopy' || figure.type === 'leaf-results')) {
      const trial = trials.get(figure.leafTrialId ?? null);
      figure.linked = trial?.figures.size === 2;
      if (trial && figure.linked) figure.leafTrialId = trial.id;
      else delete figure.leafTrialId;
    }
    if (!textBlock) continue;
    for (const [key, ids] of [['dispatchSource', dispatch], ['reserveSource', reserve], ['specimenSource', specimen]] as const) {
      if (!textBlock[key]) continue;
      remap(textBlock, key, ids);
      if (!textBlock[key]) delete textBlock.binding;
    }
    if (textBlock.binding && leafNarrative.has(textBlock.binding)) {
      const trial = trials.get(textBlock.leafTrialId ?? null);
      if (trial?.figures.size === 2) textBlock.leafTrialId = trial.id;
      else {
        delete textBlock.binding;
        delete textBlock.leafTrialId;
      }
    }
  }
}

export function importReportPages(destination: ImportReport, source: ImportReport, selection: ReadonlySet<number>, index: number) {
  const sourcePages = source.pages.filter((_, i) => selection.has(i));
  if (!sourcePages.length) throw Error('Select at least one page to import.');
  if (destination.pages.length + sourcePages.length > 30) throw Error('The report supports up to 30 pages.');

  const target: ImportReport = {...destination, pages: [...destination.pages], masters: [...destination.masters],
    tables: {...destination.tables}, images: {...destination.images}, imageNames: {...destination.imageNames},
    stories: {...destination.stories}, storyStyles: {...destination.storyStyles},
    ...(destination.storyFields ? {storyFields: {...destination.storyFields}} : {})};
  const pages = structuredClone(sourcePages);
  const pageIds = new Map<string, string>();
  for (const page of pages) if (page.id) pageIds.set(page.id, uuid());
  const referencedMasters = new Set(pages.map(page => page.masterId));
  const masters = structuredClone((source.masters ?? []).filter(master => referencedMasters.has(master.id)));
  if (target.masters.length + masters.length > 24) throw Error('The report supports up to 24 master pages.');
  const masterIds = new Map<string, string>();
  for (const master of masters) {
    const id = uuid();
    masterIds.set(master.id, id);
    master.id = id;
    master.name = uniqueStyleName(target.masters, master.name);
    target.masters.push(master);
  }
  const graphics = importGraphics(graphicClosure([...pages, ...masters].flatMap(page => page.items), source.graphics ?? []),
    destination.graphics, false);
  target.graphics = [...destination.graphics, ...graphics.copies];
  const roots = [...pages, ...masters, ...graphics.copies].flatMap(page => page.items);
  const items = [...walkItems(roots)];
  const all = itemsOf(source.pages);
  const storyIds = importStories(target, source, items, all);
  const recordKeys = recordPhotoUses({pages, tables: source.tables}).keys();
  importTables(target, source, items, all, pages, storyIds);
  const photoKeys = importPhotoAssets(target, source, items, recordKeys);
  remapRecordPhotoKeys(items, target.tables, photoKeys);
  remapReportBindings(items);

  const styleIds = new Set(items.map(item => item.textBlock?.paragraphStyleId).filter(Boolean));
  const styles = (source.paragraphStyles ?? []).filter(style => styleIds.has(style.id));
  const usedFonts = new Set([...roots.flatMap(fontIndices), ...styles.map(style => style.font)]);
  for (const id of storyIds.values())
    for (const style of target.storyStyles[id] ?? []) if (style.font != null) usedFonts.add(style.font);
  const {fonts, mapping} = importFonts(destination.fonts, source.fonts ?? [], usedFonts);
  const paragraphs = importParagraphStyles(destination.paragraphStyles, styles, mapping);
  target.fonts = fonts;
  target.paragraphStyles = paragraphs.styles;
  target.shapeStyles = importShapeStyles(destination.shapeStyles, source.shapeStyles, items);
  for (const id of storyIds.values())
    for (const style of target.storyStyles[id] ?? [])
      if (style.font != null) style.font = mapping.get(style.font) ?? style.font;

  for (const page of pages) {
    page.id = (page.id && pageIds.get(page.id)) || uuid();
    if (page.masterId) {
      const id = masterIds.get(page.masterId);
      if (!id) throw Error('An imported page references an unavailable master.');
      page.masterId = id;
    }
  }
  for (const root of roots) remapFonts(root, mapping);
  for (const owner of [...pages, ...masters, ...graphics.copies]) renewCaptionItemIds(owner.items, uuid);
  for (const item of items) {
    if (item.graphicId) {
      if (!graphics.ids.has(item.graphicId)) throw Error('An imported page references an unavailable graphic.');
      item.graphicId = graphics.ids.get(item.graphicId);
    }
    if (item.link?.target) item.link.target = pageIds.get(item.link.target) ?? null;
    if (item.textBlock?.paragraphStyleId)
      item.textBlock.paragraphStyleId = paragraphs.ids.get(item.textBlock.paragraphStyleId);
  }
  target.pages.splice(index, 0, ...pages);
  return target;
}
