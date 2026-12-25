import {describe, expect, it, vi} from 'vitest';
import {initializeProject, snapshotProject} from './project-state.js';
import {projectVersions} from './project-versions.js';

describe('restoring project versions', () => {
  it('preserves edits made while the recovery copy is being saved', async () => {
    const scene = initializeProject({title: 'Current', pages: [{id: 'cover', name: 'Cover', width: 612, height: 792, items: []}]});
    const location = {pageIndex: 0, activeGuideId: null, activeMasterId: null, graphicTrail: [], groupTrail: []};
    const state = {scene, id: 'project', pageIndex: 0, revision: 0, recordPreview: false};
    let finishSave!: () => void;
    const pending = new Promise<void>(resolve => { finishSave = resolve; });
    const save = vi.fn<typeof import('./drafts.js').saveVersion>().mockReturnValue(pending);
    const replace = vi.fn(), commit = vi.fn();
    const request = projectVersions({
      current: () => state,
      snapshot: () => snapshotProject(scene, location, new Set()),
      replace, commit,
      settled: async () => {},
      thumbnail: () => document.createElementNS('http://www.w3.org/2000/svg', 'svg'),
      download: () => {}
    }, save);
    const saved = {details: {id: 'old', projectId: state.id, name: 'Approved', updated: 0},
      scene: {...scene, title: 'Old'}};
    const result = request.restore(saved, () => true);
    scene.title = 'Latest edit';
    state.revision++;
    finishSave();

    await expect(result).rejects.toThrow('The project was edited while the recovery copy was being saved.');
    expect(save.mock.calls[0][1].title).toBe('Current');
    expect(scene.title).toBe('Latest edit');
    expect(replace).not.toHaveBeenCalled();
    expect(commit).not.toHaveBeenCalled();
  });
});
