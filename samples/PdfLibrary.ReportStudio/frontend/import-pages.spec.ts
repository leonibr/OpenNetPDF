import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioImportPages} from './import-pages';

async function mount() {
  const fixture = TestBed.createComponent(FolioImportPages);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  const group = host.querySelector('form')!;
  Object.assign(dialog, {
    showModal() { dialog.open = true; },
    close() { dialog.open = false; dialog.dispatchEvent(new Event('close')); }
  });
  const apply = vi.fn(async (_pages: ReadonlySet<number>, _isCurrent: () => boolean) => {});
  async function present(handler = apply) {
    host.dispatchEvent(new CustomEvent('folio-import-pages-open', {detail: {
      title: 'Source', insertAfter: 1, pages: [{index: 0, name: 'Opening'}, {index: 1, name: 'Results'}],
      apply: handler
    }}));
    await fixture.whenStable();
  }
  const choices = () => [...dialog.querySelectorAll<HTMLInputElement>('input')];
  async function submit() {
    group.dispatchEvent(new SubmitEvent('submit', {bubbles: true, cancelable: true}));
    await fixture.whenStable();
  }
  await present();
  return {host, dialog, apply, present, choices, submit};
}

describe('Page import', () => {
  it('disables import without selected pages and keeps source order after reselection', async () => {
    const {host, choices, apply, submit} = await mount();
    const [opening, results] = choices();
    opening.click();
    results.click();
    await submit();
    expect(host.querySelector<HTMLButtonElement>('[type=submit]')?.disabled).toBe(true);
    expect(apply).not.toHaveBeenCalled();
    results.click();
    opening.click();
    await submit();
    expect([...apply.mock.calls[0][0]]).toEqual([0, 1]);
  });

  it('preserves the selection when an import fails so the user can retry', async () => {
    const {dialog, host, choices, apply, submit} = await mount();
    apply.mockRejectedValueOnce(Error('The selected pages exceed the report limits.'));
    choices()[0].click();
    await submit();
    expect(dialog.open).toBe(true);
    expect(choices().map(choice => choice.checked)).toEqual([false, true]);
    expect(host.querySelector('[role=alert]')?.textContent).toContain('exceed the report limits');
    await submit();
    expect(dialog.open).toBe(false);
  });

  it('marks an import stale when another file replaces the selection', async () => {
    const {apply, present, submit, dialog} = await mount();
    let finish!: () => void;
    const inFlight = new Promise<void>(resolve => { finish = resolve; });
    apply.mockReturnValueOnce(inFlight);
    await submit();
    const isCurrent = apply.mock.calls[0][1];
    expect(isCurrent()).toBe(true);
    await present();
    expect(isCurrent()).toBe(false);
    finish();
    await inFlight;
    expect(dialog.open).toBe(true);
  });
});
