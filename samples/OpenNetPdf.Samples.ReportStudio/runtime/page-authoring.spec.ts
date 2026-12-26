import {expect, it, vi} from 'vitest';
import {organizePages} from './page-authoring.js';
import {initializeProject} from './project-state.js';

function editing() {
  const report = initializeProject({title: 'Report', pages: ['Opening', 'Appendix'].map(name =>
    ({name, width: 612, height: 792, items: []}))});
  let pageIndex = 0;
  const commit = vi.fn((edit: () => number) => { pageIndex = edit(); });
  const reject = vi.fn();
  const current = () => ({report, pageIndex});
  const organizer = organizePages({current, commit, reject, thumbnail: () => {
    throw Error('The test does not render thumbnails.');
  }});
  return {organizer, current, commit, reject};
}

it('rejects duplicate pages and preserves the active page when applying a valid order', () => {
  const {organizer, current, commit, reject} = editing();
  const [opening, appendix] = organizer.pages;
  organizer.apply([opening, opening], false);
  expect(reject).toHaveBeenCalledOnce();
  expect(commit).not.toHaveBeenCalled();
  expect(current().report.pages).toEqual([opening, appendix]);

  organizer.apply([appendix, opening], false);
  expect(commit).toHaveBeenCalledOnce();
  expect(current().report.pages).toEqual([appendix, opening]);
  expect(current().pageIndex).toBe(1);
});

it('rejects a stale organizer session after another change reorders the live report', () => {
  const {organizer, current, commit, reject} = editing();
  const [opening, appendix] = organizer.pages;
  current().report.pages.reverse();

  organizer.apply([opening, appendix], true);
  expect(reject).toHaveBeenCalledOnce();
  expect(commit).not.toHaveBeenCalled();
  expect(current().report.pages).toEqual([appendix, opening]);
});
