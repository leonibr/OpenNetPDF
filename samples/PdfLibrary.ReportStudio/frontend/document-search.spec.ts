import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import type {SearchDocument} from '../frontend-runtime/find-text';
import {FolioDocumentSearch} from './document-search';

function source(name: string, text: string, editable = true): SearchDocument {
  const entry = {id: name, kind: 'paragraph', name, x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: []};
  const owner = {name: 'Cover', width: 612, height: 792, items: [entry]};
  return {
    kind: 'paragraph', entry, owner, target: {entry, owner, trail: []},
    location: '1 · Cover', layer: name, text, source: text, editable, locked: !editable
  };
}

async function mount(...initial: SearchDocument[]) {
  const fixture = TestBed.createComponent(FolioDocumentSearch);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const documents = vi.fn(() => initial);
  const reveal = vi.fn();
  const replace = vi.fn(() => 0);
  host.dispatchEvent(new CustomEvent('folio-document-search-open', {detail: {documents, reveal, replace, clear: vi.fn()}}));
  await fixture.whenStable();
  async function search(value: string) {
    const input = host.querySelector<HTMLInputElement>('#find-query')!;
    input.value = value;
    input.dispatchEvent(new InputEvent('input', {bubbles: true}));
    await fixture.whenStable();
  }
  return {fixture, host, documents, reveal, replace, search};
}

describe('Document search', () => {
  it('limits the visible list and can jump to a match outside the initial window', async () => {
    const {fixture, host, documents, reveal, search} = await mount(source('Body', 'oak '.repeat(180)));
    await search('oak');
    await search('oak ');
    expect(documents).toHaveBeenCalledOnce();
    expect(host.querySelectorAll('.find-result')).toHaveLength(120);
    host.querySelectorAll('.find-result').forEach(button => {
      button.scrollIntoView = () => {};
    });
    host.querySelector('#find-query')?.dispatchEvent(new KeyboardEvent('keydown', {
      key: 'Enter', shiftKey: true, bubbles: true, cancelable: true
    }));
    await fixture.whenStable();
    expect(host.querySelector('#find-count')?.textContent).toBe('180 of 180 matches');
    expect(reveal).toHaveBeenLastCalledWith(expect.objectContaining({start: 716, end: 720}));
  });

  it('allows reading locked matches and replaces only editable matches', async () => {
    const {host, replace, search} = await mount(source('Editable', 'oak'), source('Locked', 'oak', false));
    await search('oak');
    const buttons = [...host.querySelectorAll<HTMLButtonElement>('.find-result')];
    buttons.forEach(button => {button.scrollIntoView = () => {};});
    buttons[1].click();
    const replacement = host.querySelector<HTMLInputElement>('#find-replacement')!;
    replacement.value = 'ash';
    host.querySelector<HTMLButtonElement>('#replace-all-matches')!.click();
    expect(replace).toHaveBeenCalledWith([expect.objectContaining({layer: 'Editable', edit: {start: 0, end: 3}})], 'ash');
  });
});
