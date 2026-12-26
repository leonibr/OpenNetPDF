import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {newItem} from '../../wwwroot/scene.js';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-table-pagination-'));

const ledger = rows => ({datasets: {dispatch: Array.from({length: rows}, (_, index) => ({
  ref: 'Shipment-' + String(index + 1).padStart(3, '0'),
  cargo: index % 7 === 0 ? 'Refrigerated freight for regional distribution' : 'General freight'
}))}});
const design = {
  title: 'Port dispatch register',
  inputs: [{key: 'dispatch', mode: 'dataset', name: 'Port dispatch', paginate: true, headerColor: '#20575e',
    fields: [{key: 'ref', label: 'Shipment reference'}, {key: 'cargo', label: 'Cargo description'}],
    sample: ledger(4).datasets.dispatch}],
  pages: [
    {name: 'Dispatch register', width: 432, height: 396, backgroundColor: '#E2F1EE',
      bleed: {left: 9, right: 9, top: 9, bottom: 9}, cropMarks: true, layers: [
      {kind: 'text', name: 'Register title', x: 36, y: 31, width: 360, height: 44, font: 'serif', size: 24,
        parts: ['Port dispatch register']},
      {kind: 'table', name: 'Dispatch rows', x: 36, y: 87, width: 360, height: 250, input: 'dispatch',
        reading: {role: 'Table', order: 1}}
    ]},
    {name: 'Audit notes', width: 432, height: 396, layers: [
      {kind: 'text', name: 'Audit heading', x: 36, y: 31, width: 360, height: 44, font: 'serif', size: 24,
        parts: ['Audit notes']}
    ]}
  ]
};

