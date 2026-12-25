import {readSpecimenTable, specimenBays, specimenRows, validLeafSpecimen} from './leaf-specimen.js';
import {leafResultsSources} from './report-data.js';
import type {LeafSpecimen, SpecimenBinding} from './sample-report-model.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import type {Table} from './table-model.js';

export const specimenColumnFields = [
  {key: 'labelColumn', label: 'Specimen label column'},
  {key: 'lengthColumn', label: 'Length column'},
  {key: 'scorchColumn', label: 'Scorch column'}
] as const;
type SpecimenColumn = typeof specimenColumnFields[number]['key'];
export type SpecimenMeasurement = 'lengthCm' | 'scorches';
type SpecimenEdit =
  | {type: 'measure'; key: SpecimenMeasurement; value: number}
  | {type: 'shape'; value: number}
  | {type: 'caption' | 'color' | 'source' | 'row'; value: string}
  | {type: 'column'; key: SpecimenColumn; value: string}
  | {type: 'link-counts'; enabled: boolean};
export type SpecimenCommand = SpecimenEdit
  | {type: 'open-source'} | {type: 'open-results'} | {type: 'detach-text'};

type Choice = {key: string; label: string};
function withUnavailable(choices: Choice[], key: string) {
  return choices.some(choice => choice.key === key) ? choices : [{key, label: 'Unavailable'}, ...choices];
}

function uniqueRows(table: Table, column: string) {
  const rows = specimenRows(table, column);
  return rows.filter((label, index) => label && rows.indexOf(label) === index && rows.lastIndexOf(label) === index);
}

export function specimenResultSource(pages: ScenePage[], id?: string) {
  return id ? [...leafResultsSources({pages})].find(source => source.id === id) : undefined;
}

export function specimenTextLink(entry: SceneLayer) {
  const block = entry.textBlock;
  if (!block?.binding || block.dispatchSource || block.reserveSource) return null;
  const specimen = !!block.specimenSource;
  return {specimen, detach() { delete block.specimenSource; block.binding = null; }};
}

export function specimenInspectorState(entry: SceneLayer, pages: ScenePage[], tables: Record<string, Table>) {
  const specimen = entry.leafSpecimen;
  const link = specimenTextLink(entry);
  if (!specimen && !link) return null;
  const binding = specimen?.tableBinding;
  const table = binding && tables[binding.tableId];
  const source = specimenResultSource(pages, specimen?.resultsSource);
  const linked = !!specimen?.resultsSource && specimen.scorchLinked !== false;
  const options = (table?.columns ?? []).map(({id, label}, index) => ({key: id, label: label || 'Column ' + (index + 1)}));
  return {id: entry.id, specimen, linked, canOpenResults: !!source, textLink: link && {specimen: link.specimen},
    color: specimen?.color ?? specimenBays[specimen?.bay ?? 0].color,
    sources: withUnavailable([{key: '', label: 'Manual measurements'}, ...Object.entries(tables).flatMap(([key, table]) =>
      table.columns.length >= 3 || key === binding?.tableId ? [{key, label: table.name}] : [])], binding?.tableId ?? ''),
    data: binding ? {
      fields: specimenColumnFields.map(field => ({...field, selected: binding[field.key], options: withUnavailable(options, binding[field.key])})),
      rows: withUnavailable((table ? uniqueRows(table, binding.labelColumn) : []).map(label => ({key: label, label})), binding.rowLabel),
      selectedRow: binding.rowLabel, canOpen: !!table, issue: readSpecimenTable(binding, table).issue
    } : null};
}

export type SpecimenInspectorState = NonNullable<ReturnType<typeof specimenInspectorState>>;
type Plan = {specimen: LeafSpecimen; message: string} | {error: string} | undefined;

function specimenBinding(tableId: string, table: Table): SpecimenBinding {
  const [labelColumn, lengthColumn, scorchColumn] = table.columns.map(column => column.id);
  return {tableId, labelColumn, lengthColumn, scorchColumn, rowLabel: uniqueRows(table, labelColumn)[0] ?? ''};
}

export function planSpecimenEdit(specimen: LeafSpecimen, edit: SpecimenEdit, pages: ScenePage[], tables: Record<string, Table>): Plan {
  const next = {...specimen};
  const result = (message = 'Specimen updated') => ({specimen: next, message});
  const binding = specimen.tableBinding;
  switch (edit.type) {
    case 'measure':
      if (binding || (edit.key === 'scorches' && specimen.resultsSource && specimen.scorchLinked !== false)) return;
      next[edit.key] = edit.value;
      return validLeafSpecimen(next) ? result() : {error: edit.key === 'lengthCm'
        ? 'Use 0.5–25 cm to one decimal place.' : 'Use 0–100 scorches per hundred to one decimal place.'};
    case 'shape':
    case 'caption':
    case 'color':
      if (!specimen.origin) return;
      if (edit.type === 'shape') next.bay = edit.value;
      else if (edit.type === 'caption') next.label = edit.value.trim().normalize('NFC');
      else next.color = edit.value;
      return validLeafSpecimen(next) ? result() : undefined;
    case 'source': {
      if (!specimen.origin) return;
      if (edit.value) {
        const table = tables[edit.value];
        if (!table || table.columns.length < 3) return;
        next.tableBinding = specimenBinding(edit.value, table);
      } else {
        if (!specimen.label && binding?.rowLabel) next.label = binding.rowLabel.slice(0, 60);
        delete next.tableBinding;
      }
      return result('Specimen data source updated');
    }
    case 'column': {
      const table = binding && tables[binding.tableId];
      if (!binding || !table?.columns.some(column => column.id === edit.value)) return;
      const mapping = {...binding};
      const other = specimenColumnFields.find(field => field.key !== edit.key && mapping[field.key] === edit.value);
      if (other) mapping[other.key] = mapping[edit.key];
      mapping[edit.key] = edit.value;
      next.tableBinding = mapping;
      return result('Specimen column mapping updated');
    }
    case 'row': {
      const table = binding && tables[binding.tableId];
      if (!binding || !table || !uniqueRows(table, binding.labelColumn).includes(edit.value)) return;
      next.tableBinding = {...binding, rowLabel: edit.value};
      return result('Specimen row updated');
    }
    case 'link-counts':
      if (binding || !specimen.resultsSource || (edit.enabled && !specimenResultSource(pages, specimen.resultsSource))) return;
      next.scorchLinked = edit.enabled;
      return result(edit.enabled ? 'Scorch counts linked' : 'Scorch counts detached');
  }
}
