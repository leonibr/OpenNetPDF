import {chartNumber, tableLimits} from './data-values.js';
import {formatFieldValue, validFieldFormat} from './field-format.js';
export {fieldLocales, fieldCurrencies, fieldDateStyles, fieldNumberStyles} from './field-format.js';
import {validPageId} from './navigation.js';
import {validText} from './report-text.js';
export {tableLimits};
import {sliceStyles, validStyles} from './text-styles.js';
import type {FieldFormat, FieldResult} from './field-format.js';
import type {TextBlock, TextOffsets, TextStyle} from './scene-model.js';

type Table = {columns: readonly {id: string}[]; rows: string[][]};
type Tables = Readonly<Record<string, Table>>;
type Rank = {byColumn: string; direction: 'maximum' | 'minimum'};
type Extreme = Rank & {tieText?: string; also?: Rank & {otherwiseText: string}};
type Comparison = {against: 'minimum' | 'row'; less: string; equal: string; greater: string};
type FieldBase = {id: number; tableId: string; valueColumn: string; format?: FieldFormat};
type RowBase = {labelColumn: string; rowLabel: string};
type RecordField = FieldBase & {kind: 'record'; recordRow?: number};
type SumField = FieldBase & {kind: 'sum'; subtractColumn?: string; firstRow?: number; rowLimit?: number; factor?: number; floorAtZero?: boolean};
type ExtremeField = FieldBase & {kind: 'extreme'; extreme: Extreme};
type ComparisonField = FieldBase & RowBase & {kind: 'comparison'; comparison: Comparison; otherRow?: string};
type RowField = FieldBase & RowBase & ({kind: 'cell'} | {kind: 'row-difference'; subtractColumn: string} |
  {kind: 'difference' | 'gap'; otherRow: string} | ComparisonField);
export type DataField = RecordField | SumField | ExtremeField | RowField;
export type DataText = {source: string; fields: DataField[]; styles?: TextStyle[]};
type StoryDataSource = {stories?: Record<string, string>; storyStyles?: Record<string, TextStyle[]>;
  storyFields?: Record<string, DataField[]>};
type SourceRun = TextOffsets & {source: number};
type Substitution = SourceRun & {sourceEnd: number};
type RankedRows = {rows: string[][]; issue?: never} | {rows?: never; issue: string};

function finiteNumber(value: number | null): value is number {
  return value !== null && Number.isFinite(value);
}


export const maxDataFields = 32;
export const comparisonTextLimit = 300;
const maxText = 16000;
const recordPreviews = new WeakMap<RecordField, number>();
const tokens = /\{\{([1-9][0-9]{0,3})\}\}/g;
const missing = '—';
const numberFormat = new Intl.NumberFormat('en-US', {useGrouping: false, maximumFractionDigits: 6});

export function dataTokens(text: string) {
  return [...text.matchAll(tokens)];
}

export function validDataText(input: unknown, fontCount: number): input is DataText {
  if (!input || typeof input !== 'object') return false;
  const data = input as Partial<DataText>;
  return typeof data.source === 'string' && validText(data.source, maxText, true)
    && (data.styles == null || validStyles(data.styles, data.source.length, fontCount))
    && Array.isArray(data.fields) && data.fields.length <= maxDataFields
    && new Set(data.fields.map(field => field?.id)).size === data.fields.length
    && data.fields.every(field => field && Number.isInteger(field.id) && field.id > 0 && field.id <= 9999
      && [field.tableId, field.valueColumn].every(validPageId)
      && validFieldFormat(field.format, ['cell', 'extreme', 'record'].includes(field.kind))
      && validFieldOptions(field));
}

export function dataFieldFromDraft(binding: unknown, id: number, fontCount: number): DataField | null {
  const data = {source: '', fields: [binding && typeof binding === 'object' ? {...binding, id} : null]};
  return validDataText(data, fontCount) ? data.fields[0] : null;
}

function validFieldOptions(field: DataField) {
  if (field.kind === 'record') return field.recordRow === undefined;
  if (field.kind === 'sum') return validSumOptions(field);
  if (field.kind === 'extreme') return validExtreme(field.extreme);
  return validRowOptions(field);
}

