import {leafSpecimenCommands, readSpecimenTable, specimenNarrative} from './leaf-specimen.js';
import {readReserveTable, reserveCommands, reserveNarrative, reserveResults} from './reserve-study.js';
import {drawingHeight, walkItems} from './graphics.js';
import {figureCommands, figureError} from './figures.js';
import {paintParagraph, measureRun} from './text-layout.js';

import type {LeafSpecimen, ReserveStudy, SampleFigure} from './sample-report-model.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import type {TemplateTable} from './template-data.js';

type SamplePages = {pages: ScenePage[]};
type SampleReport = SamplePages & {tables: Readonly<Record<string, TemplateTable>>};
type SourceId = 'dispatchId' | 'leafResultsId';
type FigureEntry = SceneLayer & {figure: SampleFigure};
type DispatchData = {data: number[][]; rows: {label: string; value: number}[]; total: number};
type ReserveResults = ReturnType<typeof reserveResults>;

const reserveCache = new WeakMap<SceneLayer, {signature: string; results: ReserveResults}>();
const specimenCache = new WeakMap<SceneLayer, string>();
const bayNames = ['Open bay','30% bay','50% bay'];
const fixed = (value: number) => Number(value.toFixed(1)).toString();
const degrees = (value: number) => value.toFixed(1) + '°C';
const roundEven = (value: number) => {
  const floor = Math.floor(value);
  return Math.abs(value - floor - .5) < 1e-8 ? floor + floor % 2 : Math.round(value);
};

export function dispatchSources(scene: SamplePages) { return figureSources(scene, 'dispatchId'); }
export function leafResultsSources(scene: SamplePages) { return figureSources(scene, 'leafResultsId'); }

function* figureSources(scene: SamplePages, sourceKey: SourceId) {
  for (const [index, owner] of scene.pages.entries()) {
    for (const root of owner.items)
      for (const entry of walkItems([root])) {
        const figure = entry.figure;
        const id = figure?.[sourceKey];
        if (figure && id) yield {index, root, entry, id, figure};
      }
  }
}

export function validDispatchFigure(figure: SampleFigure) {
  return figure.type === 'dispatch' && Array.isArray(figure.labels) && figure.labels.length === 14
    && figure.labels.every(label => typeof label === 'string' && /^\d{2}:(00|30)$/.test(label))
    && Array.isArray(figure.columns) && figure.columns.length === 4
    && figure.columns.every(label => typeof label === 'string')
    && Array.isArray(figure.data) && figure.data.length === figure.labels.length
    && figure.data.every(row => Array.isArray(row) && row.length === 4)
    && !figureError(figure, figure.data);
}

export function validLeafResultsFigure(figure: SampleFigure) {
  return figure.type === 'leaf-results' && Array.isArray(figure.labels) && figure.labels.length === 5
    && Array.isArray(figure.columns) && figure.columns.length === 3
    && Array.isArray(figure.data) && figure.data.length === 5
    && figure.data.every(row => Array.isArray(row) && row.length === 3 && row.every(Number.isFinite))
    && !figureError(figure, figure.data);
}

export function syncLeafSpecimens(scene: SampleReport) {
  const results = new Map([...leafResultsSources(scene)].map(({id, figure}) => [id, figure.data[4]]));
  const plates = new Map<string, Map<number, LeafSpecimen>>();
  for (const owner of scene.pages) {
    for (const entry of walkItems(owner.items)) {
      const specimen = entry.leafSpecimen;
      if (!specimen) continue;
      const marks = specimen.resultsSource ? results.get(specimen.resultsSource) : undefined;
      if (marks && specimen.scorchLinked !== false) specimen.scorches = marks[specimen.bay];
      if (specimen.tableBinding) {
        const measurements = readSpecimenTable(specimen.tableBinding, scene.tables[specimen.tableBinding.tableId]);
        if (!measurements.issue) Object.assign(specimen, measurements);
      }
      const height = drawingHeight(entry, owner);
      const signature = JSON.stringify([height, specimen.bay, specimen.lengthCm, specimen.scorches,
        specimen.origin, specimen.label, specimen.color, specimen.tableBinding?.rowLabel]);
      if (specimenCache.get(entry) !== signature) {
        entry.commands = leafSpecimenCommands(specimen, height);
        specimenCache.set(entry, signature);
      }
      if (!specimen.resultsSource) continue;
      const plate = plates.get(specimen.resultsSource) ?? new Map();
      if (!plate.has(specimen.bay)) plate.set(specimen.bay, specimen);
      plates.set(specimen.resultsSource, plate);
    }
  }

  for (const owner of scene.pages) {
    for (const entry of walkItems(owner.items)) {
      const block = entry.textBlock;
      const specimens = block?.specimenSource ? plates.get(block.specimenSource) : undefined;
      if (block && specimens) refreshNarrative(entry, owner, specimenNarrative(block.binding, specimens));
    }
  }
}

