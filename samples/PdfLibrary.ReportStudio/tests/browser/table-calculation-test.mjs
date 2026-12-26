import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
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
  const glyph = value => paper.getByText(value, {exact: true});
  const button = name => page.getByRole('button', {name, exact: true});
  const sheet = page.getByRole('dialog', {name: 'Edit table data'});
  const cell = name => sheet.getByRole('textbox', {name, exact: true});
  const calc = name => sheet.getByRole('combobox', {name, exact: true});
  const id = randomUUID;
  const tableId = id(), sourceId = id();
  const columns = names => names.map(label => ({id: id(), label, weight: 1, align: 'left'}));
  const metrics = columns(['Bay', 'Daily liters', 'Harvest kg', 'Liters per kg', 'Median °C', 'Scorches']);
  const source = columns(['Name', 'A', 'B', 'Scorch count']);
  metrics[3].calculation = {kind: 'ratio', numerator: metrics[1].id, denominator: metrics[2].id, factor: 42, precision: 0};
  metrics[4].calculation = {kind: 'median', tableId: sourceId, labelColumn: metrics[0].id, precision: 1};
  metrics[5].calculation = {kind: 'lookup', tableId: sourceId, labelColumn: metrics[0].id,
    keyColumn: source[0].id, valueColumn: source[3].id};
  const theme = {headerFill: '#294735', headerText: '#ffffff', fontSize: 10, padding: 7, rowHeight: 24, stripe: true};
  const fixture = {
    title: 'Calculated harvest results', pages: [{id: id(), name: 'Harvest', width: 612, height: 792, items: [{
      id: id(), name: 'Harvest results', kind: 'table', x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: [],
      tableFrame: {tableId, x: 36, y: 72, width: 540, height: 250, order: 0, first: 0, end: 0, overflow: 0}
    }]}],
    tables: {
      [tableId]: {...theme, name: 'Harvest results', columns: metrics, rows: [['A', '12', '6', '', '', ''], ['B', '4', '3', '', '', '']]},
      [sourceId]: {...theme, name: 'Hidden observations', columns: source, rows: [
        ['A', '29', '20', '4'], ['B', '33', '24', '8'], ['Other', '31', '22', '2']
      ]}
    }
  };
  async function apply() {
    await sheet.evaluate(dialog => {
      dialog.dataset.testClosed = 'false';
      dialog.addEventListener('close', () => {dialog.dataset.testClosed = 'true';}, {once: true});
    });
    await button('Apply').click();
    await page.locator('#table-cells[data-test-closed="true"]').waitFor({state: 'attached'});
  }
  async function save(name) {
    const pending = page.waitForEvent('download');
    await button('Save project').click();
    const file = join(output, name);
    await (await pending).saveAs(file);
    return file;
  }
  async function newReport(name) {
    await button('New').click();
    await page.getByLabel('Report title').fill(name);
    await button('Create report').click();
  }
  async function inspectCopied(file) {
    const model = JSON.parse(await readFile(file, 'utf8'));
    const frame = model.pages.at(-1).items[0].tableFrame;
    const results = model.tables[frame.tableId];
    const median = results.columns.find(column => column.calculation?.kind === 'median').calculation;
    const lookup = results.columns.find(column => column.calculation?.kind === 'lookup').calculation;
    assert.notEqual(frame.tableId, tableId);
    assert.notEqual(median.tableId, sourceId);
    assert.equal(median.tableId, lookup.tableId);
    assert.deepEqual(model.tables[median.tableId].rows, fixture.tables[sourceId].rows);
  }

  await page.goto(url);
  await glyph('The Grid').waitFor();
  await page.locator('#open-file').setInputFiles({
    name: 'calculated.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(fixture))
  });
  await page.getByText('Project opened', {exact: true}).waitFor();
  await glyph('84').waitFor();
  await glyph('31').waitFor();

  await glyph('84').dblclick();
  assert.equal(await cell('Row 1, column 6').inputValue(), '4');
  assert.equal(await cell('Row 1, column 4').getAttribute('readonly'), '');
  await cell('Row 1, column 3').fill('0');
  assert.equal(await cell('Row 1, column 4').inputValue(), '');
  await apply();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /nonzero denominator/}).click();
  await button('Undo').click();
  await glyph('84').waitFor();

  await glyph('84').dblclick();
  await cell('Header 2').click();
  await calc('Calculation').selectOption('ratio');
  await calc('Numerator column').selectOption({label: 'Liters per kg'});
  assert.match(await sheet.locator('#calculation-message').textContent(), /refer to one another/);
  await button('Cancel').click();
  await glyph('84').waitFor();

  await glyph('84').dblclick();
  await page.locator('#table-csv-file').setInputFiles({
    name: 'inputs-only.csv', mimeType: 'text/csv',
    buffer: Buffer.from('Harvest kg,Bay,Daily liters\n6,A,15\n3,B,4\n')
  });
  await sheet.getByRole('status').filter({hasText: '2 CSV rows loaded'}).waitFor();
  assert.equal(await cell('Row 1, column 4').inputValue(), '105');
  assert.equal(await cell('Row 1, column 5').inputValue(), '31');
  assert.equal(await cell('Row 2, column 6').inputValue(), '8');
  await apply();
  await glyph('105').waitFor();

  const file = await save('studio-calculated-table.folio.json');
  await glyph('105').click();
  await page.keyboard.press('Control+c');
  await newReport('Copied calculated table');
  await page.keyboard.press('Control+v');
  await glyph('105').waitFor();
  await inspectCopied(await save('studio-calculated-table-copied.folio.json'));

  await newReport('Imported calculated table');
  await page.locator('#import-pages-file').setInputFiles(file);
  await page.getByRole('dialog', {name: 'Import report pages'}).getByRole('button', {name: 'Import selected pages'}).click();
  await glyph('105').waitFor();
  await inspectCopied(await save('studio-calculated-table-imported.folio.json'));
  await glyph('105').click();
  await button('Edit Hidden observations').click();
  await cell('Row 1, column 2').fill('40');
  await apply();
  await glyph('33').waitFor();
  const download = page.waitForEvent('download');
  await button('Export PDF').click();
  await (await download).saveAs(join(output, 'studio-calculated-table.pdf'));
  assert.deepEqual(errors, []);
  console.log('Calculated columns verified with live previews, zero denominators, cycles, CSV reordering, hidden source copying, page import and native PDF.');
} finally {
  await browser.close();
}