function validRank(rank: Rank | undefined | null) {
  return rank != null && validPageId(rank.byColumn) && ['maximum', 'minimum'].includes(rank.direction);
}

function validPhrase(text: unknown) {
  return typeof text === 'string' && !!text.trim() && validText(text, comparisonTextLimit);
}

function validExtreme(options: Extreme | null | undefined) {
  return !!options && validRank(options) && (options.also === undefined
    ? options.tieText === undefined || validPhrase(options.tieText)
    : validRank(options.also) && options.byColumn !== options.also.byColumn && validPhrase(options.also.otherwiseText));
}

function rankedRows(table: Table, {byColumn, direction}: Rank): RankedRows {
  const column = table.columns.findIndex(candidate => candidate.id === byColumn);
  if (column < 0) return {issue: 'A ranking column is missing.'};
  const scores = table.rows.map(row => chartNumber(row[column]));
  if (!scores.length || !scores.every(finiteNumber)) return {issue: 'Supply a numeric rank for each source row.'};
  const best = direction === 'maximum' ? Math.max(...scores) : Math.min(...scores);
  return {rows: table.rows.filter((_, index) => scores[index] === best)};
}

function readExtreme(field: ExtremeField, table: Table, valueColumn: number): FieldResult {
  const {extreme} = field;
  if (!validExtreme(extreme)) return {issue: 'Choose distinct ranking columns and enter text for an undecided ranking.'};
  if (valueColumn < 0) return {issue: 'The return column is missing.'};
  const primary = rankedRows(table, extreme);
  if (!primary.rows) return {issue: primary.issue};
  if (extreme.also) {
    const secondary = rankedRows(table, extreme.also);
    if (!secondary.rows) return {issue: secondary.issue};
    if (primary.rows.length !== 1 || secondary.rows.length !== 1 || primary.rows[0] !== secondary.rows[0])
      return {text: extreme.also.otherwiseText};
  } else if (primary.rows.length > 1) {
    return extreme.tieText ? {text: extreme.tieText} : {issue: 'Enter tie text to resolve multiple rows with the same rank.'};
  }
  const result = primary.rows[0][valueColumn].replace(/\s+/g, ' ').trim();
  return result ? formatFieldValue(result, field.format) : {issue: 'The ranked row has no value to display.'};
}

function validRowOptions(field: RowField) {
  if (!validPageId(field.labelColumn) || typeof field.rowLabel !== 'string' || field.rowLabel.length > tableLimits.cell) return false;
  if (field.kind === 'cell') return true;
  if (field.kind === 'row-difference')
    return validPageId(field.subtractColumn) && field.subtractColumn !== field.valueColumn;
  if (field.kind === 'comparison') return validComparison(field);
  return ['difference', 'gap'].includes(field.kind)
    && typeof field.otherRow === 'string' && field.otherRow.length <= tableLimits.cell;
}

function validComparison({comparison, rowLabel, otherRow, format}: ComparisonField) {
  return format === undefined && comparison != null && [comparison.less, comparison.equal, comparison.greater]
    .every(text => typeof text === 'string' && !!text.trim() && validText(text, comparisonTextLimit))
    && (comparison.against === 'minimum' || (comparison.against === 'row' && typeof otherRow === 'string'
      && !!otherRow.trim() && otherRow !== rowLabel && otherRow.length <= tableLimits.cell));
}

function validSumOptions({valueColumn, subtractColumn, firstRow = 1, rowLimit = tableLimits.rows, factor = 1, floorAtZero}: SumField) {
  return (subtractColumn === undefined || (validPageId(subtractColumn) && subtractColumn !== valueColumn))
    && [firstRow, rowLimit].every(value => Number.isInteger(value) && value >= 1 && value <= tableLimits.rows)
    && Number.isFinite(factor) && factor > 0 && factor <= 1_000_000
    && (floorAtZero === undefined || typeof floorAtZero === 'boolean');
}

export function dataFieldRows(table: Table | null | undefined, labelColumn: string) {
  const index = table?.columns.findIndex(column => column.id === labelColumn) ?? -1;
  if (!table || index < 0) return [];
  const labels = table.rows.map(row => row[index].trim());
  return labels.filter((label, index) => label && labels.indexOf(label) === index && labels.lastIndexOf(label) === index);
}

