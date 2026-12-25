import assert from 'node:assert/strict';
import {randomUUID as id} from 'node:crypto';
import {mkdir} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(20000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Photo resolution'});
  const rows = dialog.getByRole('row');
  const table = dialog.getByRole('table', {name: 'Printed photo placements'});
  const target = dialog.getByRole('combobox', {name: 'Target'});
  const filter = dialog.getByRole('combobox', {name: 'Page', exact: true});
  const flagged = dialog.getByRole('checkbox', {name: 'Below target or unavailable'});
  const canvas = page.locator('#paper');
  const findRow = (name, pageName) => rows.filter({has: page.getByText(name, {exact: true})})
    .filter({hasText: pageName ?? ''});
  const waitForRows = count => page.waitForFunction(expected =>
    document.querySelectorAll('#resolution-table tr').length === expected, count);

  async function openCheck() {
    await button('Print proof').click();
    await button('Photo resolution').click();
    await dialog.waitFor();
    await table.waitFor();
  }

  async function checkPpi(name, expected, pageName) {
    const row = findRow(name, pageName);
    await row.getByText(expected + ' ppi', {exact: true}).waitFor();
  }

  await page.goto(url);
  await canvas.getByText('The Grid', {exact: true}).waitFor();
  await openCheck();
  await checkPpi('Wind turbines', await page.evaluate(async () => {
    const {photoDimensions} = await import('/photo-assets.js');
    const {width, height} = await photoDimensions('/photos/wind');
    return Math.floor(Math.min(72 * width / 612, 72 * height / 1088.136));
  }), 'Cover');
  const windPpi = Number.parseInt(await findRow('Wind turbines').getByRole('cell').last().textContent(), 10);
  await page.locator('#proof-viewport[data-page="1"] canvas').waitFor({state: 'attached', timeout: 45000});
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-photo-resolution.png')});
  await button('Close photo resolution').click();
  await page.getByRole('dialog', {name: 'Print proof'}).waitFor();
  await button('Photo resolution').click();
  await dialog.getByRole('button', {name: 'Locate Wind turbines on page 1', exact: true}).click();
  await dialog.waitFor({state: 'hidden'});
  assert.equal(await page.getByRole('textbox', {name: 'Layer name'}).inputValue(), 'wind');

  await button('Crop photo').click();
  const zoom = page.getByRole('spinbutton', {name: 'Crop zoom (%)'});
  await zoom.fill('200');
  await zoom.press('Tab');
  await button('Check photo resolution').click();
  await checkPpi('Wind turbines', Math.floor(windPpi / 2));
  assert.equal(await filter.inputValue(), '0');
  await button('Close photo resolution').click();

  await page.getByRole('combobox', {name: 'Report template'}).selectOption('how-a-leaf-learns-summer');
  await canvas.getByText('learns', {exact: true}).waitFor();
  await openCheck();
  await findRow('Greenhouse crops').waitFor();
  await findRow('Greenhouse interior').waitFor();
  await button('Close photo resolution').click();
  await button('Close print proof').click();

  const data = await page.evaluate(() => {
    const sample = document.createElement('canvas');
    sample.width = 600;
    sample.height = 300;
    const context = sample.getContext('2d');
    context.fillStyle = '#236d4a';
    context.fillRect(0, 0, sample.width, sample.height);
    return sample.toDataURL('image/jpeg').split(',')[1];
  });
  const asset = 'upload-' + id(), master = id(), graphic = id();
  const command = (op, values = [], text = null) => ({op, values, text});
  const bitmap = () => command('image', [0, 0, 144, 72], asset);
  const item = (kind, name, commands = [], extra = {}) =>
    ({id: id(), kind, name, commands, x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, ...extra});
  const image = (name, extra = {}) => item('image', name, [bitmap()], extra);
  const fixture = {
    title: 'Resolution geometry',
    images: {[asset]: data},
    imageNames: {[asset]: 'Green sample'},
    masters: [{id: master, name: 'Shared footer', width: 612, height: 792, items: [image('Master photo', {x: 270})]}],
    graphics: [{id: graphic, name: 'Photo artwork', width: 612, height: 792, items: [image('Shared photo')]}],
    pages: [
      {id: id(), name: 'Letter', width: 612, height: 792, masterId: master, items: [
        image('Natural placement', {x: 25}),
        item('group', 'Turned group', [], {x: 930, y: 90, rotation: 90, children: [image('Rotated photo')]}),
        item('image', 'Sheared photo', [command('push'), command('matrix', [1, 0, 2, 1, -130, 180]), bitmap(), command('pop')]),
        item('graphic', 'Reduced graphic', [], {graphicId: graphic, scaleX: .5, scaleY: .5, y: 200, x: 200}),
        image('Off sheet', {x: 800}), image('Hidden photo', {hidden: true}),
        item('image', 'Transparent photo', [command('push'), command('alpha', [0]), bitmap(), command('pop')]),
        item('image', 'Clipped away', [
          command('push'), command('move', [201, 0]), command('line', [250, 0]), command('line', [250, 72]),
          command('line', [201, 72]), command('close'), command('clip'), command('end'), bitmap(), command('pop')
        ])
      ]},
      {id: id(), name: 'Double Letter', width: 1224, height: 1584, masterId: master, items: [
        item('graphic', 'Enlarged graphic', [], {graphicId: graphic, scaleX: 2, scaleY: 2, y: -100, x: 450})
      ]}
    ]
  };
  await page.locator('#open-file').setInputFiles({name: 'resolution.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(fixture))});
  await page.locator('#feedback').filter({hasText: 'Project opened'}).waitFor();
  await openCheck();
  await checkPpi('Natural placement', 300);
  await checkPpi('Rotated photo', 300);
  await checkPpi('Sheared photo', 124);
  await checkPpi('Reduced graphic / Shared photo', 600);
  await checkPpi('Enlarged graphic / Shared photo', 150);
  await checkPpi('Master photo', 300, '1 · Letter');
  await checkPpi('Master photo', 150, '2 · Double Letter');
  assert.equal(await rows.count(), 8);
  assert.match(await dialog.getByRole('status').textContent(), /^3 of 7 below 300 ppi/);
  await flagged.check();
  await waitForRows(4);
  await target.selectOption('150');
  await waitForRows(2);
  await flagged.uncheck();
  await filter.selectOption('1');
  await waitForRows(3);
  await findRow('Enlarged graphic / Shared photo').getByRole('button').click();
  await dialog.waitFor({state: 'hidden'});
  assert.equal(await page.getByRole('textbox', {name: 'Layer name'}).inputValue(), 'Enlarged graphic');
  assert.match(await page.locator('#page-meta').textContent(), /2 of 2/);
  assert.deepEqual(errors, []);
  console.log('Photo resolution verified on both reports and in transformed scenes: crop zoom, shear, rotation, master sizing, graphic instances, off-sheet and hidden filtering, thresholds, and navigation.');
} finally {
  await browser.close();
}
