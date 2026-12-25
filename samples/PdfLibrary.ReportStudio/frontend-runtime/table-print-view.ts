import {validPageId} from './navigation.js';
import {validText} from './report-text.js';

export const printFilterOperators = ['equals', 'contains', 'blank', 'filled', 'at-least', 'at-most'] as const;
export const printSortKinds = ['text', 'number'] as const;
export const printSortDirections = ['ascending', 'descending'] as const;
export const printValueLimit = 300;

type CellOperator = typeof printFilterOperators[number];
type EmptyCellOperator = 'blank' | 'filled';
export type CellCondition = {columnId: string} & (
  {operator: EmptyCellOperator; value?: undefined} | {operator: Exclude<CellOperator, EmptyCellOperator>; value: string}
);
export type TablePrintView = {
  filter?: CellCondition;
  sort?: {columnId: string; kind: typeof printSortKinds[number]; direction: typeof printSortDirections[number]};
  group?: {columnId: string; hideColumn?: boolean; subtotals?: string[]};
};
type PrintSource = {columns: {id: string; format?: {kind: string} | null}[]; rows: string[][]; printView?: TablePrintView};
type DecimalKey = {sign: number; power: number; digits: string};
type DecimalTotal = {units: bigint; scale: number};
const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);

const normalize = (value: string) => value.trim().normalize('NFC');

function decimalKey(value: string): DecimalKey | null {
  const text = normalize(value).replace(/^−/, '-');
  const cleaned = /^[+-]?\d{1,3}(?:,\d{3})+(?:\.\d+)?$/.test(text) ? text.replaceAll(',', '') : text;
  const match = /^([+-]?)(\d*)(?:\.(\d*))?(?:e([+-]?\d{1,3}))?$/i.exec(cleaned);
  if (!match) return null;
  const [, sign, integer, fraction = '', exponent = '0'] = match;
  const raw = integer + fraction;
  if (!raw) return null;
  const first = raw.search(/[1-9]/);
  if (first < 0) return {sign: 0, power: 0, digits: ''};
  return {sign: sign === '-' ? -1 : 1, power: integer.length - first + Number(exponent),
    digits: raw.slice(first).replace(/0+$/, '')};
}

const compareText = (left: string, right: string) => left === right ? 0 : left < right ? -1 : 1;

function compareDecimal(left: DecimalKey, right: DecimalKey) {
  if (left.sign !== right.sign) return left.sign - right.sign;
  return left.sign * (left.power - right.power || compareText(left.digits, right.digits));
}

export function validCellCondition(condition: unknown): condition is CellCondition {
  if (!object(condition) || !validPageId(condition.columnId) || !printFilterOperators.some(operator => operator === condition.operator)) return false;
  if (condition.operator === 'blank' || condition.operator === 'filled') return condition.value === undefined;
  if (typeof condition.value !== 'string' || !normalize(condition.value) || !validText(condition.value, printValueLimit))
    return false;
  return (condition.operator !== 'at-least' && condition.operator !== 'at-most') || !!decimalKey(condition.value);
}

export function validTablePrintView(view: unknown): view is TablePrintView | undefined {
  if (view === undefined) return true;
  if (!object(view) || (!view.filter && !view.sort && !view.group)) return false;
  const {filter, sort, group} = view;
  if (group !== undefined && (!object(group) || !validPageId(group.columnId)
    || (group.hideColumn !== undefined && typeof group.hideColumn !== 'boolean')
    || (group.subtotals !== undefined && (!Array.isArray(group.subtotals) || group.subtotals.length > 12
      || new Set(group.subtotals).size !== group.subtotals.length
      || group.subtotals.some(id => !validPageId(id) || id === group.columnId))))) return false;
  if (sort !== undefined && (!object(sort) || !validPageId(sort.columnId) || !printSortKinds.some(kind => kind === sort.kind)
    || !printSortDirections.some(direction => direction === sort.direction))) return false;
  return filter === undefined || validCellCondition(filter);
}

export function tablePrintIssue(table: PrintSource) {
  const view = table.printView;
  const {filter, sort} = view ?? {};
  if (filter && !table.columns.some(column => column.id === filter.columnId))
    return 'The table print filter column is unavailable.';
  if (sort && !table.columns.some(column => column.id === sort.columnId))
    return 'The table print sort column is unavailable.';
  if (view?.group && tableGroupColumn(table) < 0)
    return 'The table print group column is unavailable.';
  if (view?.group?.hideColumn && table.columns.length < 2)
    return 'Keep at least one column visible in the printed table.';
  for (const id of view?.group?.subtotals ?? []) {
    const column = table.columns.find(candidate => candidate.id === id);
    if (!column) return 'A table group subtotal column is unavailable.';
    if (column.format?.kind === 'date') return 'A table group subtotal needs a numeric column.';
  }
  return null;
}

export function tableGroupColumn({columns, printView}: Pick<PrintSource, 'columns' | 'printView'>) {
  const group = printView?.group;
  return group ? columns.findIndex(column => column.id === group.columnId) : -1;
}

export function tableGroupKey(value: string) {
  return normalize(value);
}

