import {materializeRecordPhotos, recordPhotoSource} from './record-photos.js';
import {pageRecords, repeatedOutput} from './repeat-pages.js';
import {contentsEntries, layoutContents, materializeContents} from './contents.js';
import {resolveDataText, storyData} from './data-text.js';
import {readSpecimenTable} from './leaf-specimen.js';
import {connectSpecimenHeaders, readSpecimenResults, reflowSpecimenResults} from './specimen-results.js';
import {readReserveTable} from './reserve-study.js';
import {prepareShadowExport} from './shadows.js';
import {drawingHeight, walkItems} from './graphics.js';
import {lineAnnotations} from './line-chart.js';
import {chartScaleIssue} from './chart-scale.js';
import {chartDataset} from './chart-data.js';
import {graphicSlots, graphicTextItems, materializeGraphicText, resolveGraphicSlot, validGraphicSlotText} from './graphic-slots.js';
import {dispatchSources, leafResultsSources, syncDispatchData, syncLeafSpecimens} from './report-data.js';
import {evaluateTableCalculations, tableSourceClosure} from './table-calculations.js';
import {reflowTables, tableBindings, tableFormatIssue} from './tables.js';
import {paginatedOutput} from './template-pagination.js';
import {tablePrintIssue} from './table-print-view.js';
import {tableHighlightIssue} from './table-highlights.js';
import {applyRecordLayerVisibility, conditionResult, resolveOutputVisibility} from './layer-visibility.js';
import {textTrimIssues} from './text-trim.js';
import {chartLegendIssue, reflowCharts} from './authoring.js';
import {reflowText, omittedParagraphText} from './text-layout.js';
import {svg, renderPage} from './scene.js';

import type {DataField} from './data-text.js';
import type {Box} from './proof-model.js';
import type {ColorOverrides, SceneLayer, ScenePage, SharedGraphic, TextStyle} from './scene-model.js';
import type {Table} from './table-model.js';
import type {TemplateInput} from './template-data.js';

export type OutputReport = {
  title: string; pages: ScenePage[]; masters: ScenePage[]; graphics: SharedGraphic[];
  tables: Record<string, Table>; images: Record<string, string>; imageNames?: Record<string, string>;
  firstPageNumber?: number; colorOverrides?: ColorOverrides; templateInputs?: TemplateInput[];
  stories?: Record<string, string>; storyStyles?: Record<string, TextStyle[]>; storyFields?: Record<string, DataField[]>;
};
type Target = {scope: 'page' | 'master' | 'graphic'; ownerId?: string; recordKey?: string; entryId?: string; trail?: string[]; tableId?: string};
export type IssueKind = 'layout' | 'data' | 'links' | 'report';
type OutputIssue = {kind: IssueKind; location: string; detail: string; index?: number; pageId?: string;
  entry?: SceneLayer | ScenePage; target?: Target; omittedText?: string; warning?: boolean};
export type LocatedIssue = OutputIssue & {index: number; entry: SceneLayer | ScenePage; target: Target};
type Assessment<Report> = {output: Report; issues: LocatedIssue[]} | {output: null; issues: OutputIssue[]};

export function defaultRecordRow(report: Pick<OutputReport, 'tables' | 'templateInputs'>, owner: ScenePage) {
  return owner.repeatFor?.view ? pageRecords(report, owner)[0]?.row ?? 0 : 0;
}

export function reflowReport(report: OutputReport, recordRow: (owner: ScenePage) => number | undefined = owner => defaultRecordRow(report, owner)) {
  reflowTables(report);
  syncDispatchData(report);
  syncLeafSpecimens(report);
  reflowSpecimenResults(report);
  reflowText(report, recordRow);
  reflowCharts(report);
}

export function visibleOutput<Report extends OutputReport>(report: Report) {
  const visible = resolveOutputVisibility(report);
  const projected = repeatedOutput(visible);
  if (projected !== visible) applyRecordLayerVisibility(projected);
  if (projected !== visible || visible.pages.length !== report.pages.length) reflowReport(projected);
  return paginatedOutput(projected);
}

