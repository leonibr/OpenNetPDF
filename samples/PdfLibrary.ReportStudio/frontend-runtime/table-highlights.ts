import {validPageId} from './navigation.js';
import {cellMatcher, validCellCondition, type CellCondition} from './table-print-view.js';

type CellPaint = {fill?: string; ink?: string};
export type HighlightRule = CellPaint & {when: CellCondition} & (
  {target: 'row'; columnId?: undefined} | {target: 'cell'; columnId: string}
);
type HighlightSource = {columns: {id: string}[]; highlights?: HighlightRule[]};

export const maxTableHighlights = 8;
const color = (value: unknown) => typeof value === 'string' && /^#[0-9a-f]{6}$/i.test(value);

export function validTableHighlights(rules: unknown): rules is HighlightRule[] | undefined {
  return rules === undefined || (Array.isArray(rules) && rules.length <= maxTableHighlights && rules.every(rule =>
    rule && validCellCondition(rule.when) && (rule.target === 'row' && rule.columnId === undefined
      || rule.target === 'cell' && validPageId(rule.columnId))
    && (rule.fill === undefined || color(rule.fill)) && (rule.ink === undefined || color(rule.ink))
    && (rule.fill || rule.ink)));
}

export function tableHighlightIssue(table: HighlightSource) {
  const ids = new Set(table.columns.map(column => column.id));
  const index = table.highlights?.findIndex(rule => !ids.has(rule.when.columnId)
    || (rule.target === 'cell' && !ids.has(rule.columnId))) ?? -1;
  return index === -1 ? null : 'A column used by table highlight ' + (index + 1) + ' is unavailable.';
}

export function tableHighlightMatcher(table: HighlightSource) {
  if (!table.highlights?.length) return null;
  const indexes = new Map(table.columns.map((column, index) => [column.id, index]));
  const rules = table.highlights.flatMap(rule => {
    const source = indexes.get(rule.when.columnId);
    const target = rule.target === 'row' ? null : indexes.get(rule.columnId);
    return source === undefined || target === undefined ? [] :
      [{source, target, matches: cellMatcher(rule.when), paint: {fill: rule.fill, ink: rule.ink}}];
  });

  return (row: string[]) => {
    const styles: (CellPaint | undefined)[] = [];
    for (const {source, target, matches, paint} of rules) {
      if (!matches(row[source])) continue;
      if (target === null) {
        for (let index = 0; index < row.length; index++) styles[index] ??= paint;
      } else styles[target] ??= paint;
    }
    return styles;
  };
}
