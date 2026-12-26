import {chartNumber} from './chart-data.js';
import {Drawing, figureCommands} from './figures.js';
import {drawingHeight, walkItems} from './graphics.js';
import {specimenBays} from './leaf-specimen.js';
import {validPageId} from './navigation.js';

import type {SampleFigure, SpecimenResultKey, SpecimenResults} from './sample-report-model.js';
import type {SceneLayer, ScenePage, TableReadingCell} from './scene-model.js';
import type {TemplateTable} from './template-data.js';

type ResultsTables = Readonly<Record<string, TemplateTable>>;
type ResultsRead = {issue: string; figure?: never} | {issue?: never; figure: SampleFigure};

const measures: readonly [SpecimenResultKey, string, string][] = [
  ['temperature', 'Midday canopy, °C', 'Median °C'],
  ['water', 'Water a day, liters', 'Water L/day'],
  ['harvest', 'Harvest, kg', 'Harvest kg'],
  ['efficiency', 'Water per kg, liters', 'Water L/kg'],
  ['scorch', 'Scorched, per 100', 'Scorches per 100']
];
export const resultsFields = [['bay', 'Bay labels', 'Bay'],
  ...measures] satisfies [SpecimenResultKey, string, string][];
const keys = resultsFields.map(([key]) => key);
const cache = new WeakMap<SceneLayer, string>();

export function specimenResultsBinding(tableId: string, table: TemplateTable): NonNullable<SpecimenResults['binding']> {
  const columns: Record<SpecimenResultKey, string> = {bay: '', temperature: '', water: '', harvest: '', efficiency: '', scorch: ''};
  for (const [key, , source] of resultsFields)
    columns[key] = table.columns.find(column => column.label.trim().toLowerCase() === source.toLowerCase())?.id ?? '';
  return {tableId, columns};
}

export function validSpecimenResults(config: unknown, tables: Readonly<Record<string, unknown>>): config is SpecimenResults {
  if (!config || typeof config !== 'object' || !('binding' in config)) return false;
  const {binding} = config;
  if (binding === null) return true;
  if (!binding || typeof binding !== 'object' || !('tableId' in binding) || !validPageId(binding.tableId)
    || !Object.hasOwn(tables, binding.tableId) || !('columns' in binding) || !binding.columns
    || typeof binding.columns !== 'object') return false;
  const columns = binding.columns as Readonly<Record<string, unknown>>;
  return keys.every(key => columns[key] === '' || validPageId(columns[key]));
}

export function readSpecimenResults(config: SpecimenResults, tables: ResultsTables): ResultsRead {
  const binding = config.binding;
  const table = binding && tables[binding.tableId];
  if (!binding || !table) return {issue: 'Choose a source table for the specimen results.'};
  const positions = Object.fromEntries(keys.map(key => [key, table.columns.findIndex(column => column.id === binding.columns[key])]));
  const indices = Object.values(positions);
  if (indices.some(index => index < 0) || new Set(indices).size !== indices.length)
    return {issue: 'Choose a different source column for each specimen result.'};
  const rows: string[][] = [];
  for (const {name} of specimenBays) {
    const matches = table.rows.filter(row => row[positions.bay].trim().normalize('NFC').toLowerCase() === name.toLowerCase());
    if (matches.length !== 1) return {issue: 'Use exactly one source row for each bay in the specimen plate.'};
    rows.push(matches[0]);
  }
  const data: number[][] = [];
  for (const [index, [key]] of measures.entries()) {
    const values = rows.map(row => chartNumber(row[positions[key]]));
    if (!values.every(value => value !== null) || values.some(value => !Number.isFinite(value)
      || value < (index === 0 ? -40 : 0) || value > (index === 0 ? 70 : index === 4 ? 100 : 9999)))
      return {issue: 'Enter numeric results within the plot ranges, including −40–70 °C and 0–100 scorches per hundred.'};
    data.push(values);
  }
  const figure: SampleFigure = {type: 'leaf-results', labels: measures.map(([, label]) => label),
    columns: specimenBays.map(({name}) => name), data};
  return {figure};
}

export function reflowSpecimenResults(scene: {pages: ScenePage[]; tables: ResultsTables}) {
  for (const owner of scene.pages) for (const entry of walkItems(owner.items)) {
    if (!entry.specimenResults) continue;
    const result = readSpecimenResults(entry.specimenResults, scene.tables);
    const height = drawingHeight(entry, owner);
    const tagged = entry.reading?.role === 'Table';
    const signature = JSON.stringify([height, result, tagged]);
    if (cache.get(entry) === signature) continue;
    delete entry.tableReading;
    if (result.issue !== undefined) {
      const drawing = new Drawing(height);
      drawing.text(result.issue, 36, 552, 11, '#1f3a2c', 0);
      entry.commands = drawing.result;
    } else {
      const tableReading: TableReadingCell[][] | undefined = tagged ? [[{commands: []}, ...specimenBays.map(({name}): TableReadingCell => ({scope: 'Column', label: name, commands: []}))]] : undefined;
      entry.commands = figureCommands(result.figure, height, tableReading);
      if (tableReading) entry.tableReading = tableReading;
    }
    cache.set(entry, signature);
  }
}

export function connectSpecimenHeaders<Report extends {pages: ScenePage[]}>(report: Report): Report {
  let changed = false;
  const pages = report.pages.map(page => {
    const used = new Set<string>();
    const headings = specimenBays.map((_, bay) => {
      const matches = page.items.filter(item => !item.hidden && item.leafSpecimen?.bay === bay && item.reading?.role !== 'Artifact');
      if (matches.length !== 1) return null;
      const item = matches[0];
      const command = item.commands.findLastIndex(command => command.op === 'text' && command.text);
      return command < 0 ? null : {sourceLayer: item.id, commands: [command]};
    });
    function connect(item: SceneLayer): SceneLayer {
      if (item.hidden) return item;
      if (item.reading) {
        if (!item.specimenResults || item.reading.role !== 'Table' || !item.tableReading?.length) return item;
        const [header, ...rows] = item.tableReading;
        const linked = header.map((cell, index) => {
          const heading = headings[index - 1];
          if (!heading || used.has(heading.sourceLayer)) return cell;
          used.add(heading.sourceLayer);
          return {...cell, ...heading, label: undefined};
        });
        return {...item, tableReading: [linked, ...rows]};
      }
      const children = item.children?.map(connect);
      return children?.some((child, index) => child !== item.children?.[index]) ? {...item, children} : item;
    }
    const items = page.items.map(connect);
    if (!items.some((item, index) => item !== page.items[index])) return page;
    changed = true;
    return {...page, items};
  });
  return changed ? {...report, pages} : report;
}
