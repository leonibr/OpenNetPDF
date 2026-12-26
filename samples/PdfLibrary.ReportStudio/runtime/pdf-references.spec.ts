import {afterEach, describe, expect, it, vi} from 'vitest';
import {createTracingPage, PdfReferences} from './pdf-references.js';

afterEach(() => vi.restoreAllMocks());

describe('PDF tracing references', () => {
  it('retains references for recoverable pages and releases each replaced or removed URL', () => {
    const urls = vi.spyOn(URL, 'createObjectURL').mockReturnValueOnce('blob:old').mockReturnValueOnce('blob:new');
    const revoked = vi.spyOn(URL, 'revokeObjectURL').mockImplementation(() => {});
    const file = new File([], 'Report.pdf');
    const source = {blob: new Blob(['pixels']), index: 0, width: 612, height: 792, addPage: false};
    const references = new PdfReferences();
    references.replace('page', file, source);
    const first = references.get('page');
    if (first) first.opacity = 60;
    references.retain(new Set(['page']));
    expect(revoked).not.toHaveBeenCalled();

    references.replace('page', file, {...source, index: 1});
    expect(references.get('page')).toMatchObject({label: 'Report.pdf · Page 2', opacity: 60, url: 'blob:new'});
    expect(revoked).toHaveBeenCalledWith('blob:old');
    references.retain(new Set());
    expect(revoked).toHaveBeenLastCalledWith('blob:new');
    expect(references.size).toBe(0);
    expect(urls).toHaveBeenCalledTimes(2);
  });

  it('checks tracing page dimensions before creating a page', () => {
    const source = {blob: new Blob(), index: 1, width: 71, height: 792, addPage: true};
    expect(() => createTracingPage(source, 1)).toThrow('Tracing pages must be between 72 and 2,880 points');
    expect(createTracingPage({...source, width: 612.4}, 1)).toMatchObject({name: 'PDF page 2', width: 612, height: 792});
  });
});
