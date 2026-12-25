import type {TemplateBundle} from '../template-bundle.js';
import type {editorOutput} from './editor-output.js';
import {proofPageIndex} from './layer-visibility.js';
import type {printProof} from './print-proof.js';
import type {ProofBaseline} from './proof-model.js';
import type {EditableProject} from './project-state.js';
import {reflowReport, requestPdf, requireCleanOutput, templateOutput} from './report-output.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {describeTemplateData} from './template-data.js';
import {templateInputUsage, type InputUse} from './template-input-usage.js';
import {assessTrialData, configureTemplate, templateImageDraft, templateTextFrame, type TemplateEdit} from './template-project.js';

export type TrialCheck = {
  pageCount: number;
  warnings: number;
  issues: number;
  review: (beforeLocate: () => void, filename?: string) => void;
};
export type TrialProof = {name: string; references: {id: string; name: string; edit: () => Promise<TemplateEdit>}[]};
export type TemplateDataConnection = {
  scene: EditableProject;
  canPlace: boolean;
  usages: ReadonlyMap<string, readonly InputUse[]>;
  locate: (id: number) => void;
  apply: (owner: EditableProject, edit: TemplateEdit) => Promise<void>;
  proof: (owner: EditableProject, edit: TemplateEdit, trial?: TrialProof) => Promise<void>;
  check: (owner: EditableProject, edit: TemplateEdit) => Promise<TrialCheck>;
  render: (owner: EditableProject, edit: TemplateEdit) => Promise<Blob>;
  prepareBundle: (owner: EditableProject, edit: TemplateEdit) => TemplateBundle;
  download: (value: object, title: string, kind: 'schema' | 'data' | 'bundle' | 'reports') => void;
};

type EditorLocation = {report: EditableProject; page: ScenePage; pageIndex: number; revision: number; canPlace: boolean};
type TemplateOptions = {
  current: () => EditorLocation;
  activatePage: (index: number) => void;
  revealObject: (target: {owner: ScenePage; entry: SceneLayer; trail: string[]}) => void;
  replaceReport: (report: EditableProject) => void;
  select: (entry: SceneLayer) => void;
  useSelectTool: () => void;
  recordKey: (owner: ScenePage) => string | undefined;
  change: (apply: () => void, message: string) => void;
  openProof: ReturnType<typeof printProof>['open'];
  showPreflight: ReturnType<typeof editorOutput>['show'];
  download: (bytes: Blob, extension: string, title: string) => void;
};

const changedReport = 'The report changed. Reopen Template data.';

export function templateDataSession(options: TemplateOptions) {
  function capture(owner: EditableProject) {
    const location = options.current();
    if (location.report !== owner) throw Error(changedReport);
    const {revision, page, pageIndex, canPlace} = location;
    function isCurrent() {
      const latest = options.current();
      return latest.report === owner && latest.revision === revision;
    }
    return {page, pageIndex, canPlace, isCurrent};
  }

  function download(value: object, title: string, kind: Parameters<TemplateDataConnection['download']>[2]) {
    if (kind === 'bundle' || kind === 'reports') {
      if (!(value instanceof Blob)) throw Error('The template archive could not be downloaded.');
      options.download(value, kind === 'reports' ? '-reports.zip' : '.folio.zip', title);
      return;
    }
    const type = kind === 'schema' ? 'application/schema+json' : 'application/json';
    options.download(new Blob([JSON.stringify(value, null, 2)], {type}), '.' + kind + '.json', title);
  }

  async function apply(owner: EditableProject, edit: TemplateEdit) {
    const {placement, updates, tables, imageValues} = edit;
    const {page, pageIndex, canPlace, isCurrent} = capture(owner);
    if (placement && !canPlace) throw Error('Open a report page to place live text.');
    const entry = placement && templateTextFrame(page, placement, tables[placement.tableId] ?? owner.tables[placement.tableId]);
    const canApply = () => {
      const latest = options.current();
      return isCurrent() && (!entry || (latest.page === page && latest.canPlace));
    };
    const draft = imageValues && Object.values(imageValues).some(value => value !== null)
      ? await templateImageDraft(owner, edit, canApply) : null;
    if (!canApply()) throw Error(changedReport);
    options.change(() => {
      if (draft) options.replaceReport(draft);
      else configureTemplate(owner, edit);
      if (entry) {
        const destination = draft ? draft.pages[pageIndex] : page;
        destination.items.push(entry);
        options.select(entry);
      }
    }, entry ? 'Live text placed on the page' : updates ? 'Template data applied' : 'Template inputs saved');
    if (entry) options.useSelectTool();
  }

  async function proof(owner: EditableProject, edit: TemplateEdit, trial?: TrialProof) {
    const {pageIndex, isCurrent} = capture(owner);
    const {output, issues} = await assessTrialData(owner, edit, isCurrent);
    if (!output) throw Error(issues[0]?.detail ?? 'The report has no printable output.');
    const baselines: ProofBaseline[] = [{id: 'project', label: 'Project data', async output() {
      if (!isCurrent()) throw Error(changedReport);
      return templateOutput(structuredClone(owner));
    }}];
    for (const reference of trial?.references ?? []) {
      baselines.push({id: reference.id, label: reference.name, async output() {
        const {output, issues} = await assessTrialData(owner, await reference.edit(), isCurrent);
        if (!output) throw Error(issues[0]?.detail ?? 'The report has no printable output.');
        return output;
      }});
    }
    await options.openProof(output, proofPageIndex(output, owner, pageIndex, options.recordKey(owner.pages[pageIndex])), issues, {
      preview: true, pageIds: new Set(owner.pages.map(page => page.id)), trialName: trial?.name, baselines
    });
  }

  async function check(owner: EditableProject, edit: TemplateEdit): Promise<TrialCheck> {
    const {isCurrent} = capture(owner);
    const {output, issues} = await assessTrialData(owner, edit, isCurrent);
    const pageCount = output?.pages.length ?? 0;
    const warnings = issues.filter(issue => issue.warning).length;
    // Keep navigation data without retaining each expanded report during batch checks.
    const messages = issues.map(({entry, ...issue}) => ({...issue, entry: entry && {name: entry.name}}));
    return {
      pageCount, warnings, issues: issues.length - warnings,
      review(beforeLocate, filename) {
        if (isCurrent()) options.showPreflight('trial', null, messages, beforeLocate, {pageCount, filename});
      }
    };
  }

  async function render(owner: EditableProject, edit: TemplateEdit) {
    const {isCurrent} = capture(owner);
    const result = await assessTrialData(owner, edit, isCurrent);
    return (await requestPdf(requireCleanOutput(result))).blob();
  }

  function prepareBundle(owner: EditableProject, edit: TemplateEdit) {
    if (options.current().report !== owner) throw Error(changedReport);
    const project = structuredClone(owner);
    configureTemplate(project, edit);
    reflowReport(project);
    return {project, ...describeTemplateData(project)};
  }

  return (report: EditableProject): TemplateDataConnection => {
    const {byTable, targets} = templateInputUsage(report);
    return {
      scene: report, canPlace: options.current().canPlace, usages: byTable, apply, proof, check, render, prepareBundle, download,
      locate(id) {
        if (options.current().report !== report) throw Error(changedReport);
        const target = targets.get(id);
        if (!target) return;
        if (target.entry) options.revealObject(target);
        else {
          const index = report.pages.findIndex(page => page === target.owner);
          if (index >= 0) options.activatePage(index);
        }
      }
    };
  };
}
