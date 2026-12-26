import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-table-highlights-'));
const rows = [
  {terminal: 'North Quay', status: 'Delayed', loads: 18},
  {terminal: 'East Wharf', status: 'Delayed', loads: 5},
  {terminal: 'South Dock', status: 'On time', loads: 13},
  {terminal: 'Marina Pier', status: 'Omitted', loads: 99},
  {terminal: 'West Basin', status: 'On time', loads: 4}
];
const design = {
  title: 'Dispatch exceptions',
  inputs: [{mode: 'dataset', key: 'dispatch', name: 'Dispatch status', paginate: true,
    fields: [{key: 'terminal', label: 'Terminal'}, {key: 'status', label: 'Status'}, {key: 'loads', label: 'Loads'}],
    sample: rows.slice(0, 2),
    printView: {sort: {field: 'loads', kind: 'number', direction: 'descending'}},
    highlights: [{when: {field: 'status', operator: 'equals', value: 'Delayed'}, target: 'row', fill: '#ffefc1'}]}],
  pages: [{
    name: 'Dispatch', width: 432, height: 396, layers: [
      {kind: 'text', name: 'Heading', x: 36, y: 35, width: 360, height: 48, font: 'serif', size: 28,
        parts: ['Dispatch exceptions']},
      {kind: 'table', name: 'Dispatch status', x: 36, y: 100, width: 360, height: 89, input: 'dispatch'}
    ]
  }]
};

try {
  const {template} = await authorTemplate(design);
  const sourceId = template.templateInputs[0].tableId;
  const source = template.tables[sourceId];
  source.printView.filter = {columnId: source.columns[2].id, operator: 'at-most', value: '20'};
  assert.equal(source.highlights[0].when.columnId, source.columns[1].id);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const ui = page.getByRole('region', {name: 'Table highlights'});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  const data = page.getByRole('dialog', {name: 'Template data'});
  const trial = {datasets: {dispatch: rows}};
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const pixels = bytes => page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const doc = await loader.promise;
      const results = [];
      for (let number = 1; number <= doc.numPages; number++) {
        const sheet = await doc.getPage(number);
        const viewport = sheet.getViewport({scale: 2});
        const canvas = document.createElement('canvas');
        canvas.width = viewport.width;
        canvas.height = viewport.height;
        const ctx = canvas.getContext('2d');
        await sheet.render({canvas, canvasContext: ctx, viewport}).promise;
        const y = number === 1 ? 140 : 76;
        const fill = x => [...ctx.getImageData(2 * x, 2 * y, 1, 1).data].slice(0, 3);
        const inkArea = ctx.getImageData(2 * 280, 2 * (y - 7), 2 * 70, 2 * 15).data;
        let ink = false;
        for (let i = 0; i < inkArea.length; i += 4) {
          if (inkArea[i] === 11 && inkArea[i + 1] === 98 && inkArea[i + 2] === 65) ink = true;
        }
        const text = (await sheet.getTextContent()).items.map(item => item.str).join(' ');
        results.push({left: fill(145), right: fill(382), ink, text});
      }
      return results;
    } finally { await loader.destroy(); }
  }, bytes.toString('base64'));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'dispatch.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Layers').click();
  await button('Dispatch status').click();
  await ui.getByRole('button', {name: 'Add highlight'}).click();
  await ui.getByLabel('Condition column').selectOption({label: 'Loads'});
  await ui.getByRole('combobox', {name: 'Match when', exact: true}).selectOption('at-least');
  await ui.getByLabel('Compare with').fill('12');
  await ui.getByLabel('Highlight target').selectOption('cell');
  await ui.getByLabel('Highlight column').selectOption({label: 'Loads'});
  await ui.getByLabel('Highlight fill color').fill('#cff4df');
  await ui.getByRole('checkbox', {name: 'Text', exact: true}).check();
  await ui.getByLabel('Highlight text color').fill('#0b6241');
  await ui.getByRole('button', {name: 'Save highlight'}).click();
  await ui.getByRole('button', {name: 'Move highlight 2 up'}).click();
  await ui.getByRole('button', {name: 'Edit highlight 1'}).filter({hasText: /Loads at least 12/}).waitFor();

  const saved = await download('Save project');
  const portable = JSON.parse(saved.toString());
  const persisted = portable.tables[sourceId].highlights;
  assert.equal(persisted[0].target, 'cell');
  assert.deepEqual(portable.tables[sourceId].rows, source.rows);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-table-highlights-controls.png')});

  await button('Template data').click();
  await data.getByLabel('Data JSON').fill(JSON.stringify(trial));
  await button('Proof with data').click();
  await proof.locator('canvas').waitFor();
  const visual = await download('Download PDF');
  const printed = await pixels(visual);
  assert.equal(printed.length, 2);
  assert.deepEqual(printed[0].left, [255, 239, 193]);
  assert.deepEqual(printed[0].right, [207, 244, 223]);
  assert.equal(printed[0].ink, true);
  assert.match(printed[0].text, /North Quay.*South Dock/);
  assert.deepEqual(printed[1].left, [255, 239, 193]);
  assert.deepEqual(printed[1].right, [255, 239, 193]);
  assert.match(printed[1].text, /East Wharf.*West Basin/);
  assert.doesNotMatch(printed.map(sheet => sheet.text).join(' '), /Marina Pier/);

  const automated = join(folder, 'dispatch.pdf');
  await renderPdf(portable, trial, automated);
  assert.deepEqual(await readFile(automated), visual);
  const invalid = structuredClone(portable);
  invalid.tables[sourceId].highlights[0].columnId = crypto.randomUUID();
  await assert.rejects(renderPdf(invalid, trial, join(folder, 'missing.pdf')), /column used by table highlight 1/);

  await proof.press('Escape');
  await button('Apply data').click();
  assert.deepEqual(await download('Export PDF'), visual);
  await ui.getByRole('button', {name: 'Move highlight 1 down'}).click();
  const reordered = await pixels(await download('Export PDF'));
  assert.deepEqual(reordered[0].right, [255, 239, 193]);
  await button('Undo').click();
  assert.deepEqual(await download('Export PDF'), visual);
  assert.deepEqual(errors, []);
  console.log('Table highlights verified: visual and automated rules, priority, exact native fill and ink, sorted and filtered rows, continuation, missing columns, and undo.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
