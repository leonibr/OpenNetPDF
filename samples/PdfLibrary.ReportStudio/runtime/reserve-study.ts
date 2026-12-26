import {Drawing} from './figures.js';
import {readBoundChartDataset, validChartBinding} from './chart-data.js';
import {measureRun} from './text-layout.js';

import type {ReserveBinding, ReserveStudy, ReserveTerms} from './sample-report-model.js';
import type {TemplateTable} from './template-data.js';

const night = '#0e1a2c', slate = '#4a586b', green = '#2a9d8f', orange = '#ff7a45';
const defaults: ReserveTerms = {calmEvenings: 14, shortfallCharge: 310, reviewThreshold: 72, days: 45, starts: '2027-01-18'};
const displayDate = new Intl.DateTimeFormat('en-GB', {day: 'numeric', month: 'long', year: 'numeric', timeZone: 'UTC'});
const usd = new Intl.NumberFormat('en-US', {style: 'currency', currency: 'USD', maximumFractionDigits: 0});
export const reserveParagraphs = ['reserve-title', 'reserve-alternatives', 'reserve-summary', 'reserve-method'];

export function newReserveStudy(): ReserveStudy {
  return {
    id: crypto.randomUUID(),
    labels: Array.from({length: 9}, (_, index) => (16 + Math.floor(index / 2)) + (index % 2 ? ':30' : ':00')),
    shortfalls: Array(9).fill(0),
    options: [20, 30, 40].map(power => ({power, energy: 3 * power, lease: 8000 * power})),
    trialIndex: 1,
    terms: {...defaults}
  };
}

function validSlots(labels: unknown, shortfalls: unknown, minimum: number) {
  if (!Array.isArray(labels) || labels.length < minimum || labels.length > 14 || !Array.isArray(shortfalls)
    || shortfalls.length !== labels.length) return false;
  let previous = null;
  for (const [index, label] of labels.entries()) {
    if (typeof label !== 'string' || !/^(?:[01]\d|2[0-3]):(00|30)$/.test(label)) return false;
    const time = Number(label.slice(0, 2)) * 60 + Number(label.slice(3));
    if (previous != null && time !== (previous + 30) % 1440) return false;
    previous = time;
    const value = shortfalls[index];
    if (!whole(value, 0, 75)) return false;
  }
  return true;
}

export const reserveSlotsIssue = 'Use 3–14 consecutive half-hour readings with whole shortfalls from 0 to 75 MWh.';

function whole(value: unknown, min: number, max: number): value is number {
  return typeof value === 'number' && Number.isInteger(value) && value >= min && value <= max;
}

function validTerms(terms: unknown): terms is ReserveTerms {
  if (!terms || typeof terms !== 'object') return false;
  const {starts, calmEvenings, days, shortfallCharge, reviewThreshold} = terms as Readonly<Record<string, unknown>>;
  if (typeof starts !== 'string' || !/^\d{4}-\d{2}-\d{2}$/.test(starts)) return false;
  const start = new Date(starts);
  return !Number.isNaN(start.getTime()) && start.toISOString().slice(0, 10) === starts
    && whole(calmEvenings, 1, 365) && whole(days, 1, 365) && calmEvenings <= days
    && whole(shortfallCharge, 1, 100000) && whole(reviewThreshold, 1, 1050);
}

export function validReserveBinding(binding: unknown, tables: Readonly<Record<string, unknown>>): binding is ReserveBinding {
  return validChartBinding(binding, tables) && binding.series.length === 1 && 'unit' in binding
    && (binding.unit === 'MW' || binding.unit === 'MWh') && binding.limit >= 3 && binding.limit <= 14;
}

type ReserveRead = {issue: string; labels?: never; shortfalls?: never}
  | {issue?: never; labels: string[]; shortfalls: number[]};

export function readReserveTable(binding: ReserveBinding, table?: TemplateTable): ReserveRead {
  const data = readBoundChartDataset(binding, table);
  if (data.issue) return {issue: data.issue};
  const factor = binding.unit === 'MW' ? .5 : 1;
  const difference = binding.series[0].subtractColumn != null;
  const shortfalls = data.series[0].values.map(value => value == null ? null : (difference ? Math.max(0, value) : value) * factor);
  if (!shortfalls.every(value => value !== null) || !validSlots(data.labels, shortfalls, 3))
    return {issue: reserveSlotsIssue};
  return {labels: data.labels, shortfalls};
}

