import {describe, expect, it, vi} from 'vitest';
import {comparePageText, pageTextStatus} from './proof-text-diff.js';

function page(...lines: string[]) {
  return {
    streamTextContent() {
      return new ReadableStream({
        start(controller) {
          controller.enqueue({items: lines.map(str => ({str, hasEOL: true}))});
          controller.close();
        }
      });
    }
  };
}

describe('PDF text comparison', () => {
  it('treats line wrapping and Unicode normalization as the same text', async () => {
    const signal = new AbortController().signal;
    const before = page('One café serves tea.');
    const after = page('One cafe\u0301', 'serves tea.');
    expect(await comparePageText(before, after, signal)).toEqual({hasText: true, changes: []});
    expect(await pageTextStatus(before, after, signal)).toBe('same');
    expect(await comparePageText(page(), page(), signal)).toEqual({hasText: false, changes: []});
  });

  it('marks only the changed words within surrounding text', async () => {
    const signal = new AbortController().signal;
    const result = await comparePageText(page('Total cost was 41 dollars.'), page('Total cost was 45 dollars.'), signal);
    expect(result.changes).toEqual([{
      before: [{text: 'Total cost was ', changed: false}, {text: '41 ', changed: true}, {text: 'dollars.', changed: false}],
      after: [{text: 'Total cost was ', changed: false}, {text: '45 ', changed: true}, {text: 'dollars.', changed: false}],
    }]);
  });

  it('cancels both text streams when the comparison is aborted', async () => {
    const cancel = vi.fn();
    const waiting = {streamTextContent: () => new ReadableStream({cancel})};
    const work = new AbortController();
    const finished = comparePageText(waiting, waiting, work.signal);
    work.abort();
    await expect(finished).rejects.toMatchObject({name: 'AbortError'});
    expect(cancel).toHaveBeenCalledTimes(2);
  });
});