export function readDataField(field: DataField, table: Table | null | undefined, previewRow?: number): FieldResult {
  if (!table) return {issue: 'The source table is missing.'};
  const value = table.columns.findIndex(column => column.id === field.valueColumn);
  if (field.kind === 'record') {
    if (value < 0) return {issue: 'The record column is missing.'};
    const cell = table.rows[field.recordRow ?? previewRow ?? recordPreviews.get(field) ?? 0]?.[value]?.replace(/\s+/g, ' ').trim() ?? '';
    return cell ? formatFieldValue(cell, field.format) : {text: ''};
  }
  if (field.kind === 'extreme') return readExtreme(field, table, value);
  if (field.kind === 'sum') {
    if (!validSumOptions(field)) return {issue: 'Use separate value columns, valid row bounds, and a positive factor up to 1,000,000.'};
    const {firstRow = 1, rowLimit = tableLimits.rows, factor = 1, subtractColumn, floorAtZero} = field;
    const subtract = subtractColumn ? table.columns.findIndex(column => column.id === subtractColumn) : null;
    if (value < 0 || subtract === -1) return {issue: 'A source column is missing.'};
    let total = 0, count = 0;
    for (const row of table.rows.slice(firstRow - 1, firstRow - 1 + rowLimit)) {
      const amount = chartNumber(row[value]), reduction = subtract === null ? 0 : chartNumber(row[subtract]);
      if (amount === null && (!subtractColumn || reduction === null)) continue;
      if (!finiteNumber(amount) || !finiteNumber(reduction)) return {issue: 'Each selected row needs numeric values or blank cells in both columns.'};
      const difference = amount - reduction;
      total += floorAtZero ? Math.max(0, difference) : difference;
      count++;
    }
    if (!count) return {issue: 'The selected rows contain no numeric values.'};
    const result = total * factor;
    return field.format ? formatFieldValue(String(result), field.format) : {text: numberFormat.format(result)};
  }
  const label = table.columns.findIndex(column => column.id === field.labelColumn);
  if (label < 0 || value < 0) return {issue: 'A source column is missing.'};
  const rows = table.rows;
  function uniqueRow(name: string | undefined) {
    if (!name) return null;
    const matches = rows.filter(row => row[label].trim() === name);
    return matches.length === 1 ? matches[0] : null;
  }
  const firstRow = uniqueRow(field.rowLabel);
  const cell = (row: string[] | null, column = value) => row?.[column]?.replace(/\s+/g, ' ').trim() || null;
  const first = cell(firstRow);
  if (first == null) return {issue: 'Choose a unique source row with a value.'};
  if (field.kind === 'cell') return formatFieldValue(first, field.format);
  if (field.kind === 'comparison') {
    if (!validComparison(field)) return {issue: 'Choose a different comparison row or the lowest other row, and supply all three phrases.'};
    const values = field.comparison.against === 'minimum' ? table.rows.filter(row => row !== firstRow) : [uniqueRow(field.otherRow)];
    const candidates = values.map(row => chartNumber(cell(row)));
    const a = chartNumber(first);
    if (!finiteNumber(a) || !candidates.length || !candidates.every(finiteNumber))
      return {issue: 'Enter numeric values for the source row and each comparison row.'};
    const b = Math.min(...candidates);
    const outcome = a < b ? 'less' : a > b ? 'greater' : 'equal';
    return {text: field.comparison[outcome].replaceAll('{gap}', numberFormat.format(Math.abs(a - b)))};
  }
  const subtract = field.kind === 'row-difference' ? table.columns.findIndex(column => column.id === field.subtractColumn) : null;
  if (subtract === -1 || subtract === value) return {issue: 'Choose a different column to subtract.'};
  const second = field.kind === 'row-difference' ? cell(firstRow, subtract ?? -1) : cell(uniqueRow(field.otherRow));
  if (second == null) return {issue: 'Choose a unique comparison row with a value.'};
  const a = chartNumber(first), b = chartNumber(second);
  if (!finiteNumber(a) || !finiteNumber(b)) return {issue: 'The comparison needs two numeric values.'};
  const result = field.kind === 'gap' ? Math.abs(a - b) : a - b;
  return field.format ? formatFieldValue(String(result), field.format) : {text: numberFormat.format(result)};
}

