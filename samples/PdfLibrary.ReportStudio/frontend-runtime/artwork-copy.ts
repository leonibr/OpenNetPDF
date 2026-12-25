import {addCopiedFont, builtInCount, fontIndices, remapFonts, type FontAsset} from './fonts.js';
import {convertibleItem, graphicClosure, importGraphics, walkItems} from './graphics.js';
import {importParagraphStyles, type ParagraphStyle} from './paragraph-styles.js';
import {importPhotoAssets} from './photo-assets.js';
import {renewCaptionItemIds} from './photo-captions.js';
import {recordPhotoUses, remapRecordPhotoKeys} from './record-photo-inputs.js';
import {detachFigureBinding} from './report-data.js';
import {copyShapeStyles, importShapeStyles} from './shape-styles.js';
import {remapTableCalculations, tableCalculationSources, tableSourceClosure} from './table-calculations.js';
import {tableBindings} from './table-links.js';
import {copyPrintedTable} from './table-print-view.js';
import {detachedStoryCopy} from './text-layout.js';

import type {Point, SceneLayer, SharedGraphic} from './scene-model.js';
import type {Table} from './table-model.js';
import type {ShapeStyle} from './vector-model.js';

type Tables = Record<string, Table>;
type ArtworkResources = {
  images: Record<string, string>; imageNames: Record<string, string>; tables: Tables; fonts: FontAsset[];
  paragraphStyles: ParagraphStyle[]; shapeStyles?: ShapeStyle[]; graphics: SharedGraphic[];
};
type FontPlan = {fonts: FontAsset[]; mapping: ReadonlyMap<number, number>};
type PasteScope = 'page' | 'master' | 'graphic';

const round = (value: number) => Number(value.toFixed(6));

function inputs(items: readonly SceneLayer[], graphics: readonly SharedGraphic[]) {
  return [...items, ...graphics.flatMap(graphic => graphic.items)];
}

function selectedParagraphStyles(items: readonly SceneLayer[], styles: readonly ParagraphStyle[]) {
  const ids = new Set([...walkItems(items)].map(entry => entry.textBlock?.paragraphStyleId));
  return styles.filter(style => ids.has(style.id));
}

function recordImageKeys(items: SceneLayer[], tables: Tables) {
  return recordPhotoUses({pages: [{name: '', items}], tables}).keys();
}

export function copyArtwork(selection: readonly SceneLayer[], report: ArtworkResources, projectId: string) {
  const items = structuredClone([...selection]);
  const graphics = graphicClosure(items, report.graphics);
  const roots = inputs(items, graphics), layers = [...walkItems(roots)];
  const keys = new Set(recordImageKeys(roots, report.tables));
  const tableIds = new Set<string>();
  for (const entry of layers) {
    for (const command of entry.commands)
      if (command.op === 'image' && command.text) keys.add(command.text);
    if (entry.tableFrame) tableIds.add(entry.tableFrame.tableId);
    for (const binding of tableBindings(entry)) tableIds.add(binding.tableId);
  }
  function pick<Value>(source: Readonly<Record<string, Value>>, ids: Iterable<string>) {
    return Object.fromEntries([...ids].filter(id => Object.hasOwn(source, id)).map(id => [id, source[id]]));
  }
  const resources: ArtworkResources = {
    graphics: structuredClone(graphics), fonts: report.fonts.slice(),
    paragraphStyles: structuredClone(selectedParagraphStyles(roots, report.paragraphStyles)),
    shapeStyles: structuredClone(copyShapeStyles(report.shapeStyles, layers)),
    tables: structuredClone(pick(report.tables, tableSourceClosure(tableIds, report.tables))),
    images: pick(report.images, keys), imageNames: pick(report.imageNames, keys)
  };
  return {items, resources, projectId};
}

export function artworkForPaste(items: readonly SceneLayer[], report: ArtworkResources): ArtworkResources {
  const graphics = graphicClosure(items, report.graphics);
  return {...report, graphics, paragraphStyles: selectedParagraphStyles(inputs(items, graphics), report.paragraphStyles)};
}

export function pasteScopeIssue(items: readonly SceneLayer[], scope: PasteScope) {
  if (scope === 'graphic' && !items.every(convertibleItem))
    return 'Move flowing frames or report data objects to a report page.';
  if (scope === 'master') {
    const layers = [...walkItems(items)];
    if (layers.some(entry => entry.reserveStudy)) return 'Place lease comparisons directly on report pages.';
    if (layers.some(entry => entry.leafSpecimen)) return 'Place life-size specimens directly on report pages.';
    if (layers.some(entry => entry.specimenResults)) return 'Place specimen results directly on report pages.';
    if (layers.some(entry => entry.tableFrame)) return 'Place flowing tables directly on report pages.';
    if (layers.some(entry => entry.contents)) return 'Place the table of contents directly on a report page.';
  }
  return null;
}

