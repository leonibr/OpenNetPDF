import {describe, expect, it} from 'vitest';
import {tableHighlightMatcher} from './table-highlights.js';
import type {Table} from './table-model.js';
import {copyPrintedTable, printTableRows, tableGroupSubtotals} from './table-print-view.js';
import {validTables} from './tables.js';

const id = (n: number) => '00000000-0000-4000-8000-' + String(n).padStart(12, '0');

function table(): Table {
  return {
    name: 'Readings',
    columns: [
      {id: id(1), label: 'Group', weight: 1, align: 'left'},
      {id: id(2), label: 'Value', weight: 1, align: 'right'}
    ],
    rows: [['A', '0.2'], ['B', '1,000.5'], ['A', '0.1'], ['B', 'n/a']],
    printView: {
      sort: {columnId: id(2), kind: 'number', direction: 'ascending'},
      group: {columnId: id(1), subtotals: [id(2)]}
    },
    fontSize: 10, padding: 7, rowHeight: 24, headerFill: '#192b55', headerText: '#ffffff'
  };
}

describe('Table print views', () => {
  it('sorts decimals before grouping, calculates exact sums, and reports invalid subtotal cells', () => {
    const report = table();
    const rows = printTableRows(report);
    expect(rows).toEqual([['A', '0.1'], ['A', '0.2'], ['B', '1,000.5'], ['B', 'n/a']]);
    const {values, invalid} = tableGroupSubtotals(report, rows);
    expect(values.get('A')?.get(1)).toBe('0.3');
    expect(values.get('B')?.get(1)).toBeNull();
    expect(invalid).toEqual([{row: report.rows[3], index: 1}]);
    expect(report.rows[0]).toEqual(['A', '0.2']);
  });

  it('drops partial group subtotals when copying a slice without changing the source view', () => {
    const report = table();
    const copy = copyPrintedTable(report, {first: 1, end: 3});
    expect(copy.rows).toEqual([['A', '0.2'], ['B', '1,000.5']]);
    expect(copy.printView?.group?.subtotals).toBeUndefined();
    expect(report.printView?.group?.subtotals).toEqual([id(2)]);
  });

  it('keeps rule precedence and accepts legacy columns awaiting identifiers', () => {
    const report = table();
    report.highlights = [
      {when: {columnId: id(2), operator: 'at-least', value: '0.2'}, target: 'cell', columnId: id(2), ink: '#112233'},
      {when: {columnId: id(1), operator: 'equals', value: 'A'}, target: 'row', fill: '#abcdef'}
    ];
    expect(tableHighlightMatcher(report)?.(['A', '0.2'])).toEqual([
      {fill: '#abcdef', ink: undefined}, {ink: '#112233', fill: undefined}
    ]);
    expect(validTables({legacy: {...report, columns: report.columns.map(({id, ...column}) => column)}})).toBe(true);
    expect(validTables({invalid: {...report, columns: [report.columns[0], report.columns[0]]}})).toBe(false);
  });
});
