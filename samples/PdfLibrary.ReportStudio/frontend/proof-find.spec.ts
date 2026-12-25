import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import type {ProofMatch} from '../frontend-runtime/proof-text';
import {FolioProofFind} from './proof-find';

function mount() {
  const fixture = TestBed.createComponent(FolioProofFind);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const field = host.querySelector<HTMLInputElement>('#proof-find-query')!;
  const select = vi.fn();
  const search = vi.fn<(_term: string, _isCurrent: () => boolean) => Promise<ProofMatch[]>>();
  host.dispatchEvent(new CustomEvent('folio-proof-find-session', {detail: {local: false, search, select, page: () => 1}}));
  host.dispatchEvent(new Event('folio-proof-find-open'));
  function type(value: string) {
    field.value = value;
    field.dispatchEvent(new InputEvent('input', {bubbles: true}));
  }
  return {fixture, host, field, select, search, type};
}

describe('Find in proof', () => {
  it('starts from the current page and wraps matches using the keyboard', async () => {
    const {fixture, field, select, search, type} = mount();
    const results = [{index: 0, start: 5, end: 9}, {index: 2, start: 12, end: 16}];
    search.mockResolvedValue(results);
    type('  ﬁeld ');
    await fixture.whenStable();
    expect(search).toHaveBeenCalledWith('field', expect.any(Function));
    expect(select).toHaveBeenLastCalledWith(results[1]);
    field.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', bubbles: true, cancelable: true}));
    expect(select).toHaveBeenLastCalledWith(results[0]);
    field.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', shiftKey: true, bubbles: true, cancelable: true}));
    expect(select).toHaveBeenLastCalledWith(results[1]);
  });

  it('discards late matches when Escape leaves the search', async () => {
    const {fixture, host, select, search, type} = mount();
    let finish!: (matches: ProofMatch[]) => void;
    const pending = new Promise<ProofMatch[]>(resolve => {finish = resolve;});
    search.mockReturnValueOnce(pending);
    type('draft');
    const escape = new Event('folio-proof-find-escape', {cancelable: true});
    host.dispatchEvent(escape);
    const [, isCurrent] = search.mock.calls[0];
    expect(escape.defaultPrevented).toBe(true);
    expect(isCurrent()).toBe(false);
    finish([{index: 1, start: 0, end: 5}]);
    await pending;
    await fixture.whenStable();
    expect(select.mock.calls.every(([match]) => match === null)).toBe(true);
    expect(host.querySelector('#proof-find-count')?.textContent).toBe('');
  });
});
