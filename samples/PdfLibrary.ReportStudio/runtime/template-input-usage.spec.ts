import {describe, expect, it} from 'vitest';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {templateInputUsage} from './template-input-usage.js';

function layer(id: string, extra: Partial<SceneLayer> = {}): SceneLayer {
  return {id, name: id, kind: 'shape', commands: [], x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, ...extra};
}

describe('Template input usage', () => {
  it('finds transitive table sources and targets the locked group containing a bound table', () => {
    const table = layer('Results', {
      kind: 'table', tableFrame: {tableId: 'results', order: 0, x: 0, y: 0, width: 480, height: 400}
    });
    const group = layer('Locked group', {kind: 'group', locked: true, children: [table]});
    const page: ScenePage = {id: 'cover', name: 'Cover', width: 612, height: 792, items: [group]};
    const report = {
      pages: [page], masters: [], graphics: [],
      tables: {
        results: {name: 'Results', columns: [{
          id: 'result', label: 'Result',
          calculation: {kind: 'median', tableId: 'samples', labelColumn: 'key', precision: 1} as const
        }], rows: [['']]},
        samples: {name: 'Samples', columns: [{id: 'sample', label: 'Sample'}], rows: [['42']]}
      }
    };
    const {byTable, targets} = templateInputUsage(report);
    expect(byTable.get('results')).toEqual([{id: 1, label: 'Results', location: '1 · Cover', roles: ['Table']}]);
    expect(byTable.get('samples')).toEqual([{id: 1, label: 'Results', location: '1 · Cover', roles: ['Calculated table']}]);
    expect(targets.get(1)).toEqual({owner: page, entry: group, trail: []});
  });

  it('distinguishes page visibility and record repetition for the same input', () => {
    const page: ScenePage = {
      id: 'records', name: 'Records', width: 612, height: 792, items: [],
      visibilityRule: {tableId: 'rows', columnId: 'shown', operator: 'filled'},
      repeatFor: {tableId: 'rows', keyColumn: 'shown'}
    };
    const report = {pages: [page], masters: [], graphics: [],
      tables: {rows: {name: 'Rows', columns: [{id: 'shown', label: 'Shown'}], rows: [['yes']]}}};
    const {byTable, targets} = templateInputUsage(report);
    expect(byTable.get('rows')).toEqual([{id: 1, label: 'Records', location: '1 · Records', roles: ['Page visibility', 'Repeating page']}]);
    expect(targets.get(1)).toEqual({owner: page});
  });
});