function addDecimal(sum: DecimalTotal | undefined, key: DecimalKey) {
  const units = key.sign ? BigInt(key.digits) * BigInt(key.sign) : 0n;
  const scale = key.sign ? key.digits.length - key.power : 0;
  if (!sum) return {units, scale};
  const common = Math.max(sum.scale, scale);
  return {units: sum.units * 10n ** BigInt(common - sum.scale) + units * 10n ** BigInt(common - scale), scale: common};
}

function decimalString({units, scale}: DecimalTotal) {
  if (!units) return '0';
  const sign = units < 0n ? '-' : '';
  const digits = (units < 0n ? -units : units).toString();
  if (scale <= 0) return sign + digits + '0'.repeat(-scale);
  const padded = digits.padStart(scale + 1, '0');
  const fraction = padded.slice(-scale).replace(/0+$/, '');
  return sign + padded.slice(0, -scale) + (fraction ? '.' + fraction : '');
}

export function tableGroupSubtotals(table: PrintSource, rows: string[][]) {
  const values = new Map<string, Map<number, string | null>>();
  const invalid: {row: string[]; index: number}[] = [];
  const groupIndex = tableGroupColumn(table);
  const indices = table.columns.flatMap((column, index) =>
    table.printView?.group?.subtotals?.includes(column.id) ? [index] : []);
  if (groupIndex < 0 || !indices.length) return {values, invalid, indices};
  const groups = new Map<string, Map<number, DecimalTotal>>();
  for (const row of rows) {
    const group = tableGroupKey(row[groupIndex]);
    let totals = groups.get(group);
    if (!totals) {
      totals = new Map();
      groups.set(group, totals);
    }
    for (const index of indices) {
      if (!normalize(row[index])) continue;
      const key = decimalKey(row[index]);
      if (key) totals.set(index, addDecimal(totals.get(index), key));
      else invalid.push({row, index});
    }
  }
  for (const [group, totals] of groups) {
    const formatted = new Map<number, string | null>();
    for (const [index, sum] of totals) formatted.set(index, decimalString(sum));
    values.set(group, formatted);
  }
  for (const {row, index} of invalid) values.get(tableGroupKey(row[groupIndex]))?.set(index, null);
  return {values, invalid, indices};
}

function orderRows<Key>(rows: string[][], keyOf: (row: string[]) => Key | null,
  compare: (left: Key, right: Key) => number, direction: number) {
  return rows.map(row => ({row, key: keyOf(row)})).sort((left, right) => {
    if (!left.key || !right.key) return Number(!left.key) - Number(!right.key);
    return direction * compare(left.key, right.key);
  }).map(({row}) => row);
}

export function printTableRows(table: PrintSource) {
  const {rows, columns, printView} = table;
  if (!printView) return rows;
  const {filter, sort} = printView;
  const filterIndex = filter ? columns.findIndex(column => column.id === filter.columnId) : -1;
  const sortIndex = sort ? columns.findIndex(column => column.id === sort.columnId) : -1;
  const match = filter && filterIndex >= 0 ? cellMatcher(filter) : null;
  const filtered = match ? rows.filter(row => match(row[filterIndex])) : rows;
  let ordered = filtered;
  if (sort && sortIndex >= 0) {
    const direction = sort.direction === 'descending' ? -1 : 1;
    ordered = sort.kind === 'number'
      ? orderRows(filtered, row => decimalKey(row[sortIndex]), compareDecimal, direction)
      : orderRows(filtered, row => normalize(row[sortIndex]).toLowerCase(), compareText, direction);
  }
  const groupIndex = tableGroupColumn(table);
  if (groupIndex < 0) return ordered;
  const groups = new Map<string, string[][]>();
  for (const row of ordered) {
    const key = tableGroupKey(row[groupIndex]);
    const group = groups.get(key) ?? [];
    group.push(row);
    groups.set(key, group);
  }
  return [...groups.values()].flat();
}

export function copyPrintedTable<Table extends PrintSource>(table: Table, {first = 0, end}: {first?: number; end?: number} = {}): Table {
  const rows = printTableRows(table);
  const copy = structuredClone({...table, rows: rows.slice(first, end)});
  if (copy.printView?.group?.subtotals?.length) {
    const index = tableGroupColumn(table);
    const cutsGroup = (boundary: number | undefined) => boundary !== undefined && boundary > 0 && boundary < rows.length
      && tableGroupKey(rows[boundary - 1][index]) === tableGroupKey(rows[boundary][index]);
    if (index >= 0 && (cutsGroup(first) || cutsGroup(end))) delete copy.printView.group.subtotals;
  }
  return copy;
}

export function cellMatcher({operator, value}: CellCondition): (value: string) => boolean {
  if (operator === 'filled') return value => !!normalize(value);
  if (operator === 'blank') return value => !normalize(value);
  const expected = normalize(value ?? '');
  if (operator === 'equals') return value => normalize(value) === expected;
  if (operator === 'contains') return value => normalize(value).includes(expected);
  const boundary = decimalKey(expected);
  return value => {
    const number = decimalKey(value);
    if (!number || !boundary) return false;
    const order = compareDecimal(number, boundary);
    return operator === 'at-least' ? order >= 0 : order <= 0;
  };
}
