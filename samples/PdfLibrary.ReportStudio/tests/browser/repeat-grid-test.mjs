import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {authorTemplate} from '../../template-automation.mjs';
import {cmd, newItem} from '../../wwwroot/scene.js';
import {rectangleVector, vectorCommands} from '../../wwwroot/vectors.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const rect = rectangleVector({x: 0, y: 0, width: 100, height: 40}, '#286879');
const height = 792;
const label = {...newItem('text', 'Card label', [
  cmd('rgb', [1, 1, 1]), cmd('text', [1, 10, height - 25, 9, 0], 'SERVICE CHECK')
])};
const card = {...newItem('group', 'Service card', []), x: 80, y: 115, children: [
  {...newItem('shape', 'Card panel', vectorCommands(rect, height)), vector: rect}, label
]};
const fixture = {title: 'Service cards', images: {}, tables: {},
  pages: [{id: crypto.randomUUID(), name: 'Cards', width: 612, height, items: [card]}]};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Repeat grid'});
  const paper = page.locator('#paper');
  const ghosts = paper.locator('.repeat-grid-outline');
  const ghostArt = paper.locator('.repeat-grid-copy');
  const open = async project => {
    await page.locator('#open-file').setInputFiles({name: 'repeat.folio.json', mimeType: 'application/json',
      buffer: Buffer.from(JSON.stringify(project))});
    await page.getByText('Project opened', {exact: true}).waitFor();
    await button('Layers').click();
  };
  const download = async name => {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  };
  const snapshot = async () => JSON.parse((await download('Save project')).toString());
  async function number(name, value) {
    const field = dialog.getByRole('spinbutton', {name, exact: true});
    await field.fill(String(value));
    await field.press('Tab');
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await open(fixture);
  await button('Service card').click();
  await button('Repeat grid').click();
  await ghosts.first().waitFor();
  assert.equal(await ghostArt.count(), 3);
  await number('Columns', 100);
  await dialog.getByRole('status').filter({hasText: 'Choose 2–100 grid positions'}).waitFor();
  assert.equal(await ghosts.count(), 0);
  await number('Rows', 1);
  await dialog.getByRole('status').filter({hasText: 'within 10,000 points'}).waitFor();
  assert.equal(await ghosts.count(), 0);
  await dialog.getByRole('button', {name: 'Cancel', exact: true}).click();
  await ghosts.first().waitFor({state: 'detached'});
  assert.equal((await snapshot()).pages[0].items.length, 1);

  await button('Repeat grid').click();
  await number('Columns', 3);
  await dialog.getByLabel('Gap units').selectOption('in');
  await number('Horizontal gap (in)', .25);
  await number('Vertical gap (in)', .125);
  assert.deepEqual(await ghosts.evaluateAll(items => items.map(item => item.parentElement.getAttribute('transform'))),
    ['translate(118 0)', 'translate(236 0)', 'translate(0 49)', 'translate(118 49)', 'translate(236 49)']);
  assert.equal(await ghostArt.count(), 5);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-repeat-grid-preview.png')});
  await dialog.getByRole('button', {name: 'Create copies'}).click();
  await dialog.waitFor({state: 'hidden'});
  const repeated = (await snapshot()).pages[0].items;
  assert.deepEqual(repeated.map(({x, y}) => [x, y]), [[80, 115], [198, 115], [316, 115], [80, 164], [198, 164], [316, 164]]);
  assert.equal(new Set(repeated.flatMap(item => [item.id, ...item.children.map(child => child.id)])).size, 18);
  assert.equal(await paper.getByText('SERVICE CHECK', {exact: true}).count(), 6);

  const pdf = await download('Export PDF');
  const count = await page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const document = await loader.promise;
      const sheet = await document.getPage(1);
      return (await sheet.getTextContent()).items.filter(item => item.str === 'SERVICE CHECK').length;
    } finally { await loader.destroy(); }
  }, pdf.toString('base64'));
  assert.equal(count, 6);
  await button('Undo').click();
  assert.equal((await snapshot()).pages[0].items.length, 1);
  await button('Redo').click();
  assert.deepEqual(await download('Export PDF'), pdf);

  const {template} = await authorTemplate({
    title: 'Control labels',
    inputs: [{mode: 'dataset', key: 'labels', name: 'Control labels', fields: [{key: 'name', label: 'Label'}],
      sample: [{name: 'Isolate first'}]}],
    pages: [{name: 'Labels', layers: [{kind: 'table', name: 'Control label', x: 36, y: 50,
      width: 100, height: 60, input: 'labels'}]}]
  });
  await open(template);
  await button('Control label').click();
  await button('Repeat grid').click();
  await number('Rows', 1);
  await dialog.getByRole('button', {name: 'Create copies'}).click();
  await dialog.waitFor({state: 'hidden'});
  const report = await snapshot();
  const frames = report.pages[0].items.map(entry => entry.tableFrame);
  assert.equal(frames.length, 2);
  assert.notEqual(frames[0].tableId, frames[1].tableId);
  for (const {tableId} of frames) assert.deepEqual(report.tables[tableId].rows, [['Isolate first']]);
  assert.equal(await paper.getByText('Isolate first', {exact: true}).count(), 2);
  assert.deepEqual(errors, []);
  console.log('Repeat grid verified: scaled units, live artwork preview, cancellation, ID isolation, independent table copies, native PDF, undo, and redo.');
} finally {
  await browser.close();
}