export function syncDispatchData(scene: SampleReport) {
  const series = new Map<string, DispatchData>();
  for (const {id, figure: {labels, data}} of dispatchSources(scene)) {
    const shortfalls = data.map(([schedule, , calm]) => (schedule - calm) / 2);
    const first = shortfalls.findIndex(value => value > 0);
    const last = shortfalls.findLastIndex(value => value > 0);
    const start = first === -1 ? 2 : Math.min(2, first);
    const end = Math.max(10, last) + 1;
    const rows = labels.slice(start, end).map((label, index) => ({label, value: shortfalls[start + index]}));
    series.set(id, {data, rows, total: shortfalls.reduce((sum, value) => sum + value, 0)});
  }

  const studies = new Map<string, {results: ReserveResults; terms: ReserveStudy['terms']}>();
  for (const owner of scene.pages) {
    for (const entry of walkItems(owner.items)) {
      const study = entry.reserveStudy;
      if (!study) continue;
      const dispatch = study.dispatchSource ? series.get(study.dispatchSource) : undefined;
      if (dispatch) {
        study.labels = dispatch.rows.map(row => row.label);
        study.shortfalls = dispatch.rows.map(row => row.value);
      }
      if (study.tableBinding) {
        const data = readReserveTable(study.tableBinding, scene.tables[study.tableBinding.tableId]);
        if (!data.issue) Object.assign(study, data);
      }
      const height = drawingHeight(entry, owner);
      const signature = JSON.stringify([height, study]);
      let cached = reserveCache.get(entry);
      if (cached?.signature !== signature) {
        const results = reserveResults(study);
        entry.commands = reserveCommands(study, results, height);
        cached = {signature, results};
        reserveCache.set(entry, cached);
      }
      if (study.id) studies.set(study.id, {results: cached.results, terms: study.terms});
    }
  }

  for (const owner of scene.pages) {
    for (const entry of walkItems(owner.items)) {
      const chart = entry.chart, block = entry.textBlock;
      const chartData = chart?.dispatchSource ? series.get(chart.dispatchSource) : undefined;
      if (chart && chartData) chart.rows = chartData.rows;
      const narrative = block?.dispatchSource ? series.get(block.dispatchSource) : undefined;
      if (block && narrative) refreshNarrative(entry, owner, dispatchNarrative(block.binding, narrative));
      const reserve = block?.reserveSource ? studies.get(block.reserveSource) : undefined;
      if (block && reserve) refreshNarrative(entry, owner, reserveNarrative(block.binding, reserve.results, reserve.terms));
      const summary = entry.dispatchTotalSource ? series.get(entry.dispatchTotalSource) : undefined;
      if (!summary) continue;
      const command = entry.commands.find(command => command.op === 'text');
      const text = summary.total + ' MWh';
      if (!command || command.text === text) continue;
      command.text = text;
      command.values[4] = measureRun(command.values[0], text, command.values[3]);
      entry.name = text;
    }
  }
}

export const dispatchParagraphs = ['dispatch-ramp', 'dispatch-windy', 'dispatch-quarter'];

function dispatchNarrative(binding: string | null | undefined, {data, total}: DispatchData) {
  if (binding === 'dispatch-ramp') {
    const [initialPlan, , initialOutput] = data[0];
    const [peakPlan, , peakOutput] = data[6];
    const change = peakPlan - initialPlan;
    const schedule = !change ? 'stays even' : (change > 0 ? 'climbs ' : 'falls ') + Math.abs(change) + ' MW';
    const output = initialOutput === peakOutput
      ? 'at 18:00 was the same ' + peakOutput + ' MW it had been at 15:00.'
      : 'changed from ' + initialOutput + ' MW at 15:00 to ' + peakOutput + ' MW at 18:00.';
    return 'Between 15:00 and 18:00 the delivery schedule ' + schedule
      + '. On the 28 calm evenings of the quarter, average output ' + output;
  }
  if (binding === 'dispatch-windy') {
    const margins = data.map(([schedule, , , windy]) => windy - schedule);
    const low = Math.min(...margins), high = Math.max(...margins);
    const quantity = (n: number) => Math.abs(n) + ' MW ' + (n >= 0 ? 'above' : 'below') + ' schedule';
    const comparison = low > 0 && low !== high ? 'ran ' + low + ' to ' + high + ' MW above schedule in every half hour.'
      : low === high ? 'was ' + (low ? quantity(low) : 'on schedule') + ' in every half hour.'
      : 'ranged from ' + quantity(low) + ' to ' + quantity(high) + '.';
    return 'On the other 64 evenings the wind rose as the sun set. Output ' + comparison;
  }
  if (binding === 'dispatch-quarter') {
    const loss = total * 28 / 1000;
    return 'Output reached 268 GWh, 12 GWh over plan. The calm evenings lost '
      + loss.toFixed(2) + ' GWh between them, only ' + (loss / 268 * 100).toFixed(1) + '% of that total.';
  }
  return null;
}