export function templateOutput<Report extends OutputReport>(report: Report) {
  reflowReport(report);
  return visibleOutput(report);
}

export function collectExportIssues(report: OutputReport): LocatedIssue[] {
  const issues: LocatedIssue[] = [];
  const checkedGraphics = new Set<string>();
  const graphics = new Map(report.graphics.map(graphic => [graphic.id, graphic]));
  const materialized = new WeakMap<SceneLayer, SceneLayer[]>();
  function placedText(entry: SceneLayer, graphic: SharedGraphic) {
    const cached = materialized.get(entry);
    if (cached) return cached;
    const items = graphicTextItems(entry, graphic, report);
    materialized.set(entry, items);
    return items;
  }
  const calculations = evaluateTableCalculations(report.tables);
  const reported = new Set<string>(), printReported = new Set<string>(), dataStories = new Set<string>();
  const pageIds = new Set<string | null | undefined>(report.pages.map(entry => entry.id));
  const dispatchIds = new Set([...dispatchSources(report)].map(({id}) => id));
  const leafIds = new Set([...leafResultsSources(report)].map(({id}) => id));
  const reserveIds = new Set(report.pages.flatMap(owner => [...walkItems(owner.items)])
    .flatMap(entry => entry.reserveStudy?.id ? [entry.reserveStudy.id] : []));
  function visit(entry: SceneLayer, index: number, owner: ScenePage, scope: Target['scope'],
    trail: string[] = [], protectedBy: Target | null = null) {
    if (entry.hidden) return;
    const target = protectedBy ?? {ownerId: owner.repeatRecord?.pageId ?? owner.id, recordKey: owner.repeatRecord?.key, scope, entryId: entry.id, trail,
      tableId: entry.tableFrame?.tableId};
    const pageId = report.pages[index].id;
    const location = scope === 'page' ? 'Page ' + (index + 1) + ' · ' + owner.name
      : (scope === 'master' ? 'Master ' : 'Graphic ') + owner.name;
    function flag(detail: string, kind: IssueKind = 'data', omittedText = '') {
      issues.push({entry, index, pageId, location, target, kind, detail, omittedText});
    }
    if (conditionResult(entry.visibilityRule, report.tables, owner.repeatRecord ?? null) === 'missing')
      flag(entry.visibilityRule?.record ? 'The current-record visibility source is unavailable.'
        : 'The layer visibility source is unavailable.');
    if (entry.recordPhoto) {
      const {issue} = recordPhotoSource(report, owner, entry);
      if (issue) flag(issue);
    }
    if (entry.textBlock?.overflow || entry.tableFrame?.overflow) {
      const detail = entry.tableFrame ? entry.tableFrame.overflow + ' rows' : entry.textBlock?.overflow + ' characters';
      flag(detail + ' overset', 'layout', omittedParagraphText(entry, report));
    }
    if (entry.contents) {
      const {overflow} = layoutContents(entry.contents, contentsEntries(report, owner), drawingHeight(entry, owner));
      if (overflow) flag(overflow + ' contents entries overset', 'layout');
    }
    const dispatchId = entry.chart?.dispatchSource ?? entry.dispatchTotalSource
      ?? entry.textBlock?.dispatchSource ?? entry.reserveStudy?.dispatchSource;
    if (dispatchId && !dispatchIds.has(dispatchId))
      flag('The evening dispatch figure is missing.');
    if (entry.textBlock?.reserveSource && !reserveIds.has(entry.textBlock.reserveSource))
      flag('The battery lease scenarios are missing.');
    const reserveBinding = entry.reserveStudy?.tableBinding;
    if (reserveBinding) {
      const data = readReserveTable(reserveBinding, report.tables[reserveBinding.tableId]);
      if (data.issue) flag(data.issue);
    }
    const specimen = entry.leafSpecimen;
    if (specimen?.resultsSource && specimen.scorchLinked !== false && !leafIds.has(specimen.resultsSource))
      flag('The greenhouse trial results are missing.');
    if (specimen?.tableBinding) {
      const binding = specimen.tableBinding;
      const measurements = readSpecimenTable(binding, report.tables[binding.tableId]);
      if (measurements.issue) flag(measurements.issue);
    }
    if (entry.specimenResults) {
      const results = readSpecimenResults(entry.specimenResults, report.tables);
      if (results.issue) flag(results.issue);
    }
    const chart = entry.chart;
    if (chart && (chart.binding || chart.valueAxis || chart.referenceLine || chart.legendPlacement
        || ['marks', 'stacked-marks', 'line', 'total'].includes(chart.style))) {
      const dataset = chartDataset(chart, chart.binding ? report.tables[chart.binding.tableId] : undefined);
      const issue = dataset.issue || lineAnnotations(chart, dataset).issue || chartScaleIssue(chart, dataset)
        || chartLegendIssue(chart, dataset);
      if (issue || dataset.invalid) flag(issue || dataset.invalid + ' invalid chart values');
    }
    const tableIds = tableBindings(entry, report.storyFields).map(binding => binding.tableId);
    if (entry.tableFrame) {
      const id = entry.tableFrame.tableId;
      tableIds.push(id);
      const table = report.tables[id];
      if (table && !printReported.has(id)) {
        printReported.add(id);
        for (const detail of [tablePrintIssue(table), tableHighlightIssue(table), tableFormatIssue(table)]) {
          if (detail) flag(detail);
        }
      }
    }
    for (const id of tableSourceClosure(tableIds, report.tables)) {
      if (reported.has(id)) continue;
      const detail = calculations.get(id)?.issues[0];
      if (detail) {
        reported.add(id);
        flag(detail);
      }
    }
    const thread = entry.textBlock?.thread;
    const textData = entry.textBlock?.dataText ?? storyData(report, thread);
    if (textData && (!thread || !dataStories.has(thread))) {
      if (thread) dataStories.add(thread);
      if (textData.fields.some(field => field.kind === 'record' && field.recordRow === undefined))
        flag('Current-record fields need a repeating page with the same dataset.');
      else {
        const {issues: dataIssues} = resolveDataText(textData, report.tables);
        if (dataIssues.length) flag(dataIssues[0]);
      }
    }
    if (entry.link && !pageIds.has(entry.link.target))
      flag(entry.link.target ? 'Missing link destination' : 'Choose a link destination', 'links');
    const lockedTarget = protectedBy ?? (entry.locked ? target : null);
    for (const child of entry.children || []) visit(child, index, owner, scope, [...trail, entry.id], lockedTarget);
    const graphic = entry.graphicId ? graphics.get(entry.graphicId) : undefined;
    if (graphic) {
      if (entry.graphicText) {
        for (const slot of graphicSlots(graphic)) {
          if (!slot.textSlotId) continue;
          const value = entry.graphicText[slot.textSlotId];
          if (value === undefined) continue;
          const {text, issues} = resolveGraphicSlot(value, report.tables);
          for (const issue of issues) flag('“' + slot.name + '” · ' + issue);
          if (!validGraphicSlotText(slot, text))
            flag('“' + slot.name + '” has unsupported placement text or exceeds its length limit.', 'layout');
        }
      }
      const parts = placedText(entry, graphic);
      if (parts !== graphic.items) {
        for (const part of parts) visit(part, index, owner, scope, trail, target);
      } else if (!checkedGraphics.has(graphic.id)) {
        checkedGraphics.add(graphic.id);
        for (const part of graphic.items) visit(part, index, graphic, 'graphic');
      }
    }
  }
  report.pages.forEach((owner, index) => {
    if (conditionResult(owner.visibilityRule, report.tables) === 'missing')
      issues.push({entry: owner, index, pageId: owner.id, location: 'Page ' + (index + 1),
        target: {ownerId: owner.id, scope: 'page'}, kind: 'data', detail: 'The page visibility source is unavailable.'});
    owner.items.forEach(entry => visit(entry, index, owner, 'page'));
  });
  for (const master of report.masters) {
    const index = report.pages.findIndex(page => page.masterId === master.id);
    if (index !== -1) master.items.forEach(entry => visit(entry, index, master, 'master'));
  }
  for (const issue of textTrimIssues(report, graphics, placedText)) issues.push(issue);
  return issues;
}

