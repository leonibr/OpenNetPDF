import {describe, expect, it, vi} from 'vitest';
import {paragraphEditorCommands, type DataFieldConnection} from './paragraph-commands.js';
import {initializeProject} from './project-state.js';
import type {SceneLayer} from './scene-model.js';
import type {Table} from './table-model.js';

describe('paragraph data fields', () => {
  it('rejects a field edit when the paragraph changed after the dialog opened', () => {
    const entry: SceneLayer = {id: 'heading', kind: 'paragraph', name: 'Heading', commands: [],
      x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0,
      textBlock: {text: 'Before', x: 30, baseline: 50, width: 180, height: 70, font: 0, size: 18, leading: 22}};
    const values: Table = {name: 'Values', columns: [{id: 'key', label: 'Name', weight: 1, align: 'left'},
      {id: 'amount', label: 'Amount', weight: 1, align: 'right'}], rows: [['Total', '42']],
      fontSize: 11, padding: 4, rowHeight: 18, headerFill: '#14213d', headerText: '#ffffff'};
    const report = initializeProject({title: 'Report', tables: {values},
      pages: [{id: 'page-1', name: 'Page 1', width: 612, height: 792, items: [entry]}]});
    const state = {report, owner: report.pages[0], selection: [entry], revision: 0, blocked: false, inDefinition: false};
    const openField = vi.fn<(connection: DataFieldConnection) => void>(), change = vi.fn();
    const noop = () => {};
    const commands = paragraphEditorCommands({
      current: () => state, layer: () => entry, screen: () => null, layerHeight: () => 792,
      refresh: noop, change, recordRow: () => 0, openField, openTable: noop, openPageEditor: noop,
      showStyles: noop, saveStyle: noop, flow: noop, focusCanvas: noop, feedback: noop
    });
    commands.edit(entry.id, {type: 'insert-field', selection: {start: 0, end: 6}});
    const dialog = openField.mock.calls[0][0];
    state.revision++;
    expect(() => dialog.apply({tableId: 'values', valueColumn: 'amount', labelColumn: 'key', rowLabel: 'Total', kind: 'cell'}))
      .toThrow('The selected frame changed. Reopen the data field.');
    expect(entry.textBlock?.text).toBe('Before');
    expect(change).not.toHaveBeenCalled();
  });
});
