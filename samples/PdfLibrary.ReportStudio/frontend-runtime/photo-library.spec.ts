import {expect, it, vi} from 'vitest';
import {openImageLibrary} from './photo-library.js';
import {initializeProject} from './project-state.js';
import {cmd, newItem} from './scene.js';

it('leaves report images and the newer photo untouched when an open replacement becomes stale', () => {
  const image = cmd('image', [20, 30, 100, 150], 'crops');
  const layer = newItem('image', 'Greenhouse crops', [image]);
  const report = initializeProject({title: 'Report', pages: [{name: 'Page', width: 612, height: 792, items: [layer]}]});
  const [page] = report.pages;
  const change = vi.fn();
  const library = openImageLibrary({
    location: () => ({report, container: page, layers: page.items, height: page.height}),
    change, select: vi.fn(), finishPlacement: vi.fn(), locate: vi.fn()
  }, image);

  image.text = 'greenhouse';
  expect(() => library.place({name: 'New photo', width: 100, height: 150, data: 'embedded'}))
    .toThrow('The photo frame changed.');
  expect(change).not.toHaveBeenCalled();
  expect(report.images).toEqual({});
  expect(layer.commands[0].text).toBe('greenhouse');
});
