import {beforeAll, expect, it, vi} from 'vitest';
import {findDocuments, findMatches} from './find-text.js';
import {loadFontMetrics} from './fonts.js';
import {initializeProject} from './project-state.js';
import type {SceneLayer, TextBlock} from './scene-model.js';
import {newItem} from './scene.js';
import {editableLine, planTextReplacement} from './text-replacement.js';

beforeAll(async () => {
  const metrics = {ascent: 800, descent: -200, advances: Array<number>(95).fill(500), extended: {233: 500}};
  vi.stubGlobal('fetch', vi.fn(async () => Response.json(Array(4).fill(metrics))));
  try { await loadFontMetrics(); }
  finally { vi.unstubAllGlobals(); }
});

function paragraph(text: string, styles?: TextBlock['styles']): SceneLayer & {textBlock: TextBlock} {
  return {...newItem('paragraph', text.slice(0, 100), []),
    textBlock: {text, x: 36, baseline: 48, width: 180, height: 12, size: 12, leading: 16, font: 0, styles}};
}

function search(items: SceneLayer[], query: string) {
  const report = initializeProject({title: 'Report', pages: [{name: 'Page', width: 612, height: 792, items}]});
  const documents = findDocuments(report, {editableLine, resolveLinked: data => ({text: data.source}), spanFor: () => null});
  return {report, matches: findMatches(documents, query, {matchCase: true, wholeWords: false})};
}

it('leaves all paragraphs unchanged if any replacement exceeds the text limit', () => {
  const first = paragraph('x specimen');
  const original = 'a'.repeat(15_999) + 'x';
  const second = paragraph(original);
  const {report, matches} = search([first, second], 'x');

  expect(matches).toHaveLength(2);
  expect(() => planTextReplacement(report, matches, 'two')).toThrow('would exceed');
  expect(first.textBlock.text).toBe('x specimen');
  expect(second.textBlock.text).toBe(original);
});

it('keeps styles aligned when a replacement combines with an adjoining character', () => {
  const frame = paragraph('eX Z', [{start: 3, end: 4, font: 1}]);
  const {report, matches} = search([frame], 'X');
  const plan = planTextReplacement(report, matches, '\u0301');

  expect(plan.count).toBe(1);
  expect(plan.apply()).toHaveLength(1);
  expect(frame.textBlock.text).toBe('é Z');
  expect(frame.textBlock.styles).toEqual([{start: 2, end: 3, font: 1}]);
});
