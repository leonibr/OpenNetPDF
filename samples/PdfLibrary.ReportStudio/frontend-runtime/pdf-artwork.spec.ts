import {describe, expect, it} from 'vitest';
import {mergePdfPhotoLibrary} from './pdf-artwork.js';

describe('PDF photo placement', () => {
  it('preserves photos added to the project during recovery', () => {
    const current = {images: {existing: 'first photo', concurrent: 'second photo'}, imageNames: {concurrent: 'New library photo'}};
    const recovered = {images: {imported: 'third photo'}, imageNames: {imported: 'PDF photo'}};
    const merged = mergePdfPhotoLibrary(current, recovered);

    expect(merged.images).toEqual({existing: 'first photo', concurrent: 'second photo', imported: 'third photo'});
    expect(merged.imageNames).toEqual({concurrent: 'New library photo', imported: 'PDF photo'});
    expect(Object.keys(current.images)).toEqual(['existing', 'concurrent']);
  });
});
