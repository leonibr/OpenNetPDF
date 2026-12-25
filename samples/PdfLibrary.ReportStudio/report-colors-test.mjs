import assert from 'node:assert/strict';
import {randomUUID as id} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const blue = '#2457d6', orange = '#c36830', teal = '#54ddc5';
const master = id(), graphic = id(), table = id();
const rgb = hex => [1, 3, 5].map(index => Number((Number.parseInt(hex.slice(index, index + 2), 16) / 255).toFixed(6)));
const cmd = (op, values = [], text = null) => ({op, values, text});
const rectangle = (left, bottom, width, height) => [
  cmd('move', [left, bottom]), cmd('line', [left + width, bottom]), cmd('line', [left + width, bottom + height]),
  cmd('line', [left, bottom + height]), cmd('close')
];
const shape = (name, left, hex, extra = {}) =>
  layer('shape', name, [cmd('rgb', rgb(hex)), ...rectangle(left, 550, 100, 80), cmd('fill')], extra);
function layer(kind, name, commands = [], extra = {}) {
  return {id: id(), kind, name, x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands, ...extra};
}
const reportPage = (name, items) => ({id: id(), name, width: 612, height: 792, items, masterId: master});
const left = shape('Primary artwork', 44, blue, {shadow: {x: 22, y: 0, blur: 2, opacity: .8, color: orange}});
const right = shape('Secondary artwork', 200, orange);
const rectangleFigure = layer('shape', 'Two-stop fade', [
  cmd('push'), ...rectangle(44, 442, 100, 70),
  cmd('gradient-alpha-fill', [43, 441, 145, 513, 44, 477, 144, 477, 0, ...rgb(blue), 1, 1, ...rgb(orange), .4]),
  cmd('pop')
]);
const fixture = {
  title: 'Palette proof',
  pages: [reportPage('Front', [left, right, rectangleFigure,
    layer('table', 'Study data', [], {tableFrame: {tableId: table, order: 0, x: 40, y: 420, width: 330, height: 110}})
  ]), reportPage('Continuation', [layer('graphic', 'Shared stripe', [], {graphicId: graphic})])],
  masters: [{id: master, name: 'Report furniture', width: 612, height: 792, items: [
    layer('text', 'Master heading', [cmd('rgb', rgb(blue)), cmd('text', [1, 44, 710, 18, 130], 'Master heading')])
  ]}],
  graphics: [{id: graphic, name: 'Stripe definition', width: 612, height: 792, items: [shape('Shared stripe source', 44, orange)]}],
  tables: {[table]: {name: 'Study data', fontSize: 10, padding: 7, rowHeight: 24, stripe: true,
    headerFill: blue, headerText: '#ffffff',
    columns: [{id: id(), label: 'Study', weight: 1, align: 'left'}, {id: id(), label: 'Count', weight: 1, align: 'right'}],
    rows: [['Spring', '18'], ['Summer', '25']]}}
};
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}, deviceScaleFactor: 1});
  page.setDefaultTimeout(30000);
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  const title = paper.getByText('Master heading', {exact: true});
  const swatches = page.getByRole('group', {name: 'Colors in report'});
  const target = page.getByRole('textbox', {name: 'Replacement color', exact: true});
  const preview = page.locator('#colors-page-preview');
  const displayed = (root, color) => root.locator('path[fill="' + color + '"]');
  const swatch = name => swatches.getByRole('button', {name, exact: true});
  async function paint(source, hex) {
    await swatch(source).click();
    await target.fill(hex);
    await target.press('Tab');
  }
  async function openFixture() {
    await page.locator('#open-file').setInputFiles({name: 'palette.folio.json', mimeType: 'application/json',
      buffer: Buffer.from(JSON.stringify(fixture))});
    await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('Report colors').click();
  await swatch('#ff7a45').click();
  await target.fill(teal);
  await target.press('Tab');
  await displayed(preview, teal).first().waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-report-colors.png')});
  await button('Cancel').click();
  assert.equal(await displayed(paper, teal).count(), 0);

  await openFixture();
  const name = page.getByRole('textbox', {name: 'Page name'});
  await name.fill('Front draft');
  await name.press('Tab');
  await name.fill('Front');
  await name.press('Tab');
  await paper.getByText('Spring', {exact: true}).waitFor();
  await button('Report colors').click();
  await swatch(blue).click();
  assert.match(await page.locator('#colors-usage').textContent(), /2 pages/);
  await target.fill('color');
  assert.equal(await button('Apply colors').isDisabled(), true);
  await target.fill(orange);
  await target.press('Tab');
  const key = page.getByRole('textbox', {name: 'Template color key', exact: true});
  await key.fill('accent-color');
  assert.equal(await button('Apply colors').isDisabled(), true);
  await key.fill('accent');
  await paint(orange, blue);
  await preview.locator('stop[stop-color="' + orange + '"][stop-opacity="1"]').waitFor({state: "attached"});
  await preview.locator('stop[stop-color="' + blue + '"][stop-opacity="0.4"]').waitFor({state: "attached"});
  assert.equal(await displayed(paper.locator('[data-item="' + left.id + '"]'), blue).count(), 1);
  await button('Current').click();
  await preview.locator('stop[stop-color="' + blue + '"][stop-opacity="1"]').waitFor({state: "attached"});
  await button('Proposed').click();
  await preview.locator('stop[stop-color="' + orange + '"][stop-opacity="1"]').waitFor({state: "attached"});
  await page.getByRole('combobox', {name: 'Color preview page'}).selectOption('1');
  await displayed(preview, blue).first().waitFor();
  await button('Apply colors').click();
  assert.equal(await title.getAttribute('fill'), orange);
  assert.equal(await displayed(paper.locator('[data-item="' + left.id + '"]'), orange).count(), 1);
  assert.equal(await displayed(paper.locator('[data-item="' + right.id + '"]'), blue).count(), 1);
  assert.equal(await paper.locator('feFlood').getAttribute('flood-color'), blue);
  await button('Undo').click();
  assert.equal(await title.getAttribute('fill'), blue);
  await button('Redo').click();
  assert.equal(await title.getAttribute('fill'), orange);

  // Repainting the table from its data keeps the report-wide color override.
  await button('Layers').click();
  await button('Study data').click();
  const header = page.getByLabel('Header fill');
  assert.equal(await header.inputValue(), blue);
  await button('Edit cells').click();
  const sheet = page.getByRole('dialog', {name: 'Edit table data'});
  await sheet.getByRole('textbox', {name: 'Header 1', exact: true}).fill('Trial');
  await sheet.getByRole('button', {name: 'Apply', exact: true}).click();
  await paper.getByText('Trial', {exact: true}).waitFor();
  assert.ok(await displayed(paper.locator('[data-item]').filter({hasText: 'Trial'}), orange).count());

  const pendingSave = page.waitForEvent('download');
  await button('Save project').click();
  const data = await readFile(await (await pendingSave).path());
  const saved = JSON.parse(data);
  assert.deepEqual(saved.colorOverrides, {[blue]: orange, [orange]: blue});
  assert.deepEqual(saved.templateColorInputs, {[blue]: 'accent'});
  assert.deepEqual(saved.pages[0].items[0].commands, left.commands);
  assert.equal(saved.pages[0].items[0].shadow.color, orange);
  assert.equal(saved.tables[table].headerFill, blue);
  await page.locator('#open-file').setInputFiles({name: 'palette-reopened.folio.json', mimeType: 'application/json', buffer: data});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  assert.equal(await title.getAttribute('fill'), orange);

  const pendingProof = page.waitForResponse(response => response.url().endsWith('/api/export?proof=true'), {timeout: 90000});
  await button('Print proof').click();
  const response = await pendingProof;
  if (!response.ok()) assert.fail(await response.text());
  const proof = page.locator('#proof-viewport[data-page="1"] canvas');
  await proof.waitFor({timeout: 60000}).catch(async error => {
    throw Error((await page.locator('#proof-message').textContent()) + '\n' + error.message);
  });
  const pixels = await proof.evaluate(canvas => {
    const ctx = canvas.getContext('2d');
    const at = (x, y) => [...ctx.getImageData(Math.floor(x * canvas.width / 612), Math.floor(y * canvas.height / 792), 1, 1).data];
    return {left: at(80, 190), right: at(220, 190), shadow: at(157, 190), start: at(47, 312), end: at(140, 312)};
  });
  const near = (actual, color) => rgb(color).forEach((channel, index) =>
    assert.ok(Math.abs(actual[index] - channel * 255) < 3, `Expected ${actual} near ${color}`));
  near(pixels.left, orange);
  near(pixels.right, blue);
  assert.ok(pixels.start[0] > pixels.start[2] + 90, 'The native gradient starts with replacement orange');
  assert.ok(pixels.end[2] > pixels.end[0] + 50 && pixels.end[0] > 110,
    'The native gradient ends with replacement blue and keeps its transparency');
  assert.ok(pixels.shadow[2] > pixels.shadow[0] + 80, 'Native PDF shadow uses the replacement ink');
  await button('Close print proof').click();

  await button('Report colors').click();
  await swatch(blue + ' to ' + orange).click();
  await button('Reset').click();
  await button('Apply colors').click();
  assert.equal(await title.getAttribute('fill'), blue);
  assert.equal(await displayed(paper.locator('[data-item="' + right.id + '"]'), blue).count(), 1);
  await button('Template data').click();
  const template = page.getByRole('dialog', {name: 'Template data'});
  const json = template.getByRole('textbox', {name: 'Data JSON'});
  assert.deepEqual(JSON.parse(await json.inputValue()), {colors: {accent: null}});
  await json.fill(JSON.stringify({colors: {accent: 'purple'}}));
  await button('Apply data').click();
  await template.getByText(/Color “accent” must be a six-digit hex color/).waitFor();
  assert.equal(await title.getAttribute('fill'), blue);
  await json.fill(JSON.stringify({colors: {accent: teal.toUpperCase()}}));
  await button('Apply data').click();
  await template.waitFor({state: 'hidden'});
  assert.equal(await title.getAttribute('fill'), teal);
  assert.equal(await displayed(paper.locator('[data-item="' + right.id + '"]'), blue).count(), 1);
  await button('Undo').click();
  assert.equal(await title.getAttribute('fill'), blue);
  assert.deepEqual(faults, []);
  console.log('Report colors and template keys verified with live comparison, shared artwork, native gradient and shadow output, validation, undo/redo and project reopening.');
} finally {
  await browser.close();
}
