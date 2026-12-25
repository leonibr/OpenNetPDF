import {validRecordPhoto} from './record-photo-inputs.js';
import {validPageRepeat} from './repeat-pages.js';
import {validContents} from './contents.js';
import {supportsTableReading, validReadingLanguage, validReadingTag} from './reading-order.js';
import {validDataText} from './data-text.js';
import {canWrapText, validTextWrap} from './text-wrap.js';
import {validCaptionAnchor} from './photo-captions.js';
import {validAlignmentGuides} from './alignment-guides.js';
import {specimenParagraphs, validLeafSpecimen, validSpecimenBinding} from './leaf-specimen.js';
import {validSpecimenResults} from './specimen-results.js';
import {reserveParagraphs, validReserveBinding, validReserveStudy} from './reserve-study.js';
import {canShadow, validShadow} from './shadows.js';
import {validShapeStyles} from './shape-styles.js';
import {maxGraphics} from './graphics.js';
import {validLink, validPageId} from './navigation.js';
import {validLineStyle} from './line-chart.js';
import {validReferenceLine, validValueAxis} from './chart-scale.js';
import {chartLegendPlacements, chartStyles, validChartBinding, validChartSnapshot, validMarkPlot, validMarkTable, validTotalPrint} from './chart-data.js';
import {validBaselineGrid, validColumnGrid, validPageLayout} from './page-layout.js';
import {validCharacterWidth, validParagraphIndent, validParagraphProperties, validParagraphSpacing, validParagraphStyles} from './paragraph-styles.js';
import {validText} from './report-text.js';
import {validStyles} from './text-styles.js';
import {validProofNotes} from './proof-notes.js';
import {canExposeGraphicText, graphicSlots, maxGraphicSlots, validGraphicSlotValues} from './graphic-slots.js';
import {validImageNames} from './photo-assets.js';
import {validColorOverrides, validPaintColor} from './paint-colors.js';
import {pageFieldKinds} from './masters.js';
import {dispatchParagraphs, validDispatchFigure, validLeafResultsFigure} from './report-data.js';
import {validFade, validGradient, validStroke} from './vectors.js';
import {builtInCount, validAssets} from './fonts.js';
import {validTables} from './tables.js';
import {validPhotoPlacement} from './crop.js';
import {maxTemplateJsonBytes, validInputDefinitions, validTemplateColorInputs} from './template-data.js';
import {maxReportPages} from './template-pagination.js';
import {validVisibilityRule} from './layer-visibility.js';
import {validImageSlot} from './template-images.js';
import {validTextFit, validTextColumns} from './text-layout.js';

import type {DataField} from './data-text.js';
import type {FontAsset} from './fonts.js';
import type {ParagraphStyle} from './paragraph-styles.js';
import type {SceneLayer, ScenePage, SharedGraphic, TextStyle} from './scene-model.js';
import type {Table} from './table-model.js';
import type {TemplateInput} from './template-data.js';
import type {ShapeStyle} from './vector-model.js';

export type ProjectFileInput = {file: File; readBundle?: () => Promise<unknown>};
export type ProjectFileSelection = ProjectFileInput & {destination: 'project' | 'pages'};
export type PortableProject = {
  title: string; pages: ScenePage[]; masters?: SharedGraphic[]; graphics?: SharedGraphic[];
  firstPageNumber?: number; images?: Record<string, string>; imageNames?: Record<string, string>;
  fonts?: FontAsset[]; tables?: Record<string, Table>; paragraphStyles?: ParagraphStyle[]; shapeStyles?: ShapeStyle[];
  stories?: Record<string, string>; storyStyles?: Record<string, TextStyle[]>; storyFields?: Record<string, DataField[]>;
  templateInputs?: TemplateInput[]; templateColorInputs?: Record<string, string>; templateImageAssets?: string[];
  readingLanguage?: string; colorOverrides?: Record<string, string>;
};

const isRecord = (value: unknown): value is Record<string, unknown> => !!value && typeof value === 'object' && !Array.isArray(value);

function validCommand(value: unknown) {
  return isRecord(value) && typeof value.op === 'string' && Array.isArray(value.values)
    && value.values.every(Number.isFinite) && (value.text == null || typeof value.text === 'string');
}

