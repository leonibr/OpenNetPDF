import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioTableSheet} from './table-sheet';

async function mount(issue: () => string | undefined = () => undefined) {
  const fixture = TestBed.createComponent(FolioTableSheet);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  dialog.showModal = () => {dialog.open = true;};
  const table = {
    name: 'Observations',
    columns: [{id: 'name', label: 'Name', weight: 1, align: 'left'}],
    rows: [['North']],
    stripe: true,
  };
  const apply = vi.fn<(draft: typeof table) => void>();
  host.dispatchEvent(new CustomEvent('folio-table-sheet-open', {detail: {id: 'source', sources: {source: table}, apply, issue}}));
  await fixture.whenStable();
  const field = (row: number) => dialog.querySelector<HTMLInputElement>(`input[data-row="${row}"]`)!;
  const close = (value: string) => {
    dialog.returnValue = value;
    dialog.open = false;
    dialog.dispatchEvent(new Event('close'));
  };
  return {fixture, dialog, field, table, apply, close};
}

describe('Table data dialog', () => {
  it('moves focus down and up within a column with Enter and Shift+Enter', async () => {
    const {field} = await mount();
    const header = field(-1), body = field(0);
    expect(header.ownerDocument.activeElement).toBe(header);
    header.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', bubbles: true, cancelable: true}));
    expect(header.ownerDocument.activeElement).toBe(body);
    body.dispatchEvent(new KeyboardEvent('keydown', {key: 'Enter', shiftKey: true, bubbles: true, cancelable: true}));
    expect(header.ownerDocument.activeElement).toBe(header);
  });

  it('blocks applying unsupported text and leaves the source intact when canceled', async () => {
    const {dialog, field, apply, table, close} = await mount();
    const body = field(0);
    body.value = 'Updated';
    body.dispatchEvent(new Event('input', {bubbles: true}));
    body.value = '🌱';
    body.dispatchEvent(new Event('input', {bubbles: true}));
    const submitter = dialog.querySelector<HTMLButtonElement>('button[value="apply"]')!;
    const event = new SubmitEvent('submit', {submitter, bubbles: true, cancelable: true});
    dialog.querySelector('form')!.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
    close('cancel');
    expect(apply).not.toHaveBeenCalled();
    expect(table.rows).toEqual([['North']]);
  });

  it('keeps edited cells visible when the original data source changed', async () => {
    const {fixture, dialog, field, apply} = await mount(() => 'The source table changed.');
    const body = field(0);
    body.value = 'East';
    body.dispatchEvent(new Event('input', {bubbles: true}));
    const submitter = dialog.querySelector<HTMLButtonElement>('button[value="apply"]')!;
    const event = new SubmitEvent('submit', {submitter, bubbles: true, cancelable: true});
    dialog.querySelector('form')!.dispatchEvent(event);
    expect(event.defaultPrevented).toBe(true);
    expect(dialog.open).toBe(true);
    await fixture.whenStable();
    expect(dialog.textContent).toContain('The source table changed.');
    expect(body.value).toBe('East');
    expect(apply).not.toHaveBeenCalled();
  });

  it('applies edited cells and preserves existing table options', async () => {
    const {field, apply, table, close} = await mount();
    const body = field(0);
    body.value = 'East';
    body.dispatchEvent(new Event('input', {bubbles: true}));
    close('apply');
    expect(apply).toHaveBeenCalledWith({...table, rows: [['East']]});
    expect(table.rows).toEqual([['North']]);
  });
});
