import {figureCommands, figureError} from './figures.js';
import {emptyPage} from './page-authoring.js';
import {safeArea} from './page-layout.js';
import {derivedFigureRow, dispatchSources, syncLeafData} from './report-data.js';
import type {SampleFigure} from './sample-report-model.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {newItem} from './scene.js';
import {newTable} from './tables.js';
import {maxReportPages} from './template-pagination.js';

type FigureLayer = SceneLayer & {figure: SampleFigure};
type SampleReport = {pages: ScenePage[]};
type FigureEdit = {type: 'cell'; row: number; column: number; value: number} | {type: 'paste'; value: string};
export type SampleFigureCommand = FigureEdit
  | {type: 'copy-page'} | {type: 'open-dispatch'} | {type: 'detach-dispatch'};

const firstColumn = (figure: SampleFigure) => figure.type === 'leaf-results' ? 'Measure' : 'Time';

export function sampleFigureInspector(report: SampleReport, entry: SceneLayer, inDefinition: boolean) {
  const figure = entry.figure;
  const link = dispatchLink(report, entry);
  const grid = figure ? {
    columns: figure.columns, firstColumn: firstColumn(figure), step: figure.type === 'dispatch' ? 1 : .1,
    rows: figure.data.map((values, row) => ({
      label: figure.labels[row], values, derived: !!derivedFigureRow(figure, row),
      explanation: row === 0 ? 'Median from the canopy temperature chart' : 'Calculated from daily water and harvest'
    })),
    text: figure.data.map((values, index) => [figure.labels[index], ...values].join(', ')).join('\n'),
    note: figure.dispatchId ? 'The cover chart, dispatch total, and supporting text use these values.'
      : figure.linked ? 'Calculated values and linked paragraphs follow these edits.'
      : 'Changes update this figure. The surrounding narrative is editable separately.',
    canCopy: !inDefinition && report.pages.length < maxReportPages
  } : null;
  return link || grid ? {id: entry.id, grid, link: link && {title: link.title, available: !!link.source}} : null;
}

export type SampleFigureInspectorState = NonNullable<ReturnType<typeof sampleFigureInspector>>;

export function dispatchLink(report: SampleReport, entry: SceneLayer) {
  const block = entry.textBlock, chart = entry.chart, study = entry.reserveStudy;
  const target = block?.binding && block.dispatchSource
    ? {id: block.dispatchSource, title: 'Linked data', detach() { delete block.dispatchSource; block.binding = null; }}
    : chart?.dispatchSource
      ? {id: chart.dispatchSource, title: 'Chart data', detach() { delete chart.dispatchSource; }}
      : study?.dispatchSource
        ? {id: study.dispatchSource, title: 'Shortfall data', detach() { delete study.dispatchSource; }}
        : entry.dispatchTotalSource
          ? {id: entry.dispatchTotalSource, title: 'Report total', detach() { delete entry.dispatchTotalSource; }}
          : null;
  if (!target) return null;
  const source = [...dispatchSources(report)].find(candidate => candidate.id === target.id);
  return {...target, source};
}

function parseRows(figure: SampleFigure, value: string) {
  const lines = value.trim().split('\n');
  if (lines.length !== figure.labels.length) return null;
  const parsed = [];
  for (const [index, line] of lines.entries()) {
    const separator = line.includes('\t') ? '\t' : ',';
    const parts = line.split(separator).map(cell => cell.trim());
    const offset = parts.length - figure.columns.length;
    if (offset < 1 || (separator === '\t' && offset !== 1)) return null;
    const label = parts.slice(0, offset).join(', ');
    const values = parts.slice(offset);
    if (label !== figure.labels[index] || values.some(cell => !cell || !Number.isFinite(Number(cell)))) return null;
    parsed.push(derivedFigureRow(figure, index) ? figure.data[index].slice() : values.map(Number));
  }
  return parsed;
}

export function planFigureEdit(report: SampleReport, entry: FigureLayer, height: number, edit: FigureEdit) {
  const {figure} = entry;
  let data: number[][];
  if (edit.type === 'cell') {
    const {row, column, value} = edit;
    if (!Number.isInteger(row) || !Number.isInteger(column) || row < 0 || row >= figure.data.length
        || column < 0 || column >= figure.columns.length || derivedFigureRow(figure, row) || !Number.isFinite(value)
        || figure.data[row][column] === value) return;
    data = figure.data.map(values => values.slice());
    data[row][column] = value;
  } else {
    const rows = parseRows(figure, edit.value);
    if (!rows) return {error: 'Keep the date or time labels and enter a number for each series.'};
    data = rows;
  }
  const error = figureError(figure, data);
  if (error) return {error};
  const previous = figure.data;
  const commands = figureCommands({...figure, data}, height);
  return {message: figure.dispatchId ? 'Dispatch figure and linked shortfall totals updated.'
    : figure.linked ? 'Figure and linked trial data updated.' : 'Report figure updated.',
    apply() {
      figure.data = data;
      entry.commands = commands;
      syncLeafData(report, entry, previous);
    }};
}

export function copyFigureToDataPage(owner: ScenePage, {name, figure}: FigureLayer) {
  const page = emptyPage(owner, 'Figure data');
  const table = newTable(name + ' data', figure.columns.length + 1, figure.labels.length);
  [firstColumn(figure), ...figure.columns].forEach((label, index) => {table.columns[index].label = label;});
  table.rows = figure.labels.map((label, index) => [label, ...figure.data[index].map(String)]);
  const tableId = crypto.randomUUID();
  const frame = {...newItem('table', table.name, []), tableFrame: {...safeArea(page), tableId, order: 0, first: 0, end: 0, overflow: 0}};
  page.items.push(frame);
  return {page, tableId, table, frame};
}
