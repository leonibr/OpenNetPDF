import {describe, expect, it} from 'vitest';
import {initializeProject} from './project-state.js';
import {templateImageDraft} from './template-project.js';

describe('template trial staging', () => {
  it('discards a trial whose source changed while its data was being prepared', async () => {
    const report = initializeProject({title: 'Report', templateColorInputs: {'#223344': 'accent'},
      pages: [{name: 'Cover', width: 612, height: 792, items: []}]});
    let isCurrent = true;
    const draft = templateImageDraft(report, {definitions: [], tables: {}, imageKeys: {}, colorValues: {accent: '#aabbcc'}},
      () => isCurrent);
    isCurrent = false;
    await expect(draft).rejects.toThrow('The report changed. Reopen Template data.');
    expect(report.colorOverrides).toBeUndefined();
  });
});
