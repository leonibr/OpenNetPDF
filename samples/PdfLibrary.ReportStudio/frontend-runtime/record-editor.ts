import {conditionResult, validVisibilityRule, visibilitySources} from './layer-visibility.js';
import type {recordPreviews} from './page-preview.js';
import {samplePhotos} from './photo-assets.js';
import type {EditableProject} from './project-state.js';
import {recordPhotoSource} from './record-photos.js';
import {pageRecords, pageRepeatMappingIssue, pageRepeatSources, repeatPageIssue, repeatRecordFieldIssue, validPageRepeat} from './repeat-pages.js';
import type {RepeatPage, SceneLayer, ScenePage, VisibilityRule} from './scene-model.js';
import {reflowText} from './text-layout.js';

type Location = {
  report: EditableProject;
  owner: ScenePage;
  selection: SceneLayer[];
  inDefinition: boolean;
  inGroup: boolean;
  cropping: boolean;
  guiding: boolean;
  dragging: boolean;
  guideDragging: boolean;
};
type Options = {
  current: () => Location | null;
  choices: ReturnType<typeof recordPreviews>;
  change: (apply: () => void, message: string) => void;
  feedback: (message: string) => void;
  clearTextMatch: () => void;
  refreshTextSearch: () => void;
  render: () => void;
};
type RecordChoice = ReturnType<typeof pageRecords>[number];
type Scope = 'page' | 'layer';
type VisibilitySource = Pick<VisibilityRule, 'tableId' | 'columnId' | 'record'> & {label: string};
export type RecordPreviewEdit = {id: string; row: number};
export type RecordPhotoEdit = {id: string; column: string};
export type PageRepeatEdit = {id: string; repeat: RepeatPage | null};
export type VisibilityEdit = {id: string; scope: Scope; rule: VisibilityRule | null};

function repeatSource(report: EditableProject, owner: ScenePage) {
  return pageRepeatSources(report).find(source => source.id === owner.repeatFor?.tableId);
}

function photoColumns(report: EditableProject, owner: ScenePage, entry: SceneLayer | null) {
  if (!entry?.crop || entry.kind !== 'image' || entry.locked || !owner.repeatFor) return [];
  return repeatSource(report, owner)?.columns ?? [];
}

function recordVisibilitySources(report: EditableProject, owner: ScenePage): VisibilitySource[] {
  const dataset = owner.repeatFor && repeatSource(report, owner);
  if (!dataset) return [];
  return dataset.columns.map(({id, label}) => ({
    tableId: dataset.id, columnId: id, label: 'Current record · ' + label, record: true
  }));
}

