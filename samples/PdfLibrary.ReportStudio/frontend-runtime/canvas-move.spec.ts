import {describe, expect, it} from 'vitest';
import {creationBounds, moveArtwork, moveOrigins, previewArtworkDrag, startArtworkDrag, transferArtwork} from './canvas-move.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

function layer(id: string, details: Partial<SceneLayer> = {}): SceneLayer {
  return {id, name: id, kind: 'shape', x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: [], ...details};
}

function page(height: number, items: SceneLayer[]): ScenePage {
  return {name: 'Report page', width: 612, height, items};
}

describe('canvas movement', () => {
  it('uses the drag origin for every preview and leaves locked objects and attached captions anchored', () => {
    const free = layer('free', {x: 10, y: 20});
    const locked = layer('locked', {locked: true});
    const caption = layer('caption', {captionAnchor: {photoId: free.id, position: 'below', gap: 4}});
    const origins = moveOrigins([free, locked, caption]);
    moveArtwork(origins, 5, 8);
    moveArtwork(origins, 2, 3);
    expect([free.x, free.y]).toEqual([12, 23]);
    expect([locked.x, locked.y, caption.x, caption.y]).toEqual([0, 0, 0, 0]);
  });

  it('excludes moving captions from snap candidates and uses the original position for each preview', () => {
    const photo = layer('photo', {kind: 'image', x: 10, y: 20,
      commands: [{op: 'image', values: [0, 0, 20, 20], text: 'photo'}]});
    const caption = layer('caption', {kind: 'paragraph', x: 10, y: 42,
      captionAnchor: {photoId: photo.id, position: 'below', gap: 2}});
    const other = layer('other', {x: 90, y: 90});
    const items = [photo, caption, other];
    const bounds = ({x, y}: SceneLayer) => ({x, y, width: 20, height: 20});
    const start = {x: 15, y: 25};
    const selection = new Set([photo.id]);
    expect(startArtworkDrag(start, items, selection, () => null, null, [])).toBeNull();
    const drag = startArtworkDrag(start, items, selection, bounds, null, [{axis: 'x', position: 42}]);
    expect(drag).not.toBeNull();
    if (!drag) return;

    expect(drag.references).toEqual([bounds(other)]);
    const snap = {tolerance: 4, grid: (value: number) => value};
    const guides = previewArtworkDrag(drag, {x: 30, y: 25}, new Map(), snap);
    expect(guides?.x).toEqual({guide: 42, delta: 12});
    expect(photo.x).toBe(22);
    previewArtworkDrag(drag, {x: 20, y: 25}, new Map());
    expect(photo.x).toBe(15);
  });

  it('preserves drawing height and remaps an attached caption when the destination already has the photo ID', () => {
    const photo = layer('leaf', {kind: 'image', x: 48, y: 84, commands: [{op: 'image', values: [0, 0, 20, 20], text: 'leaf'}]});
    const caption = layer('caption', {kind: 'paragraph', x: 48, y: 112,
      captionAnchor: {photoId: photo.id, position: 'below', gap: 8}});
    const original = page(792, [photo, caption]);
    const existing = layer(photo.id);
    const destination = page(600, [existing]);
    const origins = moveOrigins([photo]);
    moveArtwork(origins, 10, 4);
    const moved = transferArtwork(original, destination, origins, 16, 8);

    expect(original.items).toEqual([]);
    expect(destination.items).toEqual([existing, ...moved]);
    expect([photo.x, photo.y]).toEqual([64, 92]);
    expect(moved.map(item => item.sourceHeight)).toEqual([792, 792]);
    expect(photo.id).not.toBe(existing.id);
    expect(caption.captionAnchor?.photoId).toBe(photo.id);
  });

  it('snaps each horizontal edge to its nearby column guide in either drag direction', () => {
    const align = (value: number) => Math.round(value / 10) * 10;
    expect(creationBounds({x: 97, y: 49}, {x: 23, y: 17}, align, [22, 98], 3))
      .toEqual({x: 22, y: 20, width: 76, height: 30});
  });
});
