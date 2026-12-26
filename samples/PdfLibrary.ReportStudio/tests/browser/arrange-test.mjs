import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {newItem} from '../../wwwroot/scene.js';
import {rectangleVector, vectorCommands} from '../../wwwroot/vectors.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const rectangle = (name, x, y, width, height, color) => {
  const vector = rectangleVector({x: 0, y: 0, width, height}, color);
  return {...newItem('shape', name, vectorCommands(vector, 380)), x, y, vector};
};
const [a, b, c] = [rectangle('Callout', 20, 30, 40, 40, '#25806f'),
  rectangle('Chart block', 90, 105, 60, 36, '#2457d6'),
  rectangle('Legend', 210, 235, 25, 80, '#c36830')];
const project = {
  title: 'Arrange layout', images: {}, tables: {}, pages: [{
    id: crypto.randomUUID(), name: 'Layout', width: 300, height: 380,
    layout: {cropMarks: false, margins: {left: 17, top: 23, right: 29, bottom: 31}},
    items: [a, b, c]
  }]
};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 920}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const panel = page.getByRole('region', {name: 'Arrange'});
  const reference = panel.getByRole('combobox', {name: 'Align to'});
  const layer = (name, extend = false) => button(name).click({modifiers: extend ? ['Shift'] : []});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function current() {
    return JSON.parse((await download('Save project')).toString()).pages[0].items;
  }
  const coords = items => items.map(({x, y}) => [x, y]);
  async function load(bytes) {
    await page.locator('#open-file').setInputFiles({name: 'arrange.folio.json', mimeType: 'application/json', buffer: bytes});
    await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await load(Buffer.from(JSON.stringify(project)));
  await button('Layers').click();
  await layer('Callout');
  assert.equal(await reference.inputValue(), 'page');
  await button('Align horizontal centers').click();
  await button('Align vertical centers').focus();
  await page.keyboard.press('Enter');
  assert.deepEqual(coords(await current()), [[130, 170], [90, 105], [210, 235]]);

  await reference.selectOption('margins');
  await button('Align right').click();
  await button('Align bottoms').click();
  assert.deepEqual(coords(await current()), [[231, 309], [90, 105], [210, 235]]);
  await button('Undo').click();
  assert.deepEqual(coords(await current()), [[231, 170], [90, 105], [210, 235]]);
  await button('Redo').click();
  assert.deepEqual(coords(await current()), [[231, 309], [90, 105], [210, 235]]);
  for (let index = 0; index < 4; index++) await button('Undo').click();

  await layer('Legend');
  const rotation = page.getByRole('spinbutton', {name: 'Rotation (°)', exact: true});
  await rotation.fill('90');
  await rotation.press('Tab');
  await reference.selectOption('page');
  await button('Align right').click();
  assert.equal(await page.getByRole('spinbutton', {name: 'X (pt)', exact: true}).inputValue(), '220');
  await button('Undo').click();
  await button('Undo').click();
  await layer('Callout');
  await layer('Chart block', true);
  await layer('Legend', true);
  await reference.selectOption('selection');
  await button('Horizontal spacing').click();
  await button('Vertical spacing').click();
  assert.deepEqual(coords(await current()), [[20, 30], [105, 134.5], [210, 235]]);

  const chartRow = page.locator('.layer').filter({has: button('Chart block')});
  await chartRow.getByRole('button', {name: 'Lock layer'}).click();
  await reference.selectOption('key');
  const key = panel.getByRole('combobox', {name: 'Key object'});
  assert.equal(await key.inputValue(), b.id);
  await page.locator('[data-arrange-key="' + b.id + '"]').waitFor({state: 'attached'});
  assert.equal(await button('Horizontal spacing').isDisabled(), true);
  await button('Align right').click();
  assert.deepEqual(coords(await current()), [[125, 30], [105, 134.5], [140, 235]]);
  await key.selectOption(c.id);
  await page.locator('[data-arrange-key="' + c.id + '"]').waitFor({state: 'attached'});
  await button('Align tops').click();
  assert.deepEqual(coords(await current()), [[125, 235], [105, 134.5], [140, 235]]);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-arrange-key-object.png')});

  const saved = await download('Save project');
  await load(saved);
  assert.deepEqual(coords(await current()), [[125, 235], [105, 134.5], [140, 235]]);
  assert.match((await download('Export PDF')).toString('ascii', 0, 8), /^%PDF-/);
  assert.deepEqual(errors, []);
  console.log('Arrange verified: page and margin alignment, keyboard activation, both gap axes, a locked key object, undo/redo, reopening and native PDF.');
} finally {
  await browser.close();
}