export function assessOutput<Report extends OutputReport>(report: Report): Assessment<Report> {
  let output;
  try { output = visibleOutput(report); }
  catch (error) {
    return {output: null, issues: [{kind: 'report', location: 'Report output', detail: error instanceof Error ? error.message : 'The report output could not be prepared.'}]};
  }
  return {output, issues: collectExportIssues(output)};
}

export function requireCleanOutput<Report extends OutputReport>({output, issues}: Assessment<Report>) {
  if (output === null) throw Error(issues[0]?.detail ?? 'The report has no printable output.');
  const blockers = issues.filter(issue => !issue.warning);
  if (blockers.length) {
    const details = blockers.slice(0, 5).map(({location, entry, detail}) =>
      location + (entry ? ', ' + entry.name : '') + ': ' + detail);
    throw Error('Template data produced ' + blockers.length + ' export issue(s). ' + details.join(' · '));
  }
  return output;
}

export function summarizePreflight(project: Pick<OutputReport, 'pages'>, {output, issues}: Assessment<OutputReport>) {
  const authoredPages = new Set(project.pages.map(page => page.id).filter(Boolean));
  return {
    ready: Boolean(output) && issues.every(issue => issue.warning),
    pageCount: output?.pages.length ?? 0,
    issues: issues.map(({kind, detail, location, entry, index, target, omittedText, warning}) => {
      const printed = index === undefined ? undefined : output?.pages[index];
      const page = output && index !== undefined && printed
        ? {number: index + 1, folio: (output.firstPageNumber ?? 1) + index, name: printed.name} : undefined;
      const hasTarget = target?.ownerId && (target.scope !== 'page' || authoredPages.has(target.ownerId)) ? target : undefined;
      return {
        kind, detail, location,
        ...(omittedText ? {omittedText} : {}),
        ...(warning ? {warning} : {}),
        ...(page ? {page} : {}),
        ...(entry && target?.entryId ? {layer: entry.name} : {}),
        ...(hasTarget ? {target: {
          scope: hasTarget.scope, ownerId: hasTarget.ownerId,
          ...(hasTarget.entryId ? {layerId: hasTarget.entryId, groupPath: hasTarget.trail} : {})
        }} : {})
      };
    })
  };
}

