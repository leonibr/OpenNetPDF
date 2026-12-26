import {stageLayerStack} from './graphic-authoring.js';
import {validGraphicGraph} from './graphics.js';
import {leaseInspectorState, leaseParagraphs, linkedLease, planLeaseEdit, type LeaseInspectorCommand} from './lease-inspector.js';
import type {EditableProject} from './project-state.js';
import {copyFigureToDataPage, dispatchLink, planFigureEdit, sampleFigureInspector, type SampleFigureCommand} from './sample-figure-inspector.js';
import {newItem} from './scene.js';
import type {Rect, SceneLayer, ScenePage} from './scene-model.js';
import {planSpecimenEdit, specimenInspectorState, specimenResultSource, specimenTextLink, type SpecimenCommand} from './specimen-inspector.js';
import {readSpecimenResults, resultsFields, specimenResultsBinding} from './specimen-results.js';
import {maxReportPages} from './template-pagination.js';

type Location = {
  report: EditableProject;
  owner: ScenePage;
  pageIndex: number;
  items: SceneLayer[];
  selection: SceneLayer[];
  trail: readonly string[];
  inDefinition: boolean;
  blocked: boolean;
  dragging: boolean;
};
type Options = {
  current: () => Location | null;
  select: (entry: SceneLayer) => void;
  selectPage: (index: number) => void;
  add: (entry: SceneLayer) => void;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
  bounds: (id: string) => Rect | null;
  layerHeight: (entry: SceneLayer) => number;
  openTable: (id: string) => void;
  reveal: (index: number, entry: SceneLayer) => void;
};
type LayerCommand<T> = {id: string; command: T};
type Selected = Location & {entry: SceneLayer};
export type SpecimenLayerEdit = LayerCommand<SpecimenCommand>;
export type LeaseLayerEdit = LayerCommand<LeaseInspectorCommand>;
export type SampleFigureLayerEdit = LayerCommand<SampleFigureCommand>;
export type ResultsField = typeof resultsFields[number][0];
export type SpecimenResultsEdit = {id: string; key: ResultsField | 'source' | 'edit'; value: string};
export type LeasePresentationEdit = {id: string; choice: 'legend' | 'assumptions' | 'alternatives' | 'method'; enabled?: boolean};

function hasFigure(entry: SceneLayer): entry is Parameters<typeof planFigureEdit>[1] {
  return Boolean(entry.figure);
}

function resultsState(entry: SceneLayer, report: EditableProject) {
  const config = entry.specimenResults;
  if (!config) return null;
  const binding = config.binding;
  const table = binding && report.tables[binding.tableId];
  return {
    id: entry.id, tableId: binding?.tableId ?? '', issue: readSpecimenResults(config, report.tables).issue,
    tables: Object.entries(report.tables).filter(([id, table]) => table.columns.length >= resultsFields.length
      || id === binding?.tableId).map(([id, table]) => ({id, label: table.name})),
    columns: (table?.columns ?? []).map(({id, label}) => ({id, label})),
    fields: resultsFields.map(([key, label]) => ({key, label, value: binding?.columns[key] ?? ''}))
  };
}

export type SpecimenResultsState = NonNullable<ReturnType<typeof resultsState>>;