export function storyData(scene: StoryDataSource, thread: string | null | undefined): DataText | undefined {
  if (!thread || !scene.storyFields || !Object.hasOwn(scene.storyFields, thread)) return undefined;
  const source = scene.stories?.[thread];
  return source === undefined ? undefined : {source, styles: scene.storyStyles?.[thread], fields: scene.storyFields[thread]};
}

export function sourceOffsetAtBreak(data: DataText, tables: Tables, offset: number) {
  const literals: SourceRun[] = [], substitutions: Substitution[] = [];
  resolveDataText(data, tables, literals, substitutions);
  const literal = literals.find(({start, end}) => start <= offset && offset <= end);
  if (literal) return literal.source + offset - literal.start;
  const field = substitutions.find(({end}) => offset <= end);
  // Put a field that straddles the break in the continuation as a single token.
  return field ? (offset === field.end ? field.sourceEnd : field.source) : data.source.length;
}

export function resolveDataText(data: DataText, tables: Tables, literals?: SourceRun[], substitutions?: Substitution[]) {
  const fields = new Map(data.fields.map(field => [field.id, field]));
  const runs: string[] = [], styles: TextStyle[] = [];
  const issues = new Set<string>(), values = new Map<number, FieldResult>();
  const authoredStyles = data.styles ?? [];
  let length = 0, from = 0, oversize = false;
  function literal(to: number) {
    const literal = data.source.slice(from, to);
    if (length + literal.length > maxText) oversize = true;
    const content = literal.slice(0, Math.max(0, maxText - length));
    runs.push(content);
    if (content.length && literals) literals.push({start: length, end: length + content.length, source: from});
    for (const range of sliceStyles(authoredStyles, from, from + content.length))
      styles.push({...range, start: range.start + length, end: range.end + length});
    length += content.length;
  }
  for (const token of dataTokens(data.source)) {
    const start = token.index;
    literal(start);
    const id = Number(token[1]), field = fields.get(id);
    let result = values.get(id);
    if (!result) {
      result = field ? readDataField(field, tables[field.tableId]) : {issue: 'The data field is missing.'};
      values.set(id, result);
    }
    const {text, issue} = result;
    if (issue) issues.add('Field ' + id + ' · ' + issue);
    const value = text ?? missing;
    if (length + value.length > maxText) oversize = true;
    const content = value.slice(0, Math.max(0, maxText - length));
    if (content.length && substitutions) substitutions.push({start: length, end: length + content.length,
      source: token.index, sourceEnd: token.index + token[0].length});
    const style = authoredStyles.find(range => range.start <= token.index && token.index < range.end);
    if (style && content.length) styles.push({...style, start: length, end: length + content.length});
    runs.push(content);
    length += content.length;
    from = token.index + token[0].length;
  }
  literal(data.source.length);
  if (oversize) issues.add('The expanded paragraph exceeds 16,000 characters.');
  return {text: runs.join(''), styles, issues: [...issues]};
}

export function refreshDataText(block: TextBlock, tables: Tables, previewRow?: number) {
  if (!block.dataText) return false;
  if (previewRow !== undefined) {
    for (const field of block.dataText.fields)
      if (field.kind === 'record') recordPreviews.set(field, previewRow);
  }
  const {text, styles} = resolveDataText(block.dataText, tables);
  if (text === block.text && JSON.stringify(styles) === JSON.stringify(block.styles ?? [])) return false;
  block.text = text;
  block.styles = styles;
  return true;
}

export function pruneDataFields(block: TextBlock) {
  if (!block.dataText) return;
  if (!dataTokens(block.dataText.source).length) delete block.dataText;
  else block.dataText.fields = referencedDataFields(block.dataText);
}

export function referencedDataFields(data: DataText) {
  const ids = new Set(dataTokens(data.source).map(token => Number(token[1])));
  return data.fields.filter(field => ids.has(field.id));
}

export function expandDataSelection(data: DataText, start: number, end: number) {
  for (const token of dataTokens(data.source)) {
    const until = token.index + token[0].length;
    if (token.index < end && until > start) {
      start = Math.min(start, token.index);
      end = Math.max(end, until);
    }
  }
  return {start, end};
}
