import {describe, expect, it, vi} from 'vitest';
import {readProjectFile, validScene} from './project-validation.js';

const page = (items: unknown[] = []) => ({name: 'Cover', width: 612, height: 792, items});
const project = (items: unknown[] = []) => ({title: 'Saved report', pages: [page(items)]});
const layer = (commands: unknown[]) => ({id: crypto.randomUUID(), name: 'Mark', kind: 'shape',
  x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands});

describe('project loading', () => {
  it('opens legacy projects with no page IDs or optional collections', async () => {
    const saved = project([layer([{op: 'fill', values: []}])]);
    const file = new File([JSON.stringify(saved)], 'legacy.folio.json');
    expect(await readProjectFile({file})).toEqual(saved);
  });

  it('uses the same validation for a bundle and a standalone project', async () => {
    const saved = project([layer([null])]);
    const file = new File([JSON.stringify(saved)], 'invalid.folio.json');
    const bundle = new File([], 'invalid.folio.zip');
    const readBundle = vi.fn(async () => saved);

    expect(validScene(saved)).toBe(false);
    await expect(readProjectFile({file})).rejects.toThrow('This is not a valid Folio project.');
    await expect(readProjectFile({file: bundle, readBundle})).rejects.toThrow('This is not a valid Folio project.');
    expect(readBundle).toHaveBeenCalledOnce();
  });

  it('rejects malformed drawing commands nested inside a group', () => {
    const valid = {op: 'move', values: [0, 1]};
    const group = {...layer([]), kind: 'group', children: [layer([valid])]};
    expect(validScene(project([group]))).toBe(true);
    group.children[0].commands.push({op: 'line', values: [0, '1']});
    expect(validScene(project([group]))).toBe(false);
  });
});