export function validReserveStudy(value: unknown) {
  if (!value || typeof value !== 'object') return false;
  const {labels, shortfalls, terms, presentation, options, trialIndex} = value as Readonly<Record<string, unknown>>;
  if (!validSlots(labels, shortfalls, terms ? 3 : 9) || (terms != null && !validTerms(terms))) return false;
  if (presentation !== undefined && (!presentation || typeof presentation !== 'object'
    || !('legend' in presentation) || typeof presentation.legend !== 'boolean'
    || !('assumptions' in presentation) || typeof presentation.assumptions !== 'boolean')) return false;
  if (!Array.isArray(options) || options.length !== 3 || !whole(trialIndex, 0, 2)) return false;
  let previous = {power: 0, energy: 0, lease: 0};
  for (const option of options as unknown[]) {
    if (!option || typeof option !== 'object') return false;
    const {power, energy, lease} = option as Readonly<Record<string, unknown>>;
    if (!whole(power, 2, 200) || power % 2 || !whole(energy, 1, 1000) || !whole(lease, 1, 1_000_000)
      || power <= previous.power || energy < previous.energy || lease < previous.lease) return false;
    previous = {power, energy, lease};
  }
  return true;
}

export function reserveResults(study: ReserveStudy) {
  const {calmEvenings, shortfallCharge, reviewThreshold} = study.terms ?? defaults;
  const options = study.options.map(option => {
    let remaining = option.energy;
    const coverage = study.shortfalls.map(shortfall => {
      const supplied = Math.min(shortfall, option.power / 2, remaining);
      remaining -= supplied;
      return supplied;
    });
    return {...option, coverage, covered: option.energy - remaining};
  });
  const costs = options.map(({lease, covered}, index) => {
    const previous = options[index - 1];
    const additional = covered - (previous?.covered ?? 0);
    return additional > 0 ? Math.round((lease - (previous?.lease ?? 0)) / (additional * calmEvenings)) : null;
  });
  const trial = options[study.trialIndex];
  return {
    options, trial, alternatives: options.filter(option => option !== trial), costs, shortfallCharge, reviewThreshold,
    total: study.shortfalls.reduce((total, shortfall) => total + shortfall, 0),
    breakEven: Math.ceil(trial.lease / (calmEvenings * shortfallCharge))
  };
}

export function reserveNarrative(binding: string | null | undefined, results: ReturnType<typeof reserveResults>, terms: ReserveTerms | null | undefined = defaults) {
  terms ??= defaults;
  const {trial, alternatives, total} = results;
  if (binding === 'reserve-title') return 'Trial ' + trial.power + ' MW.';
  if (binding === 'reserve-alternatives')
    return 'Not ' + alternatives[0].power + ', not ' + alternatives[1].power + '.';
  if (binding === 'reserve-method')
    return 'Fictional data, modeled on the average calm evening. We expect about ' + terms.calmEvenings
      + ' such ' + (terms.calmEvenings === 1 ? 'evening' : 'evenings') + ' in ' + terms.days
      + ' ' + (terms.days === 1 ? 'day' : 'days') + '. Recharging and losses are excluded here and must be costed in the review.';
  if (binding === 'reserve-summary') {
    const lease = 'Approve ' + usd.format(trial.lease) + ' to lease a battery for ' + terms.days + ' days from '
      + displayDate.format(new Date(terms.starts)) + '.';
    return total ? lease + ' It would cover ' + trial.covered + ' of the ' + total
      + ' MWh missing from an average calm evening.'
      : 'Review the proposed ' + usd.format(trial.lease)
        + ' lease before approval. The dispatch figures show no shortfall on an average calm evening.';
  }
  return null;
}