export function sampleReportEditor(options: Options) {
  function currentSelection() {
    const location = options.current();
    if (!location || location.blocked || location.selection.length !== 1 || location.selection[0].locked) return null;
    return {...location, entry: location.selection[0]};
  }

  function selected(id: string, includeDrag = true) {
    const location = currentSelection();
    return location && location.entry.id === id && !(includeDrag && location.dragging) ? location : null;
  }

  function panels() {
    const live = currentSelection();
    if (!live) return {specimen: null, results: null, figure: null, lease: null, presentation: null};
    const {report, entry, inDefinition} = live;
    const study = entry.reserveStudy;
    return {
      specimen: specimenInspectorState(entry, report.pages, report.tables), results: resultsState(entry, report),
      figure: sampleFigureInspector(report, entry, inDefinition), lease: leaseInspectorState(entry, report.pages, report.tables),
      presentation: study?.terms ? {id: entry.id, legend: study.presentation?.legend !== false,
        assumptions: study.presentation?.assumptions !== false} : null
    };
  }

  function addResults() {
    const live = options.current();
    if (!live || live.inDefinition) return;
    options.add({...newItem('table', 'Specimen results matrix', []), specimenResults: {binding: null}});
  }

  function results({id, key, value}: SpecimenResultsEdit) {
    const live = selected(id, false);
    const config = live?.entry.specimenResults;
    if (!live || !config) return;
    const {tables} = live.report;
    const binding = config.binding;
    const table = binding && tables[binding.tableId];
    if (key === 'edit') {
      if (binding && table) options.openTable(binding.tableId);
    } else if (key === 'source') {
      if (!value || Object.hasOwn(tables, value))
        options.change(() => {config.binding = value ? specimenResultsBinding(value, tables[value]) : null;},
          'Specimen results source updated');
    } else if (binding && table && resultsFields.some(([field]) => field === key)
      && (!value || table.columns.some(column => column.id === value))) {
      options.change(() => {binding.columns[key] = value;}, 'Specimen results mapping updated');
    }
  }

  function specimen({id, command}: SpecimenLayerEdit) {
    const live = selected(id);
    if (!live) return;
    const {entry, report} = live;
    if (command.type === 'detach-text') {
      const link = specimenTextLink(entry);
      if (link) options.change(link.detach, link.specimen ? 'Specimen text detached' : 'Paragraph detached');
      return;
    }
    const specimen = entry.leafSpecimen;
    if (!specimen) return;
    if (command.type === 'open-source') {
      if (specimen.tableBinding) options.openTable(specimen.tableBinding.tableId);
    } else if (command.type === 'open-results') {
      const source = specimenResultSource(report.pages, specimen.resultsSource);
      if (source && !specimen.tableBinding) options.reveal(source.index, source.entry);
    } else {
      const plan = planSpecimenEdit(specimen, command, report.pages, report.tables);
      if (!plan) return;
      if ('error' in plan) options.feedback(plan.error);
      else options.change(() => {entry.leafSpecimen = plan.specimen;}, plan.message);
    }
  }

  function reserveParagraphs(live: Selected, study: NonNullable<SceneLayer['reserveStudy']>,
    choice: Parameters<typeof leaseParagraphs>[2]) {
    const {report, owner, entry, items, trail} = live;
    const {reserveSource, entries, message} = leaseParagraphs(owner, study, choice,
      choice === 'summary' ? options.bounds(entry.id) : null);
    const next = [...items, ...entries];
    const stage = <Page extends ScenePage>(pages: readonly Page[]) => stageLayerStack(pages, owner, next, trail);
    if (!validGraphicGraph(stage(report.pages), stage(report.masters), stage(report.graphics))) {
      options.feedback('Adding the linked text would exceed the report drawing limit.');
      return;
    }
    options.change(() => {
      study.id = reserveSource;
      items.push(...entries);
      options.select(entries[entries.length - 1]);
    }, message);
  }

  function lease({id, command}: LeaseLayerEdit) {
    const live = selected(id);
    if (!live) return;
    const {entry, report} = live;
    if (command.type === 'open-lease' || command.type === 'detach-lease') {
      const link = linkedLease(entry, report.pages);
      if (!link) return;
      if (command.type === 'detach-lease') options.change(link.detach, 'Lease scenario text detached');
      else if (link.target) options.reveal(link.index, link.target);
      return;
    }
    const study = entry.reserveStudy;
    if (!study) return;
    if (command.type === 'summary') {
      if (study.terms) reserveParagraphs(live, study, 'summary');
    } else if (command.type === 'open-table') {
      if (study.tableBinding) options.openTable(study.tableBinding.tableId);
    } else {
      const plan = planLeaseEdit(study, report.tables, command);
      if (!plan) return;
      if ('error' in plan) options.feedback(plan.error);
      else options.change(() => {entry.reserveStudy = plan.study;}, plan.message);
    }
  }

  function presentation({id, choice, enabled}: LeasePresentationEdit) {
    const live = selected(id, false);
    const study = live?.entry.reserveStudy;
    if (!live || !study?.terms) return;
    if (choice === 'legend' || choice === 'assumptions') {
      if (typeof enabled === 'boolean') options.change(() => {
        study.presentation = {legend: true, assumptions: true, ...study.presentation, [choice]: enabled};
      }, 'Lease presentation updated');
    } else if (choice === 'alternatives' || choice === 'method') reserveParagraphs(live, study, choice);
  }

  function figure({id, command}: SampleFigureLayerEdit) {
    const live = selected(id);
    if (!live) return;
    const {report, entry, owner, pageIndex, inDefinition} = live;
    if (command.type === 'open-dispatch' || command.type === 'detach-dispatch') {
      const link = dispatchLink(report, entry);
      if (!link) return;
      if (command.type === 'detach-dispatch') options.change(link.detach, 'Dispatch data detached');
      else if (link.source) options.reveal(link.source.index, link.source.entry);
      return;
    }
    if (!hasFigure(entry)) return;
    if (command.type === 'copy-page') {
      if (inDefinition || report.pages.length >= maxReportPages) return;
      const {page, tableId, table, frame} = copyFigureToDataPage(owner, entry);
      if (!validGraphicGraph([...report.pages, page], report.masters, report.graphics)) {
        options.feedback('Copying the figure data would exceed the report drawing limit.');
        return;
      }
      options.change(() => {
        report.tables[tableId] = table;
        report.pages.splice(pageIndex + 1, 0, page);
        options.selectPage(pageIndex + 1);
        options.select(frame);
      }, 'Figure values copied');
      return;
    }
    const plan = planFigureEdit(report, entry, options.layerHeight(entry), command);
    if (!plan) return;
    if (plan.error !== undefined) options.feedback(plan.error);
    else options.change(plan.apply, plan.message);
  }

  return {panels, addResults, results, specimen, lease, presentation, figure};
}

export type LeasePresentationState = NonNullable<ReturnType<ReturnType<typeof sampleReportEditor>['panels']>['presentation']>;
