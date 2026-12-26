import {describe, expect, it} from 'vitest';
import {recordPreviews} from './page-preview.js';
import type {ScenePage} from './scene-model.js';
import type {Table} from './table-model.js';

describe('record previews', () => {
  it('keeps the selected record by key when rows move and falls back when the record is removed', () => {
    const page: ScenePage = {id: 'dispatch', name: 'Dispatch', width: 612, height: 792, items: [],
      repeatFor: {tableId: 'records', keyColumn: 'key'}};
    const records: Table = {name: 'Records', columns: [{id: 'key', label: 'Key', weight: 1, align: 'left'}],
      rows: [['Alpha'], ['Beta'], ['Gamma']], fontSize: 10, padding: 4, rowHeight: 18,
      headerFill: '#14213d', headerText: '#ffffff'};
    const report = {tables: {records}};
    const previews = recordPreviews();

    previews.select(report, page, {row: 1, key: 'Beta'});
    records.rows = [['Gamma'], ['Alpha'], ['Beta']];
    expect(previews.selected(report, page)).toEqual({row: 2, key: 'Beta'});
    expect(previews.row(report, page)).toBe(2);

    records.rows.pop();
    expect(previews.selected(report, page)).toEqual({row: 0, key: 'Gamma'});
    previews.select(report, page, {row: 0, key: 'Gamma'});
    expect(previews.size).toBe(0);
  });
});