type PdfRequest = {prepared?: boolean; proof?: boolean; signal?: AbortSignal};

export async function requestPdf(source: OutputReport, options: PdfRequest = {}) {
  const artwork = options.prepared ? source : await materializeRecordPhotos(source, options.signal);
  const clean = artwork.pages.some(page => page.proofNotes) ? {...artwork, pages: artwork.pages.map(({proofNotes, ...page}) => page)} : artwork;
  const report = await prepareShadowExport(connectSpecimenHeaders(materializeGraphicText(materializeContents(clean))), renderPage, svg);
  const response = await fetch('/api/export' + (options.proof ? '?proof=true' : ''),
    {method: 'POST', headers: {'Content-Type': 'application/json'}, body: JSON.stringify(report), signal: options.signal});
  if (!response.ok) {
    const body: unknown = await response.json().catch(() => null);
    throw Error(body && typeof body === 'object' && 'error' in body && typeof body.error === 'string' && body.error
      ? body.error : 'PDF export failed.');
  }
  return response;
}

const validBox = (value: unknown): value is Box =>
  Array.isArray(value) && value.length === 4 && value.every(Number.isFinite);

const validPageBoxes = (value: unknown): value is [Box, Box, Box] =>
  Array.isArray(value) && value.length === 3 && value.every(validBox);

export async function generateProof(source: OutputReport, signal: AbortSignal) {
  const artwork = await materializeRecordPhotos(source, signal);
  const response = await requestPdf(artwork, {proof: true, signal, prepared: true});
  const header = response.headers.get('X-Folio-Print-Boxes');
  const boxes: unknown = header ? JSON.parse(header) : null;
  if (!Array.isArray(boxes) || boxes.length !== source.pages.length || !boxes.every(validPageBoxes))
    throw Error('Page boxes are missing from the native PDF proof.');
  return {boxes, bytes: await response.blob(), artwork};
}