export function validScene(input: unknown): input is PortableProject {
  if (!isRecord(input)) return false;
  // Saved projects may predate optional collections. Validate supplied fields before using their typed view.
  const value = input as Partial<PortableProject>;
  if (!validInputDefinitions(value.templateInputs) || !validTemplateColorInputs(value.templateColorInputs)) return false;
  if (!validReadingLanguage(value?.readingLanguage)) return false;
  const generated = value?.templateImageAssets;
  if (generated !== undefined && (!Array.isArray(generated) || generated.length > 12
      || new Set(generated).size !== generated.length
      || !generated.every(key => typeof key === 'string' && key.startsWith('upload-') && validPageId(key.slice(7))
        && Object.hasOwn(value.images ?? {}, key)))) return false;
  if (typeof value.title !== 'string' || !validColorOverrides(value.colorOverrides)
      || !validImageNames(value.imageNames, value.images ?? {})
      || !validAssets(value.fonts ?? []) || !validTables(value.tables ?? {}))
    return false;
  const count = builtInCount + (value.fonts?.length ?? 0);
  const paragraphs = value.paragraphStyles ?? [];
  if (!validParagraphStyles(paragraphs, count)) return false;
  const styleIds = new Set(paragraphs.map(style => style.id));
  const shapes = value.shapeStyles ?? [];
  if (!validShapeStyles(shapes)) return false;
  const shapeTypes = new Map(shapes.map(style => [style.id, style.appearance.closed]));
  const graphics = value.graphics ?? [];
  if (!Array.isArray(graphics) || graphics.length > maxGraphics) return false;
  const ids = new Set(graphics.map(graphic => graphic?.id));
  if (ids.size !== graphics.length || graphics.some(graphic => !graphic || !validPageId(graphic.id)
    || typeof graphic.name !== 'string' || !graphic.name.trim() || graphic.name.length > 60)) return false;
  const storyStyles = value.storyStyles ?? {};
  if (typeof storyStyles !== 'object' || Array.isArray(storyStyles)
    || Object.entries(storyStyles).some(([id, styles]) => typeof value.stories?.[id] !== 'string'
      || !validStyles(styles, value.stories[id].length, count))) return false;
  const storyFields = value.storyFields ?? {};
  if (typeof storyFields !== 'object' || Array.isArray(storyFields)
    || Object.entries(storyFields).some(([id, fields]) => !validPageId(id)
      || !validDataText({source: value.stories?.[id], styles: storyStyles[id], fields}, count))) return false;
  const first = value.firstPageNumber === undefined ? 1 : value.firstPageNumber;
  const masters = value.masters === undefined ? [] : value.masters;
  if (!Number.isInteger(first) || first < 1 || first > 9999 || !Array.isArray(masters) || masters.length > 24)
    return false;
  const validAffix = (part: unknown) => typeof part === 'string' && validText(part, 80);
  const dispatchIds = new Set<string>(), reserveIds = new Set<string>(), leafIds = new Set<string>();
  function validItem(candidate: unknown, depth: number, master: boolean): candidate is SceneLayer {
    if (!isRecord(candidate) || depth > 12 || !Array.isArray(candidate.commands) || !candidate.commands.every(validCommand)
      || ![candidate.x, candidate.y, candidate.rotation, candidate.scaleX, candidate.scaleY].every(Number.isFinite)) return false;
    const entry = candidate as SceneLayer;
    if (entry.reading !== undefined && (!validReadingTag(entry.reading)
      || (entry.reading.role === 'Table' && !supportsTableReading(entry)))) return false;
    if (entry.visibilityRule !== undefined && (entry.kind === 'paper' || !validVisibilityRule(entry.visibilityRule))) return false;
    if (entry.recordPhoto !== undefined && (master || !entry.crop || entry.kind !== 'image'
        || !validRecordPhoto(entry.recordPhoto) || entry.commands.filter(command => command?.op === 'image').length !== 1)) return false;
    if (entry.templateImage !== undefined && (!validImageSlot(entry.templateImage) || entry.kind !== 'image'
        || entry.commands.filter(command => command?.op === 'image').length !== 1)) return false;
    if (entry.crop?.placement != null && (entry.kind !== 'image' || !validPhotoPlacement(entry.crop.placement))) return false;
    if (entry.textWrap != null && (!canWrapText(entry) || !validTextWrap(entry.textWrap))) return false;
    if (entry.shadowRaster != null || (entry.shadow != null && (!canShadow(entry) || !validShadow(entry.shadow)))) return false;
    if (entry.vector?.gradient != null && !validGradient(entry.vector.gradient)) return false;
    if (entry.vector?.fade !== undefined && (!validFade(entry.vector.fade) || entry.vector.gradient != null)) return false;
    if (entry.vector?.stroke != null && (!validStroke(entry.vector.stroke)
      || (entry.vector.closed && entry.vector.stroke.endWidth != null))) return false;
    if (entry.shapeStyleId !== undefined && (!entry.vector || !canShadow(entry) ||
      !shapeTypes.has(entry.shapeStyleId) || shapeTypes.get(entry.shapeStyleId) !== entry.vector.closed)) return false;
    if (entry.vector?.noFill != null && typeof entry.vector.noFill !== 'boolean') return false;
    if (entry.contents != null && (master || entry.kind !== 'contents' || entry.commands.length || entry.children || entry.link
      || !validContents(entry.contents, count))) return false;
    const field = entry.pageField;
    if (field != null && (!pageFieldKinds.some(([name]) => name === field.kind)
      || !['left', 'center', 'right'].includes(field.alignment) || !validAffix(field.prefix)
      || !validAffix(field.suffix) || entry.commands.filter(command => command?.op === 'text').length !== 1)) return false;
    if (entry.masterLayer != null && !['under', 'over'].includes(entry.masterLayer)) return false;
    if (entry.sourceHeight != null && (!Number.isInteger(entry.sourceHeight)
      || entry.sourceHeight < 72 || entry.sourceHeight > 2880)) return false;
    if (entry.graphicId != null && (!ids.has(entry.graphicId) || entry.commands.length || entry.children?.length)) return false;
    if (entry.textSlotId !== undefined && (!validPageId(entry.textSlotId) || !canExposeGraphicText(entry))) return false;
    if (entry.textSlotKey !== undefined && (!entry.textSlotId || typeof entry.textSlotKey !== 'string'
        || !/^[a-zA-Z][a-zA-Z0-9_]{0,63}$/.test(entry.textSlotKey))) return false;
    if (entry.graphicText !== undefined && (!entry.graphicId || !validGraphicSlotValues(entry.graphicText, count))) return false;
    if (entry.link != null && !validLink(entry.link)) return false;
    if (entry.kind === 'link' && !entry.link) return false;
    const block = entry.textBlock;
    if (entry.captionAnchor !== undefined && (!block || !validCaptionAnchor(entry)
      || block.font < 0 || block.font >= count)) return false;
    if (block?.fitMinSize !== undefined && !validTextFit(block)) return false;
    if (block?.spaceAfter !== undefined && !validParagraphSpacing(block.spaceAfter)) return false;
    if (block?.characterWidth !== undefined && !validCharacterWidth(block.characterWidth)) return false;
    if (block?.firstLineIndent !== undefined && !validParagraphIndent(block.firstLineIndent)) return false;
    if (block?.hangingIndent !== undefined && !validParagraphIndent(block.hangingIndent)) return false;
    if (block?.fixedLeading !== undefined && typeof block.fixedLeading !== 'boolean') return false;
    if (block?.glyphFallback !== undefined && typeof block.glyphFallback !== 'boolean') return false;
    if (block?.alignToBaselineGrid !== undefined && typeof block.alignToBaselineGrid !== 'boolean') return false;
    if (block?.keepParagraphLines !== undefined && typeof block.keepParagraphLines !== 'boolean') return false;
    if (block?.columns != null && (typeof block.columns !== 'object' || !validTextColumns(block))) return false;
    if (block?.dispatchSource != null && (master || !validPageId(block.dispatchSource)
      || !block.binding || !dispatchParagraphs.includes(block.binding))) return false;
    if (block?.reserveSource != null && (master || !validPageId(block.reserveSource)
      || !block.binding || !reserveParagraphs.includes(block.binding))) return false;
    if (block?.specimenSource != null && (master || !validPageId(block.specimenSource)
      || !block.binding || !specimenParagraphs.includes(block.binding))) return false;
    if (block?.paragraphStyleId != null && !styleIds.has(block.paragraphStyleId)) return false;
    if (block?.styleOverrides != null && (!block.paragraphStyleId || typeof block.styleOverrides !== 'object'
      || Array.isArray(block.styleOverrides) || !validParagraphProperties(block.styleOverrides, count, true))) return false;
    if (block?.styles != null && (typeof block.text !== 'string' || !validStyles(block.styles, block.text.length, count)))
      return false;
    if (block?.dataText != null && (block.thread || block.binding || !validDataText(block.dataText, count))) return false;
    if (entry.chart) {
      const {unit, axis, title, style, x, y, width, height, accent, rows} = entry.chart;
      if (typeof title !== 'string' || !validText(title, 70) || !chartStyles.includes(style)
        || ![x, y, width, height].every(Number.isFinite) || width <= 0 || height <= 0
        || !/^#[0-9a-f]{6}$/i.test(accent) || !Array.isArray(rows) || rows.length > 20
        || rows.some(row => !row || typeof row.label !== 'string' || !validText(row.label, 40)
          || row.value == null || !Number.isFinite(row.value) || Math.abs(row.value) > 1_000_000)
        || (unit != null && (typeof unit !== 'string' || !validText(unit, 12)))
        || ![null, undefined, 'zero', 'fit'].includes(axis)
        || !validValueAxis(entry.chart.valueAxis) || !validReferenceLine(entry.chart.referenceLine)
        || (entry.chart.legendPlacement !== undefined && !chartLegendPlacements.includes(entry.chart.legendPlacement))
        || (entry.chart.lineStyle != null && !validLineStyle(entry.chart.lineStyle))) return false;
    }
    if (entry.chart?.marks != null) {
      const {pitch, thickness, gap, ink, aside, note, totalSuffix, valuePerMark, background, plot, totalPrint} = entry.chart.marks;
      if (!Number.isFinite(pitch) || !Number.isFinite(thickness) || thickness < .25 || pitch < thickness
        || pitch > 40 || !Number.isFinite(gap) || gap < 0 || gap > 100
        || typeof ink !== 'string' || !/^#[0-9a-f]{6}$/i.test(ink) || typeof aside !== 'boolean'
        || typeof note !== 'string' || !validText(note, 60)
        || (totalSuffix != null && (typeof totalSuffix !== 'string' || !validText(totalSuffix, 18)))
        || (plot != null && !validMarkPlot(plot))
        || !validTotalPrint(totalPrint)
        || (valuePerMark != null && (!Number.isFinite(valuePerMark) || valuePerMark < .000001 || valuePerMark > 1_000_000))
        || (background != null && (typeof background !== 'string' || !/^#[0-9a-f]{6}$/i.test(background)))) return false;
    }
    if (entry.figure?.dispatchId != null) {
      const id = entry.figure.dispatchId;
      if (master || !validPageId(id) || dispatchIds.has(id) || !validDispatchFigure(entry.figure)) return false;
      dispatchIds.add(id);
    }
    if (entry.dispatchTotalSource != null && (master || !validPageId(entry.dispatchTotalSource)
      || entry.commands.filter(command => command.op === 'text').length !== 1)) return false;
    if (entry.chart?.dispatchSource != null && (master || !validPageId(entry.chart.dispatchSource) || entry.chart.unit !== 'MWh'
      || entry.chart.binding != null || entry.chart.snapshot != null)) return false;
    if (entry.reserveStudy != null) {
      const {id, dispatchSource, tableBinding, terms} = entry.reserveStudy;
      if (master || !validReserveStudy(entry.reserveStudy) || (id != null && (!validPageId(id) || reserveIds.has(id)))
        || (dispatchSource != null && !validPageId(dispatchSource))
        || (tableBinding != null && (!terms || dispatchSource || !validReserveBinding(tableBinding, value.tables ?? {}))))
        return false;
      if (id) reserveIds.add(id);
    }
    if ((entry.figure?.leafTrialId != null && !validPageId(entry.figure.leafTrialId))
      || (block?.leafTrialId != null && !validPageId(block.leafTrialId))) return false;
    if (entry.figure?.leafResultsId != null) {
      const id = entry.figure.leafResultsId;
      if (master || !validPageId(id) || leafIds.has(id) || !validLeafResultsFigure(entry.figure)) return false;
      leafIds.add(id);
    }
    if (entry.leafSpecimen != null) {
      const {resultsSource, scorchLinked, origin, tableBinding} = entry.leafSpecimen;
      if (master || !validLeafSpecimen(entry.leafSpecimen) || (resultsSource != null && !validPageId(resultsSource))
        || (scorchLinked != null && typeof scorchLinked !== 'boolean')
        || (tableBinding != null && (!origin || resultsSource || !validSpecimenBinding(tableBinding, value.tables ?? {})))) return false;
    }
    if (entry.specimenResults !== undefined &&
      (master || entry.kind !== 'table' || !validSpecimenResults(entry.specimenResults, value.tables ?? {}))) return false;
    if (entry.chart?.binding && !validChartBinding(entry.chart.binding, value.tables ?? {})) return false;
    if (entry.chart?.markTable != null && (!validMarkTable(entry.chart.markTable) ||
      (!entry.chart.binding && entry.chart.snapshot?.tableRows?.length !== entry.chart.markTable.rows.length))) return false;
    if (entry.chart?.snapshot && !validChartSnapshot(entry.chart.snapshot)) return false;
    const frame = entry.tableFrame;
    if (master && (frame || entry.textBlock?.thread)) return false;
    if (frame && (!Object.hasOwn(value.tables ?? {},frame.tableId)
      || ![frame.x,frame.y,frame.width,frame.height,frame.order].every(Number.isFinite)
      || frame.width <= 0 || frame.height <= 0)) return false;
    return entry.children == null || (Array.isArray(entry.children) &&
      entry.children.every(child => validItem(child, depth + 1, master)));
  }

  function validPage(candidate: unknown, master: boolean): candidate is ScenePage {
    if (!isRecord(candidate) || typeof candidate.name !== 'string') return false;
    const p = candidate as ScenePage;
    return [p.width, p.height].every(dimension => Number.isInteger(dimension) && dimension >= 72 && dimension <= 2880)
      && p.repeatRecord === undefined
      && (p.repeatFor === undefined || (!master && validPageId(p.id) && validPageRepeat(p.repeatFor)))
      && (p.visibilityRule === undefined || (!master && !p.visibilityRule?.record && validVisibilityRule(p.visibilityRule)))
      && (master ? p.proofNotes === undefined : validProofNotes(p.proofNotes))
      && validColumnGrid(p.columnGrid, p) && validBaselineGrid(p.baselineGrid) && validAlignmentGuides(p)
      && Array.isArray(p.items) && p.items.every(entry => validItem(entry, 0, master));
  }

  const masterIds = new Set(masters.map(entry => entry?.id));
  return masterIds.size === masters.length
    && graphics.every(entry => {
      if (!validPage(entry, true)) return false;
      const slots = graphicSlots(entry);
      return slots.length <= maxGraphicSlots && new Set(slots.map(slot => slot.textSlotId)).size === slots.length;
    })
    && masters.every(entry => validPage(entry, true) && typeof entry.id === 'string'
      && /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i.test(entry.id))
    && Array.isArray(value.pages) && value.pages.length > 0 && value.pages.length <= maxReportPages
    && value.pages.every(entry => validPage(entry, false) && validPageLayout(entry.layout, entry)
      && (entry.backgroundColor == null || validPaintColor(entry.backgroundColor))
      && (entry.id == null || validPageId(entry.id))
      && (entry.bookmark == null || [1, 2, 3].includes(entry.bookmark))
      && (entry.masterId == null || masterIds.has(entry.masterId)))
    && new Set(value.pages.filter(entry => entry.id != null).map(entry => entry.id)).size ===
      value.pages.filter(entry => entry.id != null).length;
}

export async function readProjectFile({file, readBundle}: ProjectFileInput) {
  if (!readBundle && file.size > maxTemplateJsonBytes) throw Error('The project file is too large.');
  const data: unknown = readBundle ? await readBundle() : JSON.parse(await file.text());
  if (!validScene(data)) throw Error('This is not a valid Folio project.');
  return data;
}
