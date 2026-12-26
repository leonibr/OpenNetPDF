import {Drawing, type FigurePoint} from './figures.js';
import {chartNumber} from './chart-data.js';
import {fitTextLabel} from './text-layout.js';
import {validPageId} from './navigation.js';
import {validText} from './report-text.js';

import type {LeafSpecimen, SpecimenBinding} from './sample-report-model.js';
import type {TemplateTable} from './template-data.js';

const pointsPerCm = 72 / 2.54;
const forest = '#1f3a2c', cream = '#f7f1e2', scorch = '#9a4a1c';
export const specimenBays = [
  {name: 'Open bay', center: 205, color: '#a9a548', bend: 5, treatment: 'without shade'},
  {name: '30% shade', center: 353, color: '#4f8138', bend: -6, treatment: 'under light shade'},
  {name: '50% shade', center: 501, color: '#2f5e48', bend: 6, treatment: 'under heavier shade'}
];

const tenth = (value: unknown): value is number => typeof value === 'number' && Number.isFinite(value) && Math.abs(value * 10 - Math.round(value * 10)) < .000001;

export function validLeafSpecimen(value: unknown) {
  if (!value || typeof value !== 'object') return false;
  const specimen = value as Readonly<Record<string, unknown>>;
  return typeof specimen.bay === 'number' && Number.isInteger(specimen.bay) && specimen.bay >= 0 && specimen.bay < specimenBays.length
    && tenth(specimen.lengthCm) && specimen.lengthCm >= .5 && specimen.lengthCm <= 25
    && tenth(specimen.scorches) && specimen.scorches >= 0 && specimen.scorches <= 100
    && (specimen.origin == null || (typeof specimen.origin === 'object'
      && 'x' in specimen.origin && 'y' in specimen.origin
      && [specimen.origin.x, specimen.origin.y].every(value =>
        typeof value === 'number' && Number.isFinite(value) && Math.abs(value) <= 10000)))
    && (specimen.label == null || (typeof specimen.label === 'string' && validText(specimen.label, 60)))
    && (specimen.color == null || (typeof specimen.color === 'string' && /^#[0-9a-f]{6}$/i.test(specimen.color)));
}

export function validSpecimenBinding(binding: unknown, tables: Readonly<Record<string, unknown>>): binding is SpecimenBinding {
  if (!binding || typeof binding !== 'object') return false;
  const {tableId, labelColumn, lengthColumn, scorchColumn, rowLabel} = binding as Readonly<Record<string, unknown>>;
  return validPageId(tableId) && Object.hasOwn(tables, tableId)
    && [labelColumn, lengthColumn, scorchColumn].every(validPageId)
    && new Set([labelColumn, lengthColumn, scorchColumn]).size === 3
    && typeof rowLabel === 'string' && rowLabel.length <= 300;
}

export function specimenRows(table: TemplateTable, columnId: string) {
  const column = table.columns.findIndex(item => item.id === columnId);
  return column < 0 ? [] : table.rows.map(row => row[column].trim());
}

export function readSpecimenTable(binding: SpecimenBinding, table?: TemplateTable):
  {issue: string; lengthCm?: never; scorches?: never} | {issue?: never; lengthCm: number; scorches: number} {
  if (!table) return {issue: 'The specimen source table is unavailable.'};
  const lengthColumn = table.columns.findIndex(column => column.id === binding.lengthColumn);
  const scorchColumn = table.columns.findIndex(column => column.id === binding.scorchColumn);
  const rows = specimenRows(table, binding.labelColumn);
  if (lengthColumn < 0 || scorchColumn < 0 || !table.columns.some(column => column.id === binding.labelColumn))
    return {issue: 'Choose available specimen label, length, and scorch columns.'};
  const index = rows.indexOf(binding.rowLabel);
  if (!binding.rowLabel || index < 0 || index !== rows.lastIndexOf(binding.rowLabel))
    return {issue: 'Choose a specimen with a unique label in the source table.'};
  const lengthCm = chartNumber(table.rows[index][lengthColumn]);
  const scorches = chartNumber(table.rows[index][scorchColumn]);
  if (!tenth(lengthCm) || lengthCm < .5 || lengthCm > 25 || !tenth(scorches) || scorches < 0 || scorches > 100)
    return {issue: 'Use lengths of 0.5–25 cm and 0–100 scorches per hundred, to one decimal place.'};
  return {lengthCm, scorches};
}

export const specimenParagraphs = ['specimen-winner', 'specimen-scale'];

export function specimenNarrative(binding: string | null | undefined, specimens: ReadonlyMap<number, LeafSpecimen>) {
  if (binding === 'specimen-scale') {
    const intro = 'The average leaf from each bay on 16 August, life size when printed at 100%. ';
    const hasPartial = [...specimens.values()].some(specimen => !Number.isInteger(specimen.scorches));
    return intro + (hasPartial ? 'Each full spot marks one scorched leaf per 100. Partial spots show fractional rates.'
      : 'Each spot marks one scorched leaf in every hundred.');
  }
  if (binding !== 'specimen-winner' || specimens.size !== specimenBays.length) return null;
  const largest = Math.max(...[...specimens.values()].map(specimen => specimen.lengthCm));
  const winners = [...specimens.values()].filter(specimen => specimen.lengthCm === largest);
  return winners.length === 1 ? specimenBays[winners[0].bay].treatment : 'in more than one bay';
}

export function leafSpecimenCommands(specimen: LeafSpecimen, height: number) {
  const bay = specimenBays[specimen.bay];
  const name = specimen.label || specimen.tableBinding?.rowLabel.slice(0, 60) || bay.name;
  const color = specimen.color ?? bay.color;
  const center = specimen.origin?.x ?? bay.center;
  const soil = specimen.origin?.y ?? 488;
  const {bend} = bay;
  const tall = specimen.lengthCm * pointsPerCm;
  const width = tall * .46;
  const d = new Drawing(height);

  function at(position: number, side: number): FigurePoint {
    const half = position <= 0 || position >= 1 ? 0
      : width / 2 * Math.pow(Math.sin(Math.PI * Math.pow(position, .7)), .9);
    const across = side * half + bend * Math.sin(Math.PI * position);
    return [center + across, soil - position * tall];
  }

  function outline(side: number) {
    const edge = Array.from({length: 91}, (_, i) => at(i / 90, side));
    for (let i = 89; i > 0; i--) edge.push(at(i / 90, 1));
    return edge;
  }

  ribbon(d, [[center, soil - 3], [center - 1, soil + 9], [center - 4, soil + 20]], 3.6, 2.4, color);
  d.polygon(outline(-1), color);
  d.polygon(outline(0), forest, .16);
  const weight = 1.7, pairs = 8;
  for (let pair = 0; pair < pairs; pair++) {
    const root = .05 + .8 * pair / pairs;
    for (const side of [-1, 1]) {
      const vein = Array.from({length: 15}, (_, i) => {
        const reach = i / 14;
        return at(root + .15 * Math.pow(reach, 1.4), side * .9 * reach);
      });
      ribbon(d, vein, weight * .62, weight * .2, cream);
    }
  }
  ribbon(d, Array.from({length: 41}, (_, i) => at(i / 41, 0)), weight * 1.5, weight * .3, cream);

  for (let spot = 1; spot <= Math.ceil(specimen.scorches); spot++) {
    const [x, y] = at(.1 + .78 * (spot * .754878 % 1), -.8 + 1.6 * (spot * .569840 % 1));
    const fraction = Math.min(1, specimen.scorches - spot + 1);
    dot(d, x, y, 3.9, fraction, cream);
    dot(d, x, y, 2.9, fraction, scorch);
  }

  d.text(specimen.lengthCm.toFixed(1) + ' cm', center, soil - tall - 8, 12, forest, 3, 'center');
  if (specimen.origin) {
    const {font, content} = fitTextLabel(name, 2, 19, 142);
    d.text(content, center, soil + 39, 19, forest, font, 'center');
  } else d.text(name, center, 527, 19, forest, 2, 'center');
  return d.result;
}

function ribbon(drawing: Drawing, points: readonly FigurePoint[], startWeight: number, endWeight: number, color: string) {
  const near: FigurePoint[] = [], far: FigurePoint[] = [];
  points.forEach(([x, y], index) => {
    const [beforeX, beforeY] = points[Math.max(0, index - 1)];
    const [afterX, afterY] = points[Math.min(points.length - 1, index + 1)];
    const dx = afterX - beforeX, dy = afterY - beforeY;
    const length = Math.max(.0001, Math.sqrt(dx * dx + dy * dy));
    const half = (startWeight + (endWeight - startWeight) * index / (points.length - 1)) / 2;
    near.push([x - dy / length * half, y + dx / length * half]);
    far.push([x + dy / length * half, y - dx / length * half]);
  });
  drawing.polygon([...near, ...far.reverse()], color);
}

function dot(drawing: Drawing, x: number, y: number, radius: number, fraction: number, color: string) {
  const segments = 20;
  const full = fraction === 1;
  const polygon = Array.from({length: full ? segments : segments + 1}, (_, i): FigurePoint => {
    const angle = Math.PI * i * fraction / 10;
    return [x + radius * Math.cos(angle), y + radius * Math.sin(angle)];
  });
  if (!full) polygon.push([x, y]);
  drawing.polygon(polygon, color);
}
