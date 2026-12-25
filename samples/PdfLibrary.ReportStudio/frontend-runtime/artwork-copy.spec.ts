import {describe, expect, it} from 'vitest';
import {copyArtwork, prepareArtworkFonts, prepareArtworkPaste} from './artwork-copy.js';
import {newTable} from './data-values.js';
import {builtInCount} from './fonts.js';
import type {SceneLayer} from './scene-model.js';

function resourceSet() {
  return {images: {}, imageNames: {}, tables: {}, fonts: [], graphics: [], paragraphStyles: []};
}

function layer(details: Partial<SceneLayer>): SceneLayer {
  return {id: crypto.randomUUID(), name: 'Artwork', kind: 'shape',
    x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [], ...details};
}

describe('artwork clipboard', () => {
  it('keeps current-record photos available and remaps keys that collide in another report', () => {
    const key = 'upload-' + crypto.randomUUID(), other = 'upload-' + crypto.randomUUID();
    const tableId = crypto.randomUUID();
    const table = newTable('Record photos', 1, 0);
    const columnId = table.columns[0].id;
    table.rows = [[key], [other]];
    const entry = layer({kind: 'image', recordPhoto: {tableId, columnId},
      commands: [{op: 'image', values: [0, 0, 10, 20], text: key}]});
    const source = {...resourceSet(), tables: {[tableId]: table}, images: {[key]: 'source image', [other]: 'next record image'},
      imageNames: {[key]: 'First image', [other]: 'Second image'}};
    const destination = {...resourceSet(), images: {[key]: 'different destination image'}};
    const clipboard = copyArtwork([entry], source, 'source-report');
    const fonts = prepareArtworkFonts(clipboard.items, clipboard.resources, destination.fonts);
    const plan = prepareArtworkPaste(clipboard.items, clipboard.resources, destination, fonts, false, [{x: 6, y: 8}]);

    const pasted = plan.added[0];
    const newKey = pasted.commands[0].text!;
    const newTableId = pasted.recordPhoto!.tableId;
    expect(newKey).not.toBe(key);
    expect(newTableId).not.toBe(tableId);
    expect(plan.tables[newTableId].rows).toEqual([[newKey], [other]]);
    expect(plan.images).toMatchObject({[key]: 'different destination image', [newKey]: 'source image', [other]: 'next record image'});
    expect(plan.imageNames[newKey]).toBe('First image');
    expect(source.tables[tableId].rows).toEqual([[key], [other]]);
    expect(Object.keys(destination.tables)).toEqual([]);
    expect(clipboard.items[0].commands[0].text).toBe(key);
  });

  it('imports a different font with the same ID under a fresh ID and remaps the pasted text', () => {
    const id = crypto.randomUUID();
    const sourceFont = {id, name: 'Source', data: 'source font'};
    const destinationFont = {id, name: 'Destination', data: 'destination font'};
    const source = {...resourceSet(), fonts: [sourceFont]};
    const destination = {...resourceSet(), fonts: [destinationFont]};
    const entry = layer({kind: 'text', commands: [{op: 'text', values: [builtInCount, 0, 0, 12, 24], text: 'Test'}]});
    const fonts = prepareArtworkFonts([entry], source, destination.fonts);
    const plan = prepareArtworkPaste([entry], source, destination, fonts, false, [{x: 0, y: 0}]);

    expect(plan.fonts[0]).toEqual(destinationFont);
    expect(plan.fonts[1].id).not.toBe(id);
    expect(plan.fonts[1].data).toBe(sourceFont.data);
    expect(plan.added[0].commands[0].values[0]).toBe(builtInCount + 1);
    expect(entry.commands[0].values[0]).toBe(builtInCount);
  });
});
