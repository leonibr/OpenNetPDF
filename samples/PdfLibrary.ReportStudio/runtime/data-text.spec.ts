import {describe, expect, it} from 'vitest';
import {expandDataSelection, readDataField, resolveDataText, sourceOffsetAtBreak} from './data-text';
import type {DataText} from './data-text';
import {formatFieldValue} from './field-format';

const tableId = '10000000-0000-0000-0000-000000000000';
const labelColumn = '20000000-0000-0000-0000-000000000000';
const valueColumn = '30000000-0000-0000-0000-000000000000';
const subtractColumn = '40000000-0000-0000-0000-000000000000';
const table = {
  columns: [{id: labelColumn}, {id: valueColumn}, {id: subtractColumn}],
  rows: [['North', '15', '9'], ['South', '8', '9'], ['West', '12', '8']]
};

describe('Data-bound text', () => {
  it('formats decimal strings without losing precision', () => {
    expect(formatFieldValue('9007199254740993', {kind: 'decimal', locale: 'en-US', decimals: 0}))
      .toEqual({text: '9,007,199,254,740,993'});
  });

  it('totals differences within a record window and floors negative rows at zero', () => {
    const result = readDataField({id: 1, kind: 'sum', tableId, valueColumn, subtractColumn,
      firstRow: 2, rowLimit: 2, floorAtZero: true, factor: .5}, table);
    expect(result).toEqual({text: '2'});
  });

  it('rejects a sum that mixes a blank value with a populated comparison cell', () => {
    const source = {...table, rows: [['North', '', '9']]};
    expect(readDataField({id: 1, kind: 'sum', tableId, valueColumn, subtractColumn}, source))
      .toEqual({issue: 'Each selected row needs numeric values or blank cells in both columns.'});
  });

  it('preserves the token style and keeps a field intact across a frame break', () => {
    const data: DataText = {source: 'Site {{1}} open', fields: [{id: 1, kind: 'record', tableId, valueColumn: labelColumn}],
      styles: [{start: 5, end: 10, font: 1}]};
    const tables = {[tableId]: table};
    expect(resolveDataText(data, tables)).toEqual({text: 'Site North open', styles: [{start: 5, end: 10, font: 1}], issues: []});
    expect(sourceOffsetAtBreak(data, tables, 7)).toBe(5);
    expect(expandDataSelection(data, 7, 8)).toEqual({start: 5, end: 10});
  });
});
