import {chartNumber} from './data-values.js';
import {validPageId} from './navigation.js';

type Ratio = {kind: 'ratio'; numerator: string; denominator: string; factor: number; precision: number};
type Median = {kind: 'median'; tableId: string; labelColumn: string; precision: number};
type Lookup = {kind: 'lookup'; tableId: string; labelColumn: string; keyColumn: string; valueColumn: string};
export type ColumnCalculation = Ratio | Median | Lookup;

interface CalculationTable {
  columns: {id: string; label: string; calculation?: ColumnCalculation | null}[];
  rows: string[][];
}

type CalculationTables = Record<string, CalculationTable | undefined>;
type ColumnResult = {values: string[]; message?: string};

export function validTableCalculation(value: unknown): value is ColumnCalculation {
  if (!value || typeof value !== 'object') return false;
  const calculation = value as Record<string, unknown>;
  const {kind, precision} = calculation;
  const decimals = typeof precision === 'number' && Number.isInteger(precision) && precision >= 0 && precision <= 3;
  if (kind === 'ratio') return decimals && validPageId(calculation.numerator) && validPageId(calculation.denominator)
    && typeof calculation.factor === 'number' && Number.isFinite(calculation.factor) && Math.abs(calculation.factor) <= 1_000_000;
  if (kind === 'median') return decimals && validPageId(calculation.tableId) && validPageId(calculation.labelColumn);
  return kind === 'lookup' && validPageId(calculation.tableId) && validPageId(calculation.labelColumn)
    && validPageId(calculation.keyColumn) && validPageId(calculation.valueColumn);
}

export function tableCalculationSources(table: CalculationTable | undefined) {
  return (table?.columns ?? []).flatMap(({calculation}) => calculation && calculation.kind !== 'ratio' && calculation.tableId ? [calculation.tableId] : []);
}

export function tableSourceClosure(ids: Iterable<string>, tables: CalculationTables) {
  const found = new Set(ids);
  for (const id of found)
    for (const related of tableCalculationSources(tables[id])) found.add(related);
  return found;
}

export function remapTableCalculations(table: CalculationTable, ids: ReadonlyMap<string, string>) {
  for (const {calculation} of table.columns) {
    if (!calculation || calculation.kind === 'ratio') continue;
    const target = ids.get(calculation.tableId);
    if (target !== undefined) calculation.tableId = target;
  }
}

function decimalText(value: number, precision: number) {
  const factor = 10 ** precision;
  const scaled = value * factor, lower = Math.floor(scaled);
  const tolerance = Number.EPSILON * Math.max(1, Math.abs(scaled)) * 8;
  const rounded = Math.abs(scaled - lower - .5) <= tolerance ? lower + (lower % 2 !== 0 ? 1 : 0) : Math.round(scaled);
  return String(rounded / factor);
}

function calculateRatio(left: string[], right: string[], factor: number, precision: number, issue: (row: number, detail: string) => void) {
  return left.map((text, row) => {
    const a = chartNumber(text), b = chartNumber(right[row]);
    if (a == null || b == null) return '';
    const value = a / b * factor;
    if (!Number.isFinite(value) || Math.abs(value) > 1_000_000) {
      issue(row, 'Use numeric operands, a nonzero denominator, and a result within ±1,000,000.');
      return '';
    }
    return decimalText(value, precision);
  });
}

// Evaluate column dependencies from the stored source cells. Only the returned
// matrices contain calculated values, so a spreadsheet draft can preview them.
export function evaluateTableCalculations(tables: CalculationTables) {
  const results = new Map<string, {rows: string[][]; issues: string[]}>();
  const active = new Set<string>();
  const completed = new Map<string, ColumnResult>();

  function resolve(id: string, columnId: string): ColumnResult {
    const table = tables[id];
    const index = table?.columns.findIndex(column => column.id === columnId) ?? -1;
    return !table || index < 0 ? {values: [], message: 'A calculation source column is missing.'} : evaluate(id, table, index);
  }

  function evaluate(id: string, table: CalculationTable, index: number): ColumnResult {
    const {calculation} = table.columns[index];
    const key = id + '/' + index;
    const cached = completed.get(key);
    if (cached) return cached;
    if (!calculation) {
      const raw = {values: table.rows.map(row => row[index])};
      completed.set(key, raw);
      return raw;
    }
    if (active.has(key)) return {values: [], message: 'Calculated columns refer to one another.'};
    active.add(key);

    let message: string | undefined;
    const issue = (row: number | null, detail: string) => {message ??= (row == null ? '' : 'Row ' + (row + 1) + ': ') + detail;};
    let values: string[] | undefined;
    if (calculation.kind === 'ratio') {
      const left = resolve(id, calculation.numerator), right = resolve(id, calculation.denominator);
      const sourceIssue = left.message || right.message;
      if (sourceIssue) issue(null, sourceIssue);
      else values = calculateRatio(left.values, right.values, calculation.factor, calculation.precision, issue);
    } else {
      const labels = resolve(id, calculation.labelColumn);
      const source = tables[calculation.tableId];
      if (labels.message || !source) issue(null, labels.message || 'A calculation source table is missing.');
      else if (calculation.kind === 'median') {
        const medians = new Map<string, string>();
        values = labels.values.map((label, row) => {
          const name = label.trim();
          if (!name) return '';
          const cached = medians.get(name);
          if (cached !== undefined) return cached;
          const matches = source.columns.filter(column => column.label.trim() === name);
          if (matches.length !== 1) {
            issue(row, 'Match the row label to one numeric column in the median source.');
            return '';
          }
          const part = resolve(calculation.tableId, matches[0].id);
          const numbers = part.values.map(chartNumber).filter(value => value != null).sort((a, b) => a - b);
          if (part.message || !numbers.length || numbers.some(value => !Number.isFinite(value))) {
            issue(row, part.message || 'The median source needs numeric values.');
            return '';
          }
          const middle = Math.floor(numbers.length / 2);
          const median = numbers.length % 2 ? numbers[middle] : (numbers[middle - 1] + numbers[middle]) / 2;
          const formatted = decimalText(median, calculation.precision);
          medians.set(name, formatted);
          return formatted;
        });
      } else {
        const keys = resolve(calculation.tableId, calculation.keyColumn);
        const sourceValues = resolve(calculation.tableId, calculation.valueColumn);
        const sourceIssue = keys.message || sourceValues.message;
        if (sourceIssue) issue(null, sourceIssue);
        else {
          const byKey = new Map<string, string | null>();
          for (const [row, label] of keys.values.entries()) {
            const name = label.trim();
            if (name) byKey.set(name, byKey.has(name) ? null : sourceValues.values[row]);
          }
          values = labels.values.map((label, row) => {
            const name = label.trim();
            if (!name) return '';
            const match = byKey.get(name);
            if (match == null) issue(row, 'Match the row label to one row in the lookup source.');
            return match ?? '';
          });
        }
      }
    }

    const result = {values: values ?? table.rows.map(() => ''), message};
    active.delete(key);
    completed.set(key, result);
    return result;
  }

  for (const [id, table] of Object.entries(tables)) {
    if (!table?.columns.some(column => column.calculation)) continue;
    const rows = table.rows.map(row => row.slice()), issues = [];
    for (const [index, column] of table.columns.entries()) {
      if (!column.calculation) continue;
      const result = evaluate(id, table, index);
      if (result.message) issues.push((column.label || 'Column ' + (index + 1)) + ' · ' + result.message);
      for (let row = 0; row < rows.length; row++) rows[row][index] = result.values[row];
    }
    results.set(id, {rows, issues});
  }
  return results;
}