export function reserveCommands(study: ReserveStudy, results: ReturnType<typeof reserveResults>, height: number) {
  const d = new Drawing(height);
  const {labels, shortfalls, trialIndex} = study;
  const {options, costs, breakEven, total, shortfallCharge, reviewThreshold} = results;
  const columns = labels.length, stride = 162 / columns;
  const stackHeight = 6 * (Math.max(...shortfalls) - 1) + 4.7;
  const scale = stackHeight > 116 ? 116 / stackHeight : 1;
  const samples = [0, Math.floor(columns / 2), columns - 1];
  if (study.terms && study.presentation?.legend !== false) {
    d.rect(36, 263, 9, 7, green);
    d.text('Covered by lease', 50, 270, 11, night, 0);
    d.rect(158, 263, 9, 7, orange);
    d.text('Remaining shortfall', 172, 270, 11, night, 0);
  }
  d.rect(28 + 186 * trialIndex, 284, 184, 212, '#ffffff');
  options.forEach((option, index) => {
    const left = 39 + 186 * index;
    option.coverage.forEach((covered, column) => {
      const x = left + stride * column;
      d.marks(x, 404, stride * 5 / 6, 0, covered, 6 * scale, 4.7 * scale, green);
      d.marks(x, 404, stride * 5 / 6, covered, shortfalls[column] - covered, 6 * scale, 4.7 * scale, orange);
    });
    d.rect(left, 405, 159, .65, slate);
    samples.forEach((column, tick) => d.text(labels[column], left + 15 + 64.5 * tick, 419, 10, slate, 3, 'center'));
    d.text(option.power + ' MW', left, 444, 23, night, 1);
    d.text(option.energy + ' MWh', left + 159, 444, 12, slate, 0, 'right');
    d.text('Covers', left, 468, 12, slate, 0);
    d.text(option.covered + ' of ' + total + ' MWh', left + 159, 468, 12, night, 1, 'right');
    d.text('Trial lease', left, 485, 12, slate, 0);
    d.text(usd.format(option.lease), left + 159, 485, 12, night, 1, 'right');
  });

  const lastStep = options[2].power - options[1].power;
  const title = (costs[2] ?? 0) > 2 * shortfallCharge
    ? 'The last ' + lastStep + ' MW costs far more than the shortfall it removes'
    : 'Compare the lease cost of each reserve step';
  d.text(title, 36, 534, 18, night, 1);
  d.text('Lease cost for each extra MWh covered during the trial', 36, 551, 12, slate, 0);
  const maximum = Math.max(shortfallCharge, ...costs.map(cost => cost ?? 0));
  const unit = Math.min(.27, 386 / maximum);
  const threshold = 116 + shortfallCharge * unit;
  options.forEach((option, index) => {
    const y = 564 + 23 * index;
    const label = ['First ', 'Next ', 'Last '][index] + (option.power - (options[index - 1]?.power ?? 0)) + ' MW';
    const cost = costs[index];
    const length = cost === null ? 0 : cost * unit;
    d.text(label, 36, y + 12, 12, night, 0);
    if (length > 0) d.rect(116, y, length, 16, (cost ?? 0) > shortfallCharge ? orange : green);
    d.text(cost === null ? 'No extra MWh' : usd.format(cost), Math.max(116 + length, threshold) + 8, y + 12.5, 13, night, 1);
  });
  d.rect(threshold - .5, 560, 1.2, 79, night);
  const chargeLabel = usd.format(shortfallCharge) + ' charge for each MWh we fail to deliver';
  const labelWidth = measureRun(0, chargeLabel, 11.5);
  const labelX = Math.min(threshold + 6.3, 576 - labelWidth);
  d.text(chargeLabel, labelX, 641, 11.5, night, 0);

  d.text('MWh covered per calm evening will set the next stage', 36, 680, 18, night, 1);
  const gates = [['Under ' + breakEven, 'Below lease break-even: stop']];
  if (breakEven <= reviewThreshold) {
    gates.push([breakEven + ' to ' + reviewThreshold, 'Adjust and repeat the trial'],
      ['Over ' + reviewThreshold, 'Full-cost procurement review']);
  } else gates.push(['At least ' + breakEven, 'Full-cost procurement review']);
  gates.forEach(([range, next], index) => {
    const x = 36 + 186 * index;
    d.text(range, x, 705, 19, night, 1);
    d.text(next, x, 721, 12, night, 0);
  });
  if (study.terms && study.presentation?.assumptions !== false) {
    const {calmEvenings, days} = study.terms;
    d.text(calmEvenings + ' calm evenings in the ' + days + '-day trial. One bar represents 1 MWh in each half hour.',
      36, 747, 10, slate, 0);
  }
  return d.result;
}
