import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioPrintProof} from './print-proof';

const documentView = {
  title: 'Report · Trial data', local: false, comparing: 'Compare with project data',
  issueCount: 1, trialIssues: [{text: 'Page 1 · Cover · Overset', omittedText: '<overset text>'}],
  review: false, ready: true, download: true, placeReference: false, placeText: false,
  placePhotos: false, placeVectors: false, pageReady: false, back: false,
  notes: false, reading: false, box: '0', zoom: 'fit', message: '', details: 'Trim · 612 × 792 pt'
};

async function mount() {
  const fixture = TestBed.createComponent(FolioPrintProof);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const command = vi.fn();
  host.addEventListener('folio-print-proof-command', event => command((event as CustomEvent).detail));
  async function show(view = documentView) {
    host.dispatchEvent(new CustomEvent('folio-print-proof-state', {detail: view}));
    await fixture.whenStable();
  }
  const select = (id: string) => host.querySelector<HTMLSelectElement>('#proof-' + id)!;
  const button = (id: string) => host.querySelector<HTMLButtonElement>('#proof-' + id)!;
  await show();
  return {host, show, select, button, command};
}

describe('Print Proof controls', () => {
  it('renders trial issues as text and dispatches native proof view and download commands', async () => {
    const {host, select, button, command, show} = await mount();
    expect(host.querySelector('#proof-trial-issue-list pre')?.textContent).toBe('<overset text>');
    expect(host.querySelector('#proof-preflight')?.textContent).toBe('1 export issue');
    expect(button('review').hidden).toBe(true);
    const box = select('box');
    box.value = '2';
    box.dispatchEvent(new Event('change'));
    button('download').click();
    expect(command.mock.calls).toEqual([[{action: 'box', value: '2'}], [{action: 'download'}]]);
    await show({...documentView, box: '1', zoom: '150', back: true});
    expect(box.value).toBe('1');
    expect(select('zoom').value).toBe('150');
    expect(button('back').hidden).toBe(false);
  });

  it('shows PDF placement actions only when supported and disables them until the page is ready', async () => {
    const {host, show, select, button, command} = await mount();
    const viewer = {...documentView, local: true, title: 'Source.pdf', placeReference: true, placeText: true};
    await show(viewer);
    expect(host.querySelector('#print-proof-heading')?.textContent).toBe('PDF viewer');
    expect(select('box').disabled).toBe(true);
    expect(select('box').parentElement?.hidden).toBe(true);
    expect(button('notes-toggle').hidden).toBe(true);
    expect(button('import-photos').hidden).toBe(true);
    expect(button('import-text').disabled).toBe(true);
    await show({...viewer, pageReady: true});
    button('import-text').click();
    expect(command).toHaveBeenCalledWith({action: 'import-text'});
  });
});