try {
  const {template} = await authorTemplate(design);
  assert.equal(template.pages.length, 2);
  assert.equal(template.templateInputs[0].paginate, true);
  assert.equal(template.pages[0].backgroundColor, '#e2f1ee');
  assert.equal(template.pages[0].layout.bleed.left, 9);
  assert.equal(template.pages[0].layout.cropMarks, true);
  template.pages[0].layout = {...template.pages[0].layout, margins: {left: 40, right: 38, top: 44, bottom: 36}};
  const masterId = crypto.randomUUID();
  template.masters = [{id: masterId, name: 'Register footer', width: 432, height: 396,
    items: [{
      id: crypto.randomUUID(), kind: 'text', name: 'Footer', x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1,
      commands: [{op: 'rgb', values: [.12, .25, .26]}, {op: 'text', values: [1, 40, 19, 9, 90], text: 'NORTH BASIN PORT'}]
    }]}];
  template.pages[0].masterId = masterId;
  template.pages[0].items.push({...newItem('link', 'Jump to audit notes', []),
    link: {x: 36, y: 31, width: 180, height: 36, target: template.pages[1].id}});
  template.pages[1].bookmark = 1;

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dataDialog = page.getByRole('dialog', {name: 'Template data'});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function preview(values, paginate = true) {
    if (!(await dataDialog.isVisible())) await button('Template data').click();
    const continuation = dataDialog.getByRole('checkbox', {name: 'Add continuation pages'});
    await continuation.setChecked(paginate);
    await dataDialog.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(values));
    await button('Proof with data').click();
    await proof.locator('canvas').waitFor();
  }
  async function pdfText(bytes) {
    return page.evaluate(async data => {
      const runtime = '/proof-runtime/';
      const pdfjs = await import(runtime + 'pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
      const loader = pdfjs.getDocument({data: new Uint8Array(data), wasmUrl: runtime + 'wasm/',
        isEvalSupported: false, enableXfa: false});
      try {
        const pdf = await loader.promise;
        const pages = [];
        const tableHeaders = [];
        for (let number = 1; number <= pdf.numPages; number++) {
          const rendered = await pdf.getPage(number);
          const content = await rendered.getTextContent();
          pages.push(content.items.map(item => item.str).join(' '));
          const tree = await rendered.getStructTree();
          const table = tree?.children[0]?.children[0]?.children.find(child => child.role === 'Table');
          tableHeaders.push(table?.children[0]?.children.map(cell => cell.role));
        }
        const firstPage = await pdf.getPage(1);
        const link = (await firstPage.getAnnotations()).find(annotation => annotation.subtype === 'Link');
        const destination = typeof link?.dest === 'string' ? await pdf.getDestination(link.dest) : link?.dest;
        const target = destination ? await pdf.getPageIndex(destination[0]) : null;
        return {pages, target, tableHeaders};
      } finally { await loader.destroy(); }
    }, [...bytes]);
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'dispatch.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await page.locator('#paper').getByText('Port dispatch register', {exact: true}).waitFor();
  const originalProject = await download('Save project');
  const originalPdf = await download('Export PDF');
  const rich = ledger(43);
  await preview(rich);
  await proof.getByText('Port dispatch register · Trial data', {exact: true}).waitFor();
  const proofPages = await proof.locator('#proof-pages button').allTextContents();
  assert.ok(proofPages.some(page => page.includes('Continued')), JSON.stringify(proofPages));
  await proof.getByRole('navigation').getByRole('button', {name: /Port dispatch · Continued/}).first().click();
  const continuedSheet = proof.locator('#proof-viewport[data-page="2"] canvas');
  await continuedSheet.waitFor();
  const backgroundPixel = await continuedSheet.evaluate(canvas =>
    Array.from(canvas.getContext('2d').getImageData(8, 8, 1, 1).data));
  assert.deepEqual(backgroundPixel, [226, 241, 238, 255], 'The continuation should use the source page background.');
  await proof.getByRole('button', {name: 'Reading order', exact: true}).click();
  const reading = proof.getByRole('complementary', {name: 'PDF reading order'});
  await reading.getByRole('button', {name: 'Expand Table'}).click();
  await reading.getByRole('button', {name: 'Expand Row Shipment reference'}).click();
  await reading.getByRole('button', {name: /Header cell Shipment reference/}).click();
  await proof.locator('.proof-reading-match').first().waitFor();
  await reading.getByRole('button', {name: 'Close PDF reading order'}).click();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-template-pagination.png')});
  const pdf = await download('Download PDF');
  const {pages: content, target, tableHeaders} = await pdfText(pdf);
  assert.ok(content.length >= 4);
  assert.equal(target, content.length - 1);
  assert.deepEqual(tableHeaders.slice(0, -1), content.slice(0, -1).map(() => ['TH', 'TH']));
  assert.match(content.at(-1), /Audit notes/);
  for (const reportPage of content.slice(0, -1)) {
    assert.match(reportPage, /Shipment reference/);
    assert.match(reportPage, /NORTH BASIN PORT/);
  }
  assert.deepEqual(content.join(' ').match(/Shipment-\d{3}/g), rich.datasets.dispatch.map(row => row.ref));
  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  const draft = dataDialog.getByRole('textbox', {name: 'Data JSON'});
  assert.deepEqual(JSON.parse(await draft.inputValue()), rich);
  await button('Close template data').click();
  assert.deepEqual(await download('Save project'), originalProject);
  assert.deepEqual(await download('Export PDF'), originalPdf);
  assert.equal(await button('Undo').isEnabled(), false);

  const automated = join(folder, 'dispatch.pdf');
  await renderPdf(template, rich, automated);
  assert.deepEqual(await readFile(automated), pdf);
  const sample = join(output, 'folio-template-pagination');
  await writeFile(sample + '.pdf', pdf);
  await writeFile(sample + '.folio.json', JSON.stringify(template));
  await writeFile(sample + '.data.json', JSON.stringify(rich, null, 2));

  await preview(ledger(2));
  assert.equal(await proof.getByRole('navigation').getByRole('button').count(), 2);
  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  await preview(rich, false);
  assert.equal(await proof.getByRole('navigation').getByRole('button').count(), 2);
  assert.equal(await proof.locator('#proof-preflight').textContent(), '1 export issue');
  await proof.getByText('Review trial data issues', {exact: true}).click();
  await proof.getByText(/Dispatch rows · \d+ rows/).waitFor();
  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  await dataDialog.getByRole('checkbox', {name: 'Add continuation pages'}).check();
  const revised = ledger(43);
  revised.datasets.dispatch.at(-1).cargo = 'Reviewed cargo';
  await dataDialog.getByLabel('Check JSON files', {exact: true}).setInputFiles([
    {name: 'schedule.data.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(rich))},
    {name: 'revised.data.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(revised))}
  ]);
  await dataDialog.getByRole('status').getByText('Checked 2 of 2 files.', {exact: true}).waitFor();
  await dataDialog.getByRole('button', {name: 'Proof revised.data.json', exact: true}).click();
  await proof.getByRole('navigation').getByRole('button', {name: /Port dispatch · Continued/}).first().click();
  await proof.locator('#proof-viewport[data-page="2"] canvas').waitFor();
  await proof.getByRole('button', {name: 'Compare editions', exact: true}).click();
  const comparison = page.getByRole('dialog', {name: 'Compare PDFs', exact: true});
  await comparison.getByRole('img', {name: 'schedule.data.json PDF page 2', exact: true}).waitFor();
  await comparison.getByRole('button', {name: 'Find changed pages', exact: true}).click();
  const review = comparison.getByRole('complementary', {name: 'Page text review'});
  await review.getByRole('button', {name: /^Text changed/}).first().waitFor();
  assert.equal(await review.getByRole('button', {name: /only · Page 2/}).count(), 0);
  await comparison.getByRole('button', {name: 'Close PDF comparison', exact: true}).click();
  await proof.getByRole('button', {name: 'Close print proof', exact: true}).click();
  await button('Apply data').click();
  await dataDialog.waitFor({state: 'hidden'});
  assert.deepEqual(await download('Export PDF'), pdf);
  const applied = JSON.parse((await download('Save project')).toString());
  assert.equal(applied.pages.length, 2);
  assert.equal(applied.tables[applied.templateInputs[0].tableId].rows.length, 43);
  assert.deepEqual(faults, []);

  const hiddenSource = structuredClone(template);
  const hiddenFrame = structuredClone(hiddenSource.pages[0].items.find(item => item.tableFrame));
  hiddenFrame.id = crypto.randomUUID();
  hiddenFrame.hidden = true;
  hiddenFrame.tableFrame.order = -1;
  hiddenSource.pages[0].items.unshift(hiddenFrame);
  const hiddenOutput = join(folder, 'with-hidden-frame.pdf');
  await renderPdf(hiddenSource, ledger(2), hiddenOutput);
  const {pages: hiddenText} = await pdfText(await readFile(hiddenOutput));
  assert.deepEqual(hiddenText.join(' ').match(/Shipment-\d{3}/g), ['Shipment-001', 'Shipment-002']);

  const cramped = structuredClone(design);
  cramped.pages[0].width = 120;
  cramped.pages[0].height = 96;
  cramped.pages[0].layers = [{kind: 'table', name: 'Dispatch rows', x: 10, y: 10, width: 100, height: 72, input: 'dispatch'}];
  cramped.inputs[0].sample = [{ref: 'Oversize row', cargo: 'Fragile cargo '.repeat(20).trim()}];
  await assert.rejects(authorTemplate(cramped), /Row 1 of “Port dispatch” cannot fit/);

  const full = structuredClone(design);
  full.pages = [full.pages[0], ...Array.from({length: 29}, (_, index) => ({name: 'Appendix ' + (index + 1), layers: []}))];
  full.inputs[0].sample = rich.datasets.dispatch;
  await assert.rejects(authorTemplate(full), /would exceed the 30-page limit/);
  console.log('Template pagination verified: isolated proof, unchanged saved template, explicit apply, repeated headings and master, row order, visual/automated PDF equality, shorter data, and overflow limits.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
