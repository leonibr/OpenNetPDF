import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {readFile} from 'node:fs/promises';
import {newItem} from '../../wwwroot/scene.js';
import {rectangleVector, vectorCommands} from '../../wwwroot/vectors.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';

function rectangle(name, x, y, width, height, options = {}) {
  const vector = rectangleVector({x: 0, y: 0, width, height}, '#2457d6');
  return {...newItem('shape', name, vectorCommands(vector, 612)), x, y, vector, ...options};
}

const key = rectangle('Reference panel', 80, 28, 90, 72, {locked: true, rotation: 30, scaleX: 1.5});
const note = {...newItem('paragraph', 'Editor note', []), x: 60, y: 194, rotation: 25,
  textBlock: {text: 'The same copy flows across the newly matched width.',
    x: 0, baseline: 16, width: 225, height: 60, size: 12, leading: 16, font: 0, color: 0x192940}};
const panel = rectangle('Callout panel', 290, 189, 100, 50, {rotation: -20});
const narrow = rectangle('Narrow panel', 410, 110, 8, 60);
const tableId = randomUUID();
const table = {...newItem('table', 'Observations', []),
  tableFrame: {tableId, x: 66, y: 380, width: 190, height: 105, order: 0}};
const fixture = {
  title: 'Matched dimensions',
  tables: {[tableId]: {
    name: 'Observations',
    columns: ['Station', 'Count'].map(label => ({id: randomUUID(), label, weight: 1, align: 'left'})),
    rows: [['East', '12'], ['West', '9']], fontSize: 10, padding: 4, rowHeight: 18,
    stripe: true, headerFill: '#192b55', headerText: '#ffffff'
  }},
  pages: [{id: randomUUID(), name: 'Matched layout', width: 540, height: 612,
    items: [key, note, panel, narrow, table]}]
};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(12000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const layer = (item, extend = false) => button(item.name).click({modifiers: extend ? ['Shift'] : []});
  const arrange = page.getByRole('region', {name: 'Arrange'});
  const keyField = arrange.getByRole('combobox', {name: 'Key object'});
  const status = message => page.locator('#feedback').filter({hasText: message}).waitFor();

  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const snapshot = async () => JSON.parse(await download('Save project')).pages[0].items;
  const center = id => page.locator('#paper [data-item="' + id + '"]').evaluate(node => {
    const bounds = node.querySelector('rect[fill="transparent"]')?.getBBox() ?? node.getBBox();
    const {x, y} = new DOMPoint(bounds.x + bounds.width / 2, bounds.y + bounds.height / 2)
      .matrixTransform(node.transform.baseVal.consolidate().matrix);
    return [x, y].map(value => Math.round(value * 1000) / 1000);
  });
  function lines(entry) {
    return new Set(entry.commands.filter(command => command.op === 'text').map(command => command.values[2])).size;
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'matched.folio.json',
    mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(fixture))});
  await status('Project opened');
  await button('Layers').click();
  await layer(note);
  await layer(panel, true);
  await layer(key, true);
  await layer(table, true);
  await arrange.getByRole('combobox', {name: 'Align to'}).selectOption('key');
  assert.equal(await keyField.inputValue(), key.id);
  const original = await snapshot();
  const originalPdf = await download('Export PDF');
  const noteCenter = await center(note.id), panelCenter = await center(panel.id);

  await button('Match width').press('Enter');
  await status('Widths matched');
  const matched = await snapshot();
  assert.deepEqual(matched[0], original[0]);
  assert.equal(matched[1].textBlock.width, 135);
  assert.equal(matched[1].textBlock.height, 60);
  assert.equal(matched[1].textBlock.size, 12);
  assert.equal(matched[1].rotation, 25);
  assert.ok(lines(matched[1]) > lines(original[1]), 'The native text commands reflowed');
  assert.equal(matched[2].scaleX, 1.35);
  assert.equal(matched[2].scaleY, 1);
  assert.equal(matched[2].rotation, -20);
  assert.equal(matched[4].tableFrame.width, 135);
  assert.equal(matched[4].tableFrame.height, 105);
  assert.equal(matched[4].tableFrame.tableId, tableId);
  assert.deepEqual(await center(note.id), noteCenter);
  assert.deepEqual(await center(panel.id), panelCenter);
  assert.notDeepEqual(await download('Export PDF'), originalPdf);

  await button('Undo').click();
  assert.deepEqual(await snapshot(), original);
  assert.deepEqual(await download('Export PDF'), originalPdf);
  await button('Redo').click();
  assert.deepEqual(await snapshot(), matched);

  await arrange.getByRole('checkbox', {name: 'Keep proportions when matching'}).check();
  await button('Match height').click();
  await status('Heights matched');
  const afterHeight = await snapshot();
  assert.deepEqual(afterHeight[0], original[0]);
  assert.equal(afterHeight[1].textBlock.height, 72);
  assert.equal(afterHeight[1].textBlock.width, 162);
  assert.equal(afterHeight[1].textBlock.size, 12);
  assert.equal(afterHeight[2].scaleY, 1.44);
  assert.equal(afterHeight[2].scaleX, 1.944);
  assert.equal(afterHeight[4].tableFrame.height, 72);
  assert.equal(afterHeight[4].tableFrame.width, 92.571429);
  assert.equal(afterHeight[4].tableFrame.overflow, 0);

  await layer(panel);
  await layer(note, true);
  await layer(narrow, true);
  await arrange.getByRole('combobox', {name: 'Align to'}).selectOption('key');
  await keyField.selectOption(narrow.id);
  await arrange.getByRole('checkbox', {name: 'Keep proportions when matching'}).uncheck();
  await button('Match width').click();
  await status('The key width is outside the resize limits for Editor note.');
  assert.deepEqual(await snapshot(), afterHeight, 'An out-of-range width leaves all selected objects intact');

  await layer(note);
  const width = page.getByRole('spinbutton', {name: 'Width (pt)', exact: true});
  await width.fill('81');
  await width.press('Tab');
  const resized = (await snapshot())[1];
  assert.equal(resized.textBlock.width, 81);
  assert.equal(resized.textBlock.size, 12);
  assert.ok(lines(resized) > lines(afterHeight[1]), 'Numeric Transform width also reflows independent text');
  assert.deepEqual(errors, []);
  console.log('Matched key dimensions across rotated artwork and flowing text, preserved centered placement and type size, and verified native PDF undo.');
} finally {
  await browser.close();
}
