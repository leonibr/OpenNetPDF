import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioProjectVersions} from './project-versions';

function report(title: string) {
  return {title, pages: [{id: 'cover', name: 'Cover', width: 612, height: 792, items: []}]};
}

function mount() {
  const fixture = TestBed.createComponent(FolioProjectVersions);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  Object.assign(dialog, {
    showModal() { dialog.open = true; },
    close() { dialog.open = false; dialog.dispatchEvent(new Event('close')); }
  });
  for (const id of ['versions-saved', 'versions-current']) {
    const viewport = dialog.querySelector<HTMLElement>('#' + id)!;
    viewport.scrollTo = () => {};
  }
  const thumbnail = vi.fn((source: ReturnType<typeof report>) => {
    const svg = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
    svg.setAttribute('data-source', source.title);
    return svg;
  });
  async function open(current: string, records: string[], load = async (name: string) => report(name)) {
    host.dispatchEvent(new CustomEvent('folio-project-versions-open', {detail: {
      current: report(current), initialPage: 'cover', thumbnail,
      list: async () => records.map((name, index) => ({id: name, projectId: current, name, updated: index})),
      load
    }}));
    await fixture.whenStable();
  }
  return {fixture, dialog, open, thumbnail};
}

describe('Project versions', () => {
  it('discards a saved preview that finishes after the dialog reopens for another project', async () => {
    const {fixture, dialog, open} = mount();
    let finish!: (source: ReturnType<typeof report>) => void;
    const loading = new Promise<ReturnType<typeof report>>(resolve => {finish = resolve;});
    await open('Grid draft', ['Grid approved'], () => loading);
    dialog.close();
    await open('Leaf draft', ['Leaf approved']);
    finish(report('Grid approved'));
    await loading;
    await fixture.whenStable();
    expect(dialog.querySelector('#versions-saved svg')?.getAttribute('data-source')).toBe('Leaf approved');
    expect(dialog.querySelector('#versions-current svg')?.getAttribute('data-source')).toBe('Leaf draft');
  });

  it('reuses the draft preview when comparing the same page to a different version', async () => {
    const {fixture, dialog, open, thumbnail} = mount();
    await open('Current report', ['First version', 'Second version']);
    const list = dialog.querySelector<HTMLSelectElement>('#versions-list')!;
    const draft = dialog.querySelector('#versions-current svg');
    list.value = 'First version';
    list.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(dialog.querySelector('#versions-current svg')).toBe(draft);
    expect(dialog.querySelector('#versions-saved svg')?.getAttribute('data-source')).toBe('First version');
    const rendered = thumbnail.mock.calls.map(([source]) => source.title);
    expect(rendered.filter(title => title === 'Current report')).toHaveLength(1);
    expect(rendered.filter(title => title !== 'Current report')).toEqual(['Second version', 'First version']);
  });
});
