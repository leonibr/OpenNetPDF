import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioPageLayout} from './page-layout';

const pageState = {
  id: 'cover', unit: 'in', pointsPerUnit: 72, open: true, cropMarks: false, canApplyAll: true,
  margins: {top: 36, right: 72, bottom: 36, left: 72},
  bleed: {top: 9, right: 9, bottom: 9, left: 9}
};

async function mount() {
  const fixture = TestBed.createComponent(FolioPageLayout);
  const host: HTMLElement = fixture.nativeElement;
  function present(state: typeof pageState) {
    host.dispatchEvent(new CustomEvent('folio-page-layout-state', {detail: state}));
  }
  present(pageState);
  await fixture.whenStable();
  const [margin, bleed] = host.querySelectorAll<HTMLFieldSetElement>('fieldset');
  return {fixture, host, margin, bleed, present};
}

describe('Page layout controls', () => {
  it('shows asymmetric margins and uniform bleed in the selected unit', async () => {
    const {margin, bleed} = await mount();
    const [uniformMargin, top, right] = margin.querySelectorAll('input');
    expect(uniformMargin.value).toBe('');
    expect(top.value).toBe('0.5');
    expect(right.value).toBe('1');
    expect(bleed.querySelector('input')?.value).toBe('0.125');
  });

  it('sends edits in PDF points with the owning page ID', async () => {
    const {host, margin} = await mount();
    const edited = vi.fn<(event: CustomEvent) => void>();
    host.addEventListener('folio-page-layout-edit', event => edited(event as CustomEvent));
    const top = margin.querySelectorAll('input')[1];
    top.value = '0.875';
    top.dispatchEvent(new Event('change', {bubbles: true}));
    expect(edited.mock.calls.map(([event]) => event.detail)).toEqual([
      {id: 'cover', type: 'inset', kind: 'margins', side: 'top', points: 63}
    ]);
  });

  it('clears a layout error when changing pages', async () => {
    const {fixture, host, present} = await mount();
    host.dispatchEvent(new CustomEvent('folio-page-layout-error', {detail: 'The margins overlap.'}));
    await fixture.whenStable();
    expect(host.querySelector('[role=alert]')?.textContent).toContain('The margins overlap.');
    present({...pageState, id: 'body'});
    await fixture.whenStable();
    expect(host.querySelector('[role=alert]')).toBeNull();
  });
});