function refreshNarrative(entry: SceneLayer, owner: ScenePage, next: string | null) {
  const block = entry.textBlock;
  if (!block || !next || next === block.text) return;
  block.text = next;
  entry.name = next;
  paintParagraph(entry, drawingHeight(entry, owner));
}

export function derivedFigureRow(figure: SampleFigure, index: number) {
  return figure.type === 'leaf-results' && (index === 3 || (index === 0 && figure.linked));
}

export function syncLeafData(scene: SamplePages, edited: FigureEntry, previous: number[][]) {
  const trial = edited.figure.leafTrialId ?? null;
  const isResults = edited.figure.type === 'leaf-results';
  const isCanopy = edited.figure.type === 'canopy';
  if (!isResults && !isCanopy) return false;
  const objects = scene.pages.flatMap(owner => [...walkItems(owner.items)].map(entry => ({entry, owner})));
  const linkedFigure = (type: SampleFigure['type']) => objects.find(({entry: {figure}}) =>
    figure?.type === type && figure.linked && (figure.leafTrialId ?? null) === trial);
  const own = objects.find(({entry}) => entry === edited);
  const results = edited.figure.linked ? linkedFigure('leaf-results') : isResults ? own : undefined;
  const canopy = edited.figure.linked ? linkedFigure('canopy')?.entry.figure : undefined;
  const figure = results?.entry.figure;
  const data = figure?.data;
  const oldData = isResults ? previous : data?.slice();
  if (data && results && figure) {
    if (canopy) {
      data[0] = bayNames.map((_,column) => {
        const values = canopy.data.map(row => row[column]).sort((a,b) => a-b);
        return roundEven((values[5] + values[6]) * 5) / 10;
      });
    }
    data[3] = data[1].map((daily,index) => roundEven(daily * 42 / data[2][index]));
    const {entry, owner} = results;
    entry.commands = figureCommands(figure, drawingHeight(entry, owner));
  }
  if (!edited.figure.linked) return Boolean(data);
  const hot = canopy?.data[7];
  const oldHot = isCanopy ? previous[7] : hot;
  for (const {entry, owner} of objects) {
    const block = entry.textBlock;
    if (!block?.binding || (block.leafTrialId ?? null) !== trial) continue;
    const next = narrative(block.binding, data, hot);
    if (next !== narrative(block.binding, oldData, oldHot)) refreshNarrative(entry, owner, next);
  }
  return Boolean(data || hot);
}

function narrative(binding: string, data?: number[][], hot?: number[]) {
  if (binding === 'leaf-heat' && hot && data)
    return 'On 30 July the open bay measured ' + degrees(hot[0]) + ' and the 30% bay ' + degrees(hot[1]) +
      '. Their ' + degrees(Math.abs(hot[0]-hot[1])) + ' gap compares with ' + degrees(Math.abs(data[0][0]-data[0][1])) +
      ' between the medians for the whole trial.';
  if (!data) return null;
  const crop = data[2], efficiency = data[3];
  const minimum = Math.min(...efficiency);
  const strongest = crop[1] >= Math.max(...crop) && efficiency[1] <= minimum;
  if (binding === 'leaf-results') {
    const winner = bayNames[efficiency.indexOf(minimum)];
    return 'The 30% bay yielded ' + fixed(crop[1]) + ' kg, compared with ' + fixed(crop[2]) +
      ' kg in the 50% bay. Lowest water use was ' + minimum + ' liters per kilogram in the ' + winner.toLowerCase() + '.';
  }
  if (binding === 'leaf-title') return strongest ? 'Back the 30% cloth' : 'Retest the treatments';
  if (binding === 'leaf-recommendation')
    return (strongest ? 'The 30% bay led on crop yield and water used per kilogram.' :
      'Compare another planting before choosing cloth for the whole house.') +
      ' Next summer, rotate the treatments so every bay tries all three.';
  return null;
}

export function detachFigureBinding(entry: SceneLayer) {
  if (entry.textBlock) {
    entry.textBlock.binding = null;
    delete entry.textBlock.dispatchSource;
    delete entry.textBlock.reserveSource;
    delete entry.textBlock.specimenSource;
    delete entry.textBlock.leafTrialId;
  }
  if (entry.figure) {
    entry.figure.linked = false;
    delete entry.figure.dispatchId;
    delete entry.figure.leafResultsId;
    delete entry.figure.leafTrialId;
  }
  delete entry.dispatchTotalSource;
  if (entry.chart) delete entry.chart.dispatchSource;
  if (entry.reserveStudy) {
    delete entry.reserveStudy.id;
    delete entry.reserveStudy.dispatchSource;
  }
  if (entry.leafSpecimen) {
    delete entry.leafSpecimen.resultsSource;
    entry.leafSpecimen.scorchLinked = false;
  }
  for (const child of entry.children || []) detachFigureBinding(child);
  return entry;
}
