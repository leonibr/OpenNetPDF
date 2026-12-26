import {describe, expect, it} from 'vitest';
import {importReportPages} from './page-import.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

type Report = Parameters<typeof importReportPages>[0];

function report(pages: ScenePage[]): Report {
  return {pages, masters: [], graphics: [], tables: {}, images: {}, imageNames: {}, stories: {},
    storyStyles: {}, fonts: [], paragraphStyles: []};
}

function page(id: string, items: SceneLayer[]): ScenePage {
  return {id, name: id, width: 612, height: 792, items};
}

function layer(id: string, properties: Partial<SceneLayer>): SceneLayer {
  return {id, kind: 'group', name: id, x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: [], ...properties};
}

describe('page import', () => {
  const source = report([
    page('opening', [layer('canopy', {figure: {type: 'canopy', labels: [], columns: [], data: [], linked: true, leafTrialId: 'trial'}})]),
    page('results', [
      layer('measurements', {figure: {type: 'leaf-results', labels: [], columns: [], data: [], linked: true, leafTrialId: 'trial', leafResultsId: 'results'}}),
      layer('specimen', {leafSpecimen: {bay: 0, lengthCm: 10, scorches: 2, resultsSource: 'results'}}),
      layer('back', {link: {x: 0, y: 0, width: 48, height: 12, target: 'opening'}})
    ])
  ]);

  it('rekeys linked sample objects and internal navigation without changing the source', () => {
    const original = structuredClone(source);
    const imported = importReportPages(report([]), source, new Set([0, 1]), 0);
    const canopy = imported.pages[0].items[0].figure;
    const [measurements, specimen, back] = imported.pages[1].items;
    expect(canopy?.linked).toBe(true);
    expect(canopy?.leafTrialId).not.toBe('trial');
    expect(measurements.figure?.leafTrialId).toBe(canopy?.leafTrialId);
    expect(measurements.figure?.leafResultsId).not.toBe('results');
    expect(specimen.leafSpecimen?.resultsSource).toBe(measurements.figure?.leafResultsId);
    expect(imported.pages[0].id).not.toBe('opening');
    expect(back.link?.target).toBe(imported.pages[0].id);
    expect(source).toEqual(original);
  });

  it('clears links to omitted pages and detaches an incomplete sample trial', () => {
    const imported = importReportPages(report([]), source, new Set([1]), 0);
    const [measurements, , back] = imported.pages[0].items;
    expect(measurements.figure?.linked).toBe(false);
    expect(measurements.figure?.leafTrialId).toBeUndefined();
    expect(back.link?.target).toBeNull();
    expect(source.pages[1].items[0].figure?.leafTrialId).toBe('trial');
  });
});
