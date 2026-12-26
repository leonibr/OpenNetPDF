import {describe, expect, it} from 'vitest';
import {parseCsv} from './csv.js';
import {parseTsv} from './data-values.js';
import {evaluateTableCalculations, tableSourceClosure} from './table-calculations.js';

describe('table data', () => {
  it('preserves quoted CSV cells and spreadsheet paste positions', () => {
    expect(parseCsv('\ufeffName,Note\r\nSage,"Line one\r\n""Line two"""\r\n'))
      .toEqual([['Name', 'Note'], ['Sage', 'Line one\n"Line two"']]);
    expect(parseTsv('Name\tNote\r\nSage\t\r\n')).toEqual([['Name', 'Note'], ['Sage', '']]);
    expect(() => parseCsv('Name,Note\nSage')).toThrow('same number of columns');
  });

  it('resolves cross-table calculations and rounds numeric ties to even', () => {
    const lookup = {kind: 'lookup', tableId: 'measurements', labelColumn: 'name', keyColumn: 'key', valueColumn: 'value'} as const;
    const ratio = {kind: 'ratio', numerator: 'reading', denominator: 'units', factor: 1, precision: 0} as const;
    const tables = {
      report: {
        columns: [
          {id: 'name', label: 'Name'},
          {id: 'units', label: 'Units'},
          {id: 'reading', label: 'Reading', calculation: lookup},
          {id: 'ratio', label: 'Ratio', calculation: ratio},
        ],
        rows: [['Sage', '2', '', ''], ['Mint', '2', '', '']],
      },
      measurements: {
        columns: [{id: 'key', label: 'Key'}, {id: 'value', label: 'Value'}],
        rows: [['Sage', '5'], ['Mint', '7']],
      },
    };
    expect(tableSourceClosure(['report'], tables)).toEqual(new Set(['report', 'measurements']));
    expect(evaluateTableCalculations(tables).get('report')).toEqual({
      rows: [['Sage', '2', '5', '2'], ['Mint', '2', '7', '4']],
      issues: [],
    });
    expect(tables.report.rows[0]).toEqual(['Sage', '2', '', '']);
  });
});
