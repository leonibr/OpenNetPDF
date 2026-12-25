import {afterEach, describe, expect, it, vi} from 'vitest';
import {generateProof} from './report-output.js';
import type {ScenePage} from './scene-model.js';

function report() {
  const page: ScenePage = {name: 'Cover', width: 612, height: 792, items: [],
    proofNotes: [{id: crypto.randomUUID(), x: 15, y: 25, text: 'Check caption', resolved: false}]};
  return {title: 'Print proof', pages: [page], masters: [], graphics: [], tables: {}, images: {}};
}

afterEach(() => vi.unstubAllGlobals());

describe('native PDF proof', () => {
  it('retains review notes for the proof and omits them from the PDF request', async () => {
    const source = report();
    const boxes = [[[0, 0, 612, 792], [0, 0, 612, 792], [0, 0, 612, 792]]];
    const bytes = '%PDF-1.7';
    const request = vi.fn(async (_url: string, _options: RequestInit) =>
      new Response(bytes, {headers: {'X-Folio-Print-Boxes': JSON.stringify(boxes)}}));
    vi.stubGlobal('fetch', request);
    const signal = new AbortController().signal;

    const proof = await generateProof(source, signal);
    expect(proof.boxes).toEqual(boxes);
    expect(await proof.bytes.text()).toBe(bytes);
    expect(proof.artwork.pages[0].proofNotes).toEqual(source.pages[0].proofNotes);
    const [[url, options]] = request.mock.calls;
    expect(url).toBe('/api/export?proof=true');
    expect(options.signal).toBe(signal);
    expect(JSON.parse(String(options.body)).pages[0]).not.toHaveProperty('proofNotes');
  });

  it('rejects a proof response with incomplete page box coordinates', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('%PDF-1.7',
      {headers: {'X-Folio-Print-Boxes': '[[[0,0,612],[0,0,612,792],[0,0,612,792]]]'}})));
    await expect(generateProof(report(), new AbortController().signal))
      .rejects.toThrow('Page boxes are missing from the native PDF proof.');
  });
});