export function recordEditor(options: Options) {
  function previewed(owner: ScenePage, records?: readonly RecordChoice[]) {
    const report = options.current()?.report;
    return report && options.choices.selected(report, owner, records);
  }

  function setPreview(owner: ScenePage, record: RecordChoice) {
    const report = options.current()?.report;
    if (!report) return;
    options.choices.select(report, owner, record);
    reflowText(report, page => options.choices.row(report, page));
    options.refreshTextSearch();
  }

  function previewState(owner: ScenePage | null) {
    const report = options.current()?.report;
    if (!report || !owner?.id || !owner.repeatFor) return null;
    const records = pageRecords(report, owner);
    return {id: owner.id, row: options.choices.selected(report, owner, records)?.row ?? 0, filtered: Boolean(owner.repeatFor.view?.filter), records};
  }

  function selectPreview({id, row}: RecordPreviewEdit) {
    const location = options.current();
    if (!location || location.inDefinition || location.owner.id !== id
      || location.dragging || location.guideDragging || location.cropping) return;
    const {report, owner} = location;
    const record = pageRecords(report, owner).find(record => record.row === row);
    if (!record) return;
    options.clearTextMatch();
    setPreview(owner, record);
    options.render();
  }

  function photoState(entry: SceneLayer | null) {
    const location = options.current();
    if (!location || !entry || entry.locked) return null;
    const {report, owner} = location;
    const columns = photoColumns(report, owner, entry), binding = entry.recordPhoto;
    if (!columns.length && !binding) return null;
    const {key, issue} = binding ? recordPhotoSource(report, owner, entry, options.choices.row(report, owner)) : {};
    return {id: entry.id, columns, column: binding?.columnId ?? '', image: key && (report.imageNames[key] ?? samplePhotos[key] ?? key), issue};
  }

  function editPhoto({id, column}: RecordPhotoEdit) {
    const location = options.current();
    if (!location || location.cropping || location.selection.length !== 1) return;
    const {report, owner, selection: [entry]} = location;
    if (entry.id !== id || entry.locked) return;
    const tableId = owner.repeatFor?.tableId;
    if (column && (!tableId || !photoColumns(report, owner, entry).some(field => field.id === column))) return;
    options.change(() => {
      if (column && tableId) entry.recordPhoto = {tableId, columnId: column};
      else delete entry.recordPhoto;
    }, column ? 'Record photo bound' : 'Record photo binding removed');
  }

  function repeatState(owner: ScenePage | null) {
    const report = options.current()?.report;
    if (!report || !owner?.id) return null;
    const sources = pageRepeatSources(report), repeat = owner.repeatFor;
    if (!sources.length && !repeat) return null;
    return {id: owner.id, sources, repeat, issue: repeatPageIssue(owner.items),
      mappingIssue: repeat ? pageRepeatMappingIssue(repeat, sources.find(source => source.id === repeat.tableId)) : '',
      included: repeat?.view?.filter ? pageRecords(report, owner).length : undefined};
  }

  function editRepeat({id, repeat}: PageRepeatEdit) {
    const location = options.current();
    if (!location || location.inDefinition || location.inGroup || location.selection.length || location.owner.id !== id) return;
    const {report, owner} = location;
    if (repeat !== null) {
      if (!validPageRepeat(repeat)) {options.feedback('Enter a valid page filter and sort order.'); return;}
      const source = pageRepeatSources(report).find(source => source.id === repeat.tableId);
      const issue = repeatPageIssue(owner.items) || pageRepeatMappingIssue(repeat, source);
      if (issue) {options.feedback(issue); return;}
    }
    const issue = repeatRecordFieldIssue(owner.items, repeat?.tableId);
    if (issue) {options.feedback(issue); return;}
    options.change(() => {
      if (owner.repeatFor?.tableId !== repeat?.tableId || owner.repeatFor?.keyColumn !== repeat?.keyColumn)
        options.choices.delete(id);
      if (repeat) owner.repeatFor = repeat;
      else delete owner.repeatFor;
    }, repeat ? 'Page repeat updated' : 'Page repeat removed');
  }

  function visibilityState(target: SceneLayer | ScenePage | null, scope: Scope) {
    const location = options.current();
    if (!location || !target?.id || ('kind' in target && (target.locked || target.kind === 'paper'))) return null;
    const {report, owner, inDefinition} = location;
    const sources: VisibilitySource[] = visibilitySources(report.tables);
    if (scope === 'layer' && !inDefinition) sources.push(...recordVisibilitySources(report, owner));
    const rule = target.visibilityRule;
    return sources.length || rule ? {id: target.id, scope, sources, rule, result: conditionResult(rule, report.tables)} : null;
  }

  function editVisibility({id, rule, scope}: VisibilityEdit) {
    const location = options.current();
    if (!location || location.cropping || location.guiding) return;
    const {report, owner, selection, inDefinition, inGroup} = location;
    const pageTarget = scope === 'page' && !selection.length && !inDefinition && !inGroup;
    const target = pageTarget ? owner : scope === 'layer' && selection.length === 1 ? selection[0] : null;
    if (!target || target.id !== id || ('kind' in target && (target.locked || target.kind === 'paper'))) return;
    if (rule !== null) {
      if (!validVisibilityRule(rule)) return;
      if (rule.record) {
        if (scope !== 'layer' || inDefinition || !recordVisibilitySources(report, owner).some(source =>
          source.tableId === rule.tableId && source.columnId === rule.columnId)) return;
      } else if (conditionResult(rule, report.tables) === 'missing') return;
    }
    options.change(() => {
      if (rule) target.visibilityRule = rule;
      else delete target.visibilityRule;
    }, (pageTarget ? 'Page' : 'Layer') + ' visibility rule ' + (rule ? 'updated' : 'removed'));
  }

  return {previewState, previewed, setPreview, selectPreview, photoState, editPhoto, repeatState, editRepeat, visibilityState, editVisibility};
}

export type RecordEditor = ReturnType<typeof recordEditor>;
