import {describe, expect, it} from 'vitest';
import {initializeProject, projectHistory, projectPageIndex, snapshotProject} from './project-state.js';

const oldProject = () => ({title: 'Report', pages: [{name: 'Cover', width: 612, height: 792, items: []}]});
const cover = {pageIndex: 0, activeMasterId: null, activeGuideId: null, graphicTrail: [], groupTrail: []};

describe('project state', () => {
  it('initializes legacy projects and keeps assigned page IDs on later loads', () => {
    const project = initializeProject(oldProject());
    const [page] = project.pages;
    expect(page.id).toMatch(/^[0-9a-f-]{36}$/);
    expect(initializeProject(project).pages[0].id).toBe(page.id);
    expect(project.firstPageNumber).toBe(1);
    expect(project.paragraphStyles.length).toBeGreaterThan(0);
    expect(projectPageIndex(project, NaN)).toBe(0);
    expect(projectPageIndex(project, 39)).toBe(0);
  });

  it('restores isolated snapshots and drops redo after a new edit', () => {
    const project = initializeProject(oldProject());
    const history = projectHistory();
    history.record(snapshotProject(project, {...cover, activeGuideId: 'guide'}, new Set(['layer'])));
    project.title = 'Edited';
    const capture = () => snapshotProject(project, cover, new Set());
    const original = history.restore('undo', capture);
    expect(original?.scene.title).toBe('Report');
    expect(original?.activeGuideId).toBe('guide');
    expect(original?.selection).toEqual(['layer']);
    expect(history.canUndo).toBe(false);
    expect(history.canRedo).toBe(true);
    expect(history.restore('redo', () => original!)?.scene.title).toBe('Edited');

    history.restore('undo', capture);
    history.record(capture());
    expect(history.canRedo).toBe(false);
    expect(history.restore('redo', capture)).toBeUndefined();
  });

  it('retains the latest 35 edits in the undo stack', () => {
    const project = initializeProject(oldProject());
    const history = projectHistory();
    for (let edit = 0; edit < 38; edit++) {
      project.title = String(edit);
      history.record(snapshotProject(project, cover, new Set()));
    }
    expect(history.undoSnapshots).toHaveLength(35);
    expect(history.undoSnapshots[0].scene.title).toBe('3');
  });
});
