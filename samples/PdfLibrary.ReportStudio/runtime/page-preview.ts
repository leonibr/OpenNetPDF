import {contentsEntries, layoutContents} from './contents.js';
import {graphicTextItems} from './graphic-slots.js';
import {graphicClosure, walkItems} from './graphics.js';
import {conditionResult, layerHidden, printedPageIndex} from './layer-visibility.js';
import {pageContext} from './masters.js';
import {previewRecordPhoto} from './record-photos.js';
import {pageRecords} from './repeat-pages.js';
import {defaultRecordRow, visibleOutput} from './report-output.js';
import type {renderPage} from './scene.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {measureRun, textFrameBounds} from './text-layout.js';

type Report = Parameters<typeof visibleOutput>[0];
type RecordPreview = ReturnType<typeof pageRecords>[number];
type RecordChoice = RecordPreview & {tableId: string; keyColumn: string};
type RenderOptions = NonNullable<Parameters<typeof renderPage>[1]>;

export function recordPreviews() {
  const choices = new Map<string, RecordChoice>();

  function selected(report: Pick<Report, 'tables' | 'templateInputs'>, owner?: ScenePage | null,
    records: readonly RecordPreview[] = pageRecords(report, owner ?? undefined)) {
    const choice = owner?.id ? choices.get(owner.id) : undefined;
    const repeat = owner?.repeatFor;
    if (!choice || !repeat || choice.tableId !== repeat.tableId || choice.keyColumn !== repeat.keyColumn) return records[0];

    const candidates = records.filter(record => record.key === choice.key);
    return (candidates.length === 1 ? candidates[0] : candidates.find(record => record.row === choice.row)) ?? records[0];
  }

  function row(report: Pick<Report, 'tables' | 'templateInputs'>, owner: ScenePage) {
    return owner.id && choices.has(owner.id) ? selected(report, owner)?.row ?? 0 : defaultRecordRow(report, owner);
  }

  function select(report: Pick<Report, 'tables' | 'templateInputs'>, owner: ScenePage, record: RecordPreview) {
    const {id, repeatFor} = owner;
    if (!id || !repeatFor) return;
    if (record.row === defaultRecordRow(report, owner)) choices.delete(id);
    else choices.set(id, {tableId: repeatFor.tableId, keyColumn: repeatFor.keyColumn, ...record});
  }

  return {selected, row, select, get size() {return choices.size;},
    clear: () => choices.clear(), delete: (id: string) => choices.delete(id)};
}

function hasPageField(items: readonly SceneLayer[]) {
  for (const item of walkItems(items)) if (item.pageField) return true;
  return false;
}

export function pagePreview(refreshPhoto: () => void) {
  let outputs = new WeakMap<Report, Report>();

  function output(report: Report) {
    const cached = outputs.get(report);
    if (cached) return cached;
    let projected: Report;
    try {
      projected = visibleOutput(report);
    } catch {
      const pages = report.pages.filter(page => conditionResult(page.visibilityRule, report.tables) !== 'hidden');
      projected = {...report, pages};
    }
    outputs.set(report, projected);
    return projected;
  }

  function contents(report: Report, owner: ScenePage) {
    return contentsEntries(output(report), owner);
  }

  function options(report: Report, entry: ScenePage, index: number, records?: ReturnType<typeof recordPreviews>): RenderOptions {
    let entries: ReturnType<typeof contents> | undefined;
    let contextReport = report, contextIndex = index;
    const master = report.masters.find(candidate => candidate.id === entry.masterId);
    const roots = [...entry.items, ...(master?.items ?? [])];
    if (hasPageField(roots) || graphicClosure(roots, report.graphics).some(graphic => hasPageField(graphic.items))) {
      const projected = output(report);
      const target = report.pages[index];
      const printed = printedPageIndex(projected, target.id, records?.selected(report, target)?.key);
      if (printed >= 0) {
        contextReport = projected;
        contextIndex = printed;
      }
    }
    const previewRow = entry.repeatFor ? (records ? records.row(report, entry) : defaultRecordRow(report, entry)) : 0;
    return {
      images: report.images, graphics: report.graphics, graphicParts: (instance, graphic) => graphicTextItems(instance, graphic, report),
      frameBounds: block => block.height == null ? undefined : textFrameBounds({...block, height: block.height}),
      context: pageContext(contextReport, contextIndex), measure: measureRun,
      photoArtwork: entry.repeatFor ? item => previewRecordPhoto(report, entry, item, previewRow, refreshPhoto) : undefined,
      colorOverrides: report.colorOverrides, hidden: item => layerHidden(item, report.tables), master,
      layoutContents: (frame, height) => layoutContents(frame, entries ??= contents(report, entry), height)
    };
  }

  return {contents, options, invalidate: () => { outputs = new WeakMap(); }};
}
