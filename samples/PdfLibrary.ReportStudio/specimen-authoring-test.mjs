import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(8000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const button = name => page.getByRole('button', {name, exact: true});
  const combo = name => page.getByRole('combobox', {name, exact: true});
  const properties = page.locator('#properties');
  const sheet = page.getByRole('dialog', {name: 'Edit table data'});
  const slug = 'leaf-specimen-plate-authored-from-blank';

  async function set(name, value) {
    const input = properties.getByLabel(name, {exact: true});
    await input.fill(value);
    await input.press('Tab');
  }

  async function applyTable() {
    await sheet.evaluate(dialog => {
      dialog.dataset.testClosed = 'false';
      dialog.addEventListener('close', () => {dialog.dataset.testClosed = 'true';}, {once: true});
    });
    await button('Apply').click();
    await page.locator('#table-cells[data-test-closed="true"]').waitFor({state: 'attached'});
  }

  async function editCell(name, value) {
    await button('Edit specimen source data').click();
    await sheet.getByRole('textbox', {name, exact: true}).fill(value);
    await applyTable();
  }

  async function importCsv(csv) {
    await page.locator('#table-csv-file').setInputFiles({name: 'specimens.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)});
    await sheet.getByRole('status').filter({hasText: '3 CSV rows loaded'}).waitFor();
    await applyTable();
  }

  async function screenPoint(x, y) {
    return paper.locator('svg').first().evaluate((svg, {x, y}) => {
      const screen = new DOMPoint(x, y).matrixTransform(svg.getScreenCTM());
      return {x: screen.x, y: screen.y};
    }, {x, y});
  }

  async function caption(value, x, y, font, size, color) {
    await button('Text').click();
    const point = await screenPoint(x, y);
    await page.mouse.click(point.x, point.y);
    await set('Wrap width (pt)', '540');
    await set('Frame height (pt)', '65');
    await set('Text', value);
    await combo('Font').selectOption(font);
    await set('Size (pt)', size);
    await set('Fill', color);
  }

  async function download(name, file) {
    const pending = page.waitForEvent('download');
    pending.catch(() => {});
    const response = name === 'Export PDF' ? page.waitForResponse(candidate =>
      candidate.url().endsWith('/api/export') && candidate.request().method() === 'POST') : null;
    await button(name).click();
    if (response) {
      const exported = await response;
      if (!exported.ok()) assert.fail(await exported.text());
    }
    const path = join(output, file);
    await (await pending).saveAs(path);
    return path;
  }

  const specimen = (label, color) => paper.locator('[data-item]').filter({has: page.getByText(label, {exact: true})})
    .locator('path[fill="' + color + '"]').nth(1);
  const bladeHeight = async (label, color) => specimen(label, color).evaluate(path => path.getBBox().height);
  const count = label => paper.locator('[data-item]').filter({has: page.getByText(label, {exact: true})})
    .locator('path[fill="#9a4a1c"]').count();

  await page.goto(url);
  await text('The Grid').waitFor();
  const template = await (await page.request.get(url + '/api/templates/how-a-leaf-learns-summer')).json();
  const originals = template.pages[1].items.filter(item => item.leafSpecimen);
  const rows = originals.map(({name, leafSpecimen: {lengthCm, scorches}}) =>
    [name.replace(/ specimen$/, ''), lengthCm, scorches]);
  const csv = ['Bay,Length cm,Scorches per 100', ...rows.map(row => row.join(','))].join('\n');
  const colors = ['#a9a548', '#4f8138', '#2f5e48'];

  await button('New').click();
  await page.getByLabel('Report title').fill('Greenhouse specimen plate');
  await page.locator('#new-paper').selectOption('custom');
  await page.locator('#new-width').fill('612');
  await page.locator('#new-height').fill('648');
  await button('Create report').click();
  await set('Page name', 'Measurements');
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Specimen measurements');
  await button('Create table').click();
  await button('Edit cells').click();
  await importCsv(csv);

  await button('+ Add page').click();
  await set('Page name', 'Life-size plate');
  await button('Move up').click();
  await button('Rectangle').click();
  const corner = await screenPoint(2, 2);
  const farCorner = await screenPoint(610, 646);
  await page.mouse.move(corner.x, corner.y);
  await page.mouse.down();
  await page.mouse.move(farCorner.x, farCorner.y, {steps: 8});
  await page.mouse.up();
  await set('Path fill', '#f6f0e1');
  await caption('GREENHOUSE TRIAL', 36, 55, '3', '11', '#596a53');
  await caption('How a leaf learns summer', 36, 109, '2', '38', '#1f3a2c');
  await caption('Print at 100% to see the leaves at their measured length.', 36, 149, '0', '13', '#1f3a2c');
  await caption('Each spot represents one scorched leaf per 100.', 36, 597, '0', '12', '#596a53');

  for (const [index, [label, length, scorches]] of rows.entries()) {
    await button('Place leaf specimen').click();
    const point = await screenPoint([108, 306, 504][index], 504);
    await page.mouse.click(point.x, point.y);
    await combo('Specimen source').selectOption({label: 'Specimen measurements'});
    await combo('Specimen row').selectOption(label);
    await text(length.toFixed(1) + ' cm').waitFor();
    assert.equal(await properties.getByLabel('Length (cm)', {exact: true}).getAttribute('readonly'), '');
    assert.equal(await properties.getByLabel('Scorches per 100', {exact: true}).getAttribute('readonly'), '');
    assert.ok(Math.abs(await bladeHeight(label, colors[index]) - length * 72 / 2.54) < .001);
    assert.equal(await count(label), scorches);
    assert.equal(await properties.getByLabel('Scale Y (%)', {exact: true}).count(), 0);
    assert.equal(await page.locator('#paper [data-resize]').count(), 0);
  }

  await editCell('Row 3, column 2', '10.1');
  await text('10.1 cm').waitFor();
  assert.ok(Math.abs(await bladeHeight('50% shade', colors[2]) - 10.1 * 72 / 2.54) < .001);
  await editCell('Row 3, column 3', '3.5');
  assert.equal(await count('50% shade'), 4);
  await editCell('Row 3, column 2', '');
  await properties.getByText(/Use lengths of 0.5–25 cm/).waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /Use lengths/}).click();
  await button('Undo').click();
  await button('Undo').click();
  await button('Undo').click();

  await button('Edit specimen source data').click();
  const reordered = ['Scorches per 100,Bay,Length cm', ...rows.slice().reverse()
    .map(([label, length, marks]) => [marks, label, length].join(','))].join('\n');
  await importCsv(reordered);
  for (const [index, [label, length, scorches]] of rows.entries()) {
    assert.ok(Math.abs(await bladeHeight(label, colors[index]) - length * 72 / 2.54) < .001);
    assert.equal(await count(label), scorches);
  }

  const project = await download('Save project', slug + '.folio.json');
  const saved = JSON.parse(await readFile(project, 'utf8'));
  const bindings = saved.pages[0].items.flatMap(item => item.leafSpecimen ? [item.leafSpecimen.tableBinding] : []);
  assert.equal(bindings.length, 3);
  assert.ok(bindings.every(binding => binding.tableId === bindings[0].tableId));
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await count('Open bay'), 22);
  await paper.screenshot({path: join(output, slug + '.png')});
  await download('Export PDF', slug + '.pdf');

  await text('7.8 cm').click();
  await combo('Specimen source').selectOption('');
  assert.equal(await properties.getByLabel('Length (cm)', {exact: true}).getAttribute('readonly'), null);
  await text('Open bay').waitFor();
  await button('Undo').click();
  await text('7.8 cm').click();
  await page.keyboard.press('Control+c');
  await button('New').click();
  await page.getByLabel('Report title').fill('Copied specimen');
  await button('Create report').click();
  await page.keyboard.press('Control+v');
  await text('7.8 cm').waitFor();
  assert.equal(await count('Open bay'), 22);
  const copiedFile = await download('Save project', 'studio-copied-specimen.folio.json');
  const copied = JSON.parse(await readFile(copiedFile, 'utf8'));
  const copiedBinding = copied.pages[0].items[0].leafSpecimen.tableBinding;
  assert.notEqual(copiedBinding.tableId, bindings[0].tableId);
  assert.ok(copied.tables[copiedBinding.tableId]);
  await editCell('Row 3, column 3', '8.2');
  await text('8.2 cm').waitFor();
  assert.ok(Math.abs(await bladeHeight('Open bay', colors[0]) - 8.2 * 72 / 2.54) < .001);
  assert.deepEqual(errors, []);
  console.log('A life-size plate was authored from blank with linked dimensions and spots, CSV reordering, preflight, portable data, and native PDF export.');
} finally {
  await browser.close();
}
