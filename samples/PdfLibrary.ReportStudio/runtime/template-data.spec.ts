import {describe, expect, it} from 'vitest';
import {applyTemplateColors, bindTemplateData, describeTemplateData, readTemplateInput, type TemplateReport} from './template-data.js';

const id = (number: number) => '00000000-0000-4000-8000-' + String(number).padStart(12, '0');

function report(): TemplateReport {
  return {
    title: 'Template contract',
    tables: {
      [id(1)]: {
        name: 'Readings',
        columns: [
          {id: id(2), label: 'Station'},
          {id: id(3), label: 'Level'},
          {id: id(4), label: 'Calculated', calculation: {kind: 'ratio'}}
        ],
        rows: [['North', '12', '']]
      },
      [id(5)]: {name: 'Labels', columns: [{id: id(6), label: 'Row'}, {id: id(7), label: 'Headline'}],
        rows: [['Fixed row', 'July report']]}
    },
    templateInputs: [
      {tableId: id(1), key: 'readings', mode: 'dataset', columns: [{id: id(3), key: 'level'}, {id: id(2), key: 'station'}]},
      {tableId: id(5), key: 'labels', mode: 'values', columns: [{id: id(7), key: 'headline'}]}
    ],
    templateColorInputs: {'#223344': 'accent'}
  };
}

describe('Template data contract', () => {
  it('round-trips generated samples by stable column IDs and preserves fixed labels and calculated cells', () => {
    const source = report();
    const {sample} = describeTemplateData(source);
    expect(sample).toEqual({
      datasets: {readings: [{station: 'North', level: '12'}]},
      values: {labels: {headline: 'July report'}},
      colors: {accent: null}
    });
    expect(bindTemplateData(source, sample)).toEqual({[id(1)]: [['North', '12', '']], [id(5)]: [['Fixed row', 'July report']]});
  });

  it('validates every section before returning updates and resets only the named palette entry', () => {
    const source = report();
    const {sample} = describeTemplateData(source);
    source.colorOverrides = {'#445566': '#004400'};
    expect(() => bindTemplateData(source, {...sample, datasets: {readings: [{station: 'North', level: Infinity}]}}))
      .toThrow('must be text, a number, or null');
    expect(source.tables[id(1)].rows).toEqual([['North', '12', '']]);
    expect(() => bindTemplateData(source, {...sample, colors: {typo: '#AABBCC'}})).toThrow('missing “accent”');
    expect(bindTemplateData(source, {...sample, colors: {accent: '#AABBCC'}})[id(1)]).toHaveLength(1);
    applyTemplateColors(source, {accent: '#AABBCC'});
    expect(source.colorOverrides).toEqual({'#223344': '#aabbcc', '#445566': '#004400'});
    applyTemplateColors(source, {accent: null});
    expect(source.colorOverrides).toEqual({'#445566': '#004400'});
  });

  it('returns the validated color and photo values alongside the table updates', () => {
    const source = report();
    source.pages = [{name: 'Cover', items: [{id: 'photo', kind: 'image', name: 'Cover photo',
      templateImage: 'coverPhoto', commands: [{op: 'image', text: 'wind', values: [0, 0, 30, 30]}]}]}];
    const {sample} = describeTemplateData(source);
    const photo = {asset: 'wind'};
    const parsed = readTemplateInput(source, {...sample, images: {coverPhoto: photo}, colors: {accent: '#ABCDEF'}});
    expect(parsed.updates[id(1)]).toEqual([['North', '12', '']]);
    expect(parsed.imageValues).toEqual({coverPhoto: photo});
    expect(parsed.colorValues).toEqual({accent: '#ABCDEF'});
  });

});
