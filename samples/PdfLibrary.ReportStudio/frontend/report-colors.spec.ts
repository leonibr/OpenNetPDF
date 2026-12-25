import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {initializeProject} from '../frontend-runtime/project-state';
import {reportColorSession} from '../frontend-runtime/report-color-session';
import {FolioReportColors} from './report-colors';

describe('Report colors', () => {
  it('keeps existing template keys when a duplicate is entered and applies the corrected palette', async () => {
    const fixture = TestBed.createComponent(FolioReportColors);
    fixture.detectChanges();
    const host: HTMLElement = fixture.nativeElement;
    const dialog = host.querySelector('dialog')!;
    Object.assign(dialog, {
      showModal() { dialog.open = true; },
      close() { dialog.open = false; dialog.dispatchEvent(new Event('close')); }
    });
    const apply = vi.fn();
    const report = {
      title: 'Publication',
      pages: [
        {name: 'Cover', width: 612, height: 792, items: [], backgroundColor: '#445566'},
        {name: 'Results', width: 612, height: 792, items: [], backgroundColor: '#223344'}
      ],
      masters: [], graphics: [],
      templateColorInputs: {'#223344': 'accent'}
    };
    host.dispatchEvent(new CustomEvent('folio-report-colors-open', {detail: {
      report, initialPage: 0, apply, thumbnail: () => document.createElementNS('http://www.w3.org/2000/svg', 'svg')
    }}));
    await fixture.whenStable();
    async function change(selector: string, value: string) {
      const field = dialog.querySelector<HTMLInputElement>(selector)!;
      field.value = value;
      field.dispatchEvent(new Event('input', {bubbles: true}));
      await fixture.whenStable();
    }
    const button = dialog.querySelector<HTMLButtonElement>('#colors-apply')!;
    await change('#colors-hex', '#AABBCC');
    await change('folio-color-input input', 'accent');
    expect(button.disabled).toBe(true);
    expect(dialog.querySelector('#color-input-help')?.textContent).toContain('unique key');
    await change('folio-color-input input', 'cover');
    expect(button.disabled).toBe(false);
    button.click();
    expect(apply).toHaveBeenCalledWith({'#445566': '#aabbcc'}, {'#223344': 'accent', '#445566': 'cover'});
    expect(report.templateColorInputs).toEqual({'#223344': 'accent'});
  });

  it('preserves the palette draft when the report changed before Apply', async () => {
    const fixture = TestBed.createComponent(FolioReportColors);
    fixture.detectChanges();
    const host: HTMLElement = fixture.nativeElement;
    const dialog = host.querySelector('dialog')!;
    Object.assign(dialog, {
      showModal() { dialog.open = true; },
      close() { dialog.open = false; dialog.dispatchEvent(new Event('close')); }
    });
    const report = initializeProject({
      title: 'Publication', pages: [{name: 'Cover', width: 612, height: 792, items: [], backgroundColor: '#445566'}]
    });
    let revision = 0;
    const change = vi.fn((edit: () => void) => edit());
    const open = reportColorSession({
      current: () => ({report, pageIndex: 0, revision}), change,
      thumbnail: () => document.createElementNS('http://www.w3.org/2000/svg', 'svg'),
      show: detail => host.dispatchEvent(new CustomEvent('folio-report-colors-open', {detail}))
    });
    open();
    await fixture.whenStable();
    const field = dialog.querySelector<HTMLInputElement>('#colors-hex')!;
    field.value = '#aabbcc';
    field.dispatchEvent(new Event('input', {bubbles: true}));
    await fixture.whenStable();
    revision++;
    dialog.querySelector<HTMLButtonElement>('#colors-apply')!.click();
    await fixture.whenStable();
    expect(dialog.open).toBe(true);
    expect(field.value).toBe('#aabbcc');
    expect(dialog.querySelector('[role=alert]')?.textContent).toContain('The report changed.');
    expect(change).not.toHaveBeenCalled();
  });
});
