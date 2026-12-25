import {describe, expect, it} from 'vitest';
import {newTable} from './data-values.js';
import {repeatedOutput, validPageRepeat} from './repeat-pages.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import type {TemplateInput} from './template-data.js';

describe('repeating pages', () => {
  it('keeps the original data row and self link when records are filtered and sorted', () => {
    const tableId = crypto.randomUUID();
    const table = newTable('Stations', 3, 0);
    const [key, capacity, status] = table.columns;
    table.rows = [['Low', '2', 'Ready'], ['Inactive', '100', 'Pending'], ['High', '10', 'Ready']];
    const templateInputs: TemplateInput[] = [{tableId, key: 'stations', mode: 'dataset',
      columns: [{id: key.id, key: 'station'}, {id: capacity.id, key: 'capacity'}, {id: status.id, key: 'status'}]}];
    const pageId = crypto.randomUUID();
    const link: SceneLayer = {id: crypto.randomUUID(), kind: 'link', name: 'This page',
      x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [],
      link: {x: 0, y: 0, width: 80, height: 16, target: pageId}};
    const page: ScenePage = {id: pageId, name: 'Station', width: 612, height: 792, items: [link],
      repeatFor: {tableId, keyColumn: key.id, view: {
        filter: {columnId: status.id, operator: 'equals', value: 'Ready'},
        sort: {columnId: capacity.id, kind: 'number', direction: 'descending'}
      }}};
    const source = {pages: [page], tables: {[tableId]: table}, templateInputs};
    const output = repeatedOutput(source);
    expect(output.pages.map(record => record.name)).toEqual(['Station · High', 'Station · Low']);
    expect(output.pages.map(record => record.repeatRecord?.row)).toEqual([2, 0]);
    expect(output.pages[0].id).toBe(pageId);
    expect(output.pages[1].id).not.toBe(pageId);
    for (const record of output.pages) {
      expect(record.repeatRecord?.pageId).toBe(pageId);
      expect(record.items[0].link?.target).toBe(record.id);
    }
    expect(source.pages[0].repeatFor).toBeDefined();
    expect(link.link?.target).toBe(pageId);
  });

  it('rejects grouped print views for record pages', () => {
    const tableId = crypto.randomUUID(), keyColumn = crypto.randomUUID();
    expect(validPageRepeat({tableId, keyColumn})).toBe(true);
    expect(validPageRepeat({tableId, keyColumn, view: {group: {columnId: keyColumn}}})).toBe(false);
  });
});
