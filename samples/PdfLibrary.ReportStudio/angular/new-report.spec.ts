import {TestBed} from '@angular/core/testing';
import {describe, expect, it, vi} from 'vitest';
import {FolioNewReport} from './new-report';

async function mount() {
  const fixture = TestBed.createComponent(FolioNewReport);
  fixture.detectChanges();
  const host: HTMLElement = fixture.nativeElement;
  const dialog = host.querySelector('dialog')!;
  Object.assign(dialog, {
    showModal() { dialog.open = true; },
    close() { dialog.open = false; dialog.dispatchEvent(new Event('close')); }
  });
  const create = vi.fn();
  const loadTemplate = vi.fn();
  function open() {
    host.dispatchEvent(new CustomEvent('folio-new-report-open', {detail: {
      templates: [{key: 'grid', title: 'The Grid at Dusk'}], create, loadTemplate
    }}));
    return fixture.whenStable();
  }
  const form = host.querySelector('form')!;
  function select(name: string, value: string) {
    const input = form.elements.namedItem(name) as HTMLSelectElement;
    input.value = value;
    input.dispatchEvent(new Event('change', {bubbles: true}));
    return fixture.whenStable();
  }
  function fill(name: string, value: string) {
    (form.elements.namedItem(name) as HTMLInputElement).value = value;
  }
  function submit() {
    form.dispatchEvent(new SubmitEvent('submit', {bubbles: true, cancelable: true}));
    return fixture.whenStable();
  }
  await open();
  return {dialog, create, loadTemplate, fill, select, submit, open};
}

describe('New report', () => {
  it('creates a landscape A4 report in PDF points', async () => {
    const {create, fill, select, submit, dialog} = await mount();
    fill('title', '  Blank A4  ');
    await select('paper', 'a4');
    await select('orientation', 'landscape');
    await submit();
    expect(create).toHaveBeenCalledOnce();
    expect(create).toHaveBeenCalledWith({title: 'Blank A4', author: '', subject: '',
      pages: [{name: 'Page 1', width: 842, height: 595, items: []}]});
    expect(dialog.open).toBe(false);
  });

  it('preserves custom dimensions and rejects a fractional size', async () => {
    const {create, fill, select, submit, dialog} = await mount();
    await select('paper', 'custom');
    fill('width', '455.5');
    fill('height', '354');
    await submit();
    expect(dialog.querySelector('[role=alert]')?.textContent).toContain('whole-point width and height');
    expect(create).not.toHaveBeenCalled();
    fill('width', '455');
    await submit();
    expect(create).toHaveBeenCalledWith(expect.objectContaining({
      pages: [{name: 'Page 1', width: 455, height: 354, items: []}]
    }));
  });

  it('discards a template load from a closed dialog before opening another report', async () => {
    const {create, loadTemplate, select, submit, open, dialog} = await mount();
    type Template = {title: string; pages: []};
    let finish!: (value: Template) => void;
    const slowTemplate = new Promise<Template>(resolve => { finish = resolve; });
    loadTemplate.mockReturnValueOnce(slowTemplate);
    await select('source', 'grid');
    await submit();
    const [, signal] = loadTemplate.mock.calls[0] as [string, AbortSignal];
    expect(signal.aborted).toBe(false);
    dialog.close();
    expect(signal.aborted).toBe(true);
    await open();
    finish({title: 'The Grid at Dusk', pages: []});
    await slowTemplate;
    await submit();
    expect(create).toHaveBeenCalledOnce();
    expect(create).toHaveBeenCalledWith(expect.objectContaining({title: 'Untitled report'}));
  });
});
