import {walkItems} from './graphics.js';
import {layerHidden, proofPageIndex} from './layer-visibility.js';
import type {printProof} from './print-proof.js';
import type {EditableProject} from './project-state.js';
import {reviseProofNotes} from './proof-notes.js';
import {assessOutput, collectExportIssues, requestPdf, visibleOutput, type IssueKind} from './report-output.js';
import {pageRecords} from './repeat-pages.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {tableFrames} from './tables.js';

type ExportReport = Parameters<typeof requestPdf>[0];
type OutputIssue = ReturnType<typeof assessOutput>['issues'][number];
type Issue = Omit<OutputIssue, 'entry'> & {entry?: {name: string}};
type ReviewMode = 'check' | 'export' | 'trial';
export type PreflightReview = {
  mode: ReviewMode;
  issues: {id: number; kind: IssueKind; location: string; name: string; detail: string;
    omittedText?: string; warning?: boolean; canLocate: boolean}[];
  canExport: boolean;
  pageCount?: number;
  filename?: string;
};
export type PreflightAction = {action: 'locate' | 'export'; id?: number};
type ReviewSession = {mode: ReviewMode; owner: EditableProject; output: ExportReport | null; issues: readonly Issue[]; beforeLocate?: () => void};
type Target = {entry: SceneLayer; owner: ScenePage; trail: string[]};
type Options = {
  current: () => {report: EditableProject; pageIndex: number};
  openProof: ReturnType<typeof printProof>['open'];
  previewedRecord: (owner: ScenePage) => ReturnType<typeof pageRecords>[number] | undefined;
  setRecordPreview: (owner: ScenePage, row: ReturnType<typeof pageRecords>[number]) => void;
  activatePage: (index: number, options?: {focusPage: boolean}) => void;
  revealObject: (target: Target) => void;
  focusCanvas: () => void;
  change: (apply: () => void, message: string, settings: {refreshDerived: boolean}) => void;
  showReview: (review: PreflightReview) => void;
  exportBusy: (busy: boolean) => void;
  download: (blob: Blob, extension: string, title: string) => void;
  feedback: (message: string) => void;
};

function pathTo(items: readonly SceneLayer[], target: SceneLayer, path: string[] = []): string[] | undefined {
  for (const entry of items) {
    if (entry === target) return path;
    const nested = entry.children && pathTo(entry.children, target, [...path, entry.id]);
    if (nested) return nested;
  }
}

export function editorOutput(options: Options) {
  let review: ReviewSession | null = null;
  let exporting = false;
  const {current, feedback} = options;

  function locate(report: EditableProject, {target, pageId}: Issue) {
    if (!target) return;
    const {scope, ownerId, entryId, trail, tableId, recordKey} = target;
    const owners = scope === 'page' ? report.pages : scope === 'master' ? report.masters : report.graphics;
    const owner = owners.find(candidate => candidate.id === ownerId);
    if (!owner && tableId) {
      const frame = tableFrames(report, tableId).find(candidate => candidate.visible && !layerHidden(candidate.item, report.tables));
      if (frame) {
        options.revealObject({entry: frame.item, owner: frame.owner, trail: pathTo(frame.owner.items, frame.item) ?? []});
        options.focusCanvas();
      }
      return;
    }
    if (!owner) return;
    if (recordKey !== undefined && scope === 'page') {
      const record = pageRecords(report, owner).find(candidate => candidate.key === recordKey);
      if (record) options.setRecordPreview(owner, record);
    }
    const printedPage = report.pages.findIndex(candidate => candidate.id === pageId);
    if (!entryId) {
      const index = scope === 'page' ? report.pages.findIndex(candidate => candidate === owner) : printedPage;
      if (index >= 0) options.activatePage(index, {focusPage: true});
      return;
    }

    const entry = [...walkItems(owner.items)].find(candidate => candidate.id === entryId);
    if (!entry) return;
    if (scope !== 'page' && printedPage >= 0) options.activatePage(printedPage);
    options.revealObject({entry, owner, trail: trail ?? pathTo(owner.items, entry) ?? []});
    options.focusCanvas();
  }

  async function exportPdf(source: ExportReport) {
    if (exporting) return;
    exporting = true;
    options.exportBusy(true);
    feedback('Exporting native PDF…');
    try {
      const response = await requestPdf(source);
      options.download(await response.blob(), '.pdf', source.title);
      feedback('PDF exported');
    } catch (error) {
      feedback(error instanceof Error ? error.message : String(error));
    } finally {
      exporting = false;
      options.exportBusy(false);
    }
  }

  function show(mode: ReviewMode, output: ExportReport | null, issues: readonly Issue[], beforeLocate?: () => void,
    {pageCount = output?.pages.length, filename}: {pageCount?: number; filename?: string} = {}) {
    const {report} = current();
    review = {mode, owner: report, output, issues, beforeLocate};
    options.showReview({
      mode, pageCount, filename, canExport: mode === 'export' && output !== null,
      issues: issues.map(({entry, kind, location, detail, target, omittedText, warning}, id) =>
        ({id, kind, location, detail, omittedText, warning, name: entry?.name ?? '', canLocate: Boolean(target &&
          (target.scope !== 'page' || target.tableId || report.pages.some(page => page.id === target.ownerId)))}))
    });
  }

  function run(mode: Exclude<ReviewMode, 'trial'>) {
    const {output, issues} = assessOutput(current().report);
    if (mode === 'export' && output && !issues.length) void exportPdf(output);
    else show(mode, output, issues);
  }

  function respond({action, id}: PreflightAction) {
    const session = review;
    review = null;
    if (!session || session.owner !== current().report) return;
    if (action === 'export' && session.mode === 'export' && session.output) void exportPdf(session.output);
    if (action === 'locate' && id !== undefined) {
      const issue = session.issues[id];
      if (!issue?.target) return;
      session.beforeLocate?.();
      if (session.owner === current().report) locate(session.owner, issue);
    }
  }

  function openProof() {
    const {report, pageIndex} = current();
    let output: ExportReport;
    try {
      output = visibleOutput(report);
    } catch (error) {
      feedback(error instanceof Error ? error.message : String(error));
      return;
    }
    const pageIds = new Set(report.pages.map(page => page.id));
    void options.openProof(structuredClone(output), proofPageIndex(output, report, pageIndex,
      options.previewedRecord(report.pages[pageIndex])?.key), collectExportIssues(output), {
      pageIds,
      updateNotes(pageId, action) {
        if (report !== current().report) throw Error('The report changed. Open Print proof again.');
        const owner = report.pages.find(page => page.id === pageId);
        if (!owner) throw Error('This page is no longer available.');
        const notes = reviseProofNotes(owner, action);
        options.change(() => {
          if (notes.length) owner.proofNotes = notes;
          else delete owner.proofNotes;
        }, 'Review notes updated', {refreshDerived: false});
        return notes;
      }
    });
  }

  return {show, run, respond, openProof, close: () => { review = null; }};
}