export function prepareArtworkFonts(items: readonly SceneLayer[], source: ArtworkResources, destination: readonly FontAsset[]): FontPlan {
  const fonts = [...destination], mapping = new Map<number, number>();
  const used = new Set([...inputs(items, source.graphics).flatMap(fontIndices), ...source.paragraphStyles.map(style => style.font)]);
  for (const index of used) {
    if (index < builtInCount) continue;
    const font = source.fonts[index - builtInCount];
    if (!font) throw Error('One of the copied objects references an unavailable font.');
    mapping.set(index, addCopiedFont(fonts, font) + builtInCount);
  }
  return {fonts, mapping};
}

export function copyLinkedTables(items: readonly SceneLayer[], source: Tables, destination: Tables, sameProject: boolean) {
  const links = new Map<string, string>(), frameIds = new Set<string>(), bindings = new Set<string>();
  for (const entry of walkItems(items)) {
    if (entry.tableFrame) frameIds.add(entry.tableFrame.tableId);
    for (const binding of tableBindings(entry)) bindings.add(binding.tableId);
  }
  const dependencies = [...frameIds].flatMap(id => tableCalculationSources(source[id]));
  for (const id of tableSourceClosure([...bindings, ...dependencies], source)) {
    if (sameProject && destination[id] && !frameIds.has(id)) continue;
    if (!source[id]) continue;
    const next = crypto.randomUUID();
    destination[next] = structuredClone(source[id]);
    links.set(id, next);
  }
  for (const id of links.values()) remapTableCalculations(destination[id], links);
  return links;
}

function detachTable(entry: SceneLayer, source: Tables, destination: Tables, links: ReadonlyMap<string, string>) {
  for (const binding of tableBindings(entry))
    binding.tableId = links.get(binding.tableId) ?? binding.tableId;
  const frame = entry.tableFrame;
  if (!frame) return;
  const table = source[frame.tableId], linkedId = links.get(frame.tableId);
  if (linkedId) frame.tableId = linkedId;
  else if (table) {
    const tableId = crypto.randomUUID();
    destination[tableId] = copyPrintedTable(table, frame);
    remapTableCalculations(destination[tableId], links);
    Object.assign(frame, {tableId, order: 0, first: 0, end: 0, overflow: 0});
  }
}

export function detachCopiedArtwork(entries: readonly SceneLayer[], source: Tables, destination: Tables,
  links: ReadonlyMap<string, string>) {
  for (const root of entries) {
    detachedStoryCopy(detachFigureBinding(root));
    for (const entry of walkItems([root])) detachTable(entry, source, destination, links);
  }
}

export function prepareArtworkPaste(items: readonly SceneLayer[], source: ArtworkResources, destination: ArtworkResources,
  fontPlan: FontPlan, sameProject: boolean, offsets: readonly Point[]) {
  const imported = importParagraphStyles(destination.paragraphStyles, source.paragraphStyles, fontPlan.mapping);
  const shared = importGraphics(source.graphics, destination.graphics, sameProject);
  const batches = offsets.map(offset => ({entries: structuredClone([...items]), offset}));
  const added = batches.flatMap(batch => batch.entries);
  for (const entry of walkItems(added)) {
    delete entry.textSlotId;
    delete entry.textSlotKey;
  }
  const copiedGraphicsItems = shared.copies.flatMap(graphic => graphic.items);
  const artwork = [...added, ...copiedGraphicsItems], entries = [...walkItems(artwork)];
  const assets = {images: {...destination.images}, imageNames: {...destination.imageNames}};
  const shapeStyles = importShapeStyles(destination.shapeStyles, source.shapeStyles, entries);
  // Same-project record bindings keep using the current dataset and image library.
  const photoKeys = importPhotoAssets(assets, source, entries, sameProject ? [] : recordImageKeys(artwork, source.tables));
  for (const entry of entries) {
    const graphicId = entry.graphicId && shared.ids.get(entry.graphicId);
    if (graphicId) entry.graphicId = graphicId;
  }

  const tables = {...destination.tables};
  for (const [index, {entries: batch, offset}] of batches.entries()) {
    const roots = index === 0 ? [...batch, ...copiedGraphicsItems] : batch;
    const links = copyLinkedTables(roots, source.tables, tables, sameProject);
    for (const entry of roots) {
      remapFonts(entry, fontPlan.mapping);
      for (const {textBlock} of walkItems([entry])) {
        if (!textBlock) continue;
        const id = textBlock.paragraphStyleId && imported.ids.get(textBlock.paragraphStyleId);
        if (id) textBlock.paragraphStyleId = id;
        else {
          delete textBlock.paragraphStyleId;
          delete textBlock.styleOverrides;
        }
      }
    }
    detachCopiedArtwork(roots, source.tables, tables, links);
    if (!sameProject)
      remapRecordPhotoKeys([...walkItems(roots)], tables, photoKeys, new Set(links.values()));
    for (const entry of batch) {
      entry.x = round(entry.x + offset.x);
      entry.y = round(entry.y + offset.y);
      entry.locked = false;
    }
    renewCaptionItemIds(batch, () => crypto.randomUUID());
  }
  return {added, copies: shared.copies, tables, shapeStyles, paragraphStyles: imported.styles, ...assets, fonts: fontPlan.fonts};
}
