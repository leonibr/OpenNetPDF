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
  page.setDefaultTimeout(10000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const button = name => page.getByRole('button', {name, exact: true});
  const combo = name => page.getByRole('combobox', {name, exact: true});
  const grid = page.getByRole('dialog', {name: 'Edit table data'});
  const marks = paper.locator('path[fill="#c36830"]');
  const source = () => button('Edit source data').click();

  async function create(title) {
    await button('New').click();
    await page.getByLabel('Report title').fill(title);
    await button('Create report').click();
  }

  async function set(control, value) {
    await control.fill(value);
    await control.press('Tab');
  }

  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    await button(name).click();
    const filenamePath = join(output, filename);
    await (await pending).saveAs(filenamePath);
    return filenamePath;
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  await create('Shared climate data');
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Climate readings');
  await button('Create table').click();
  await button('Edit cells').click();
  await page.locator('#table-csv-file').setInputFiles({
    name: 'readings.csv', mimeType: 'text/csv',
    buffer: Buffer.from('\ufeffDay,Open bay,Shaded bay\r\n"July, 29",31,-5\r\nJuly 30,36.1,\r\n"July ""31""",32,27\r\n')
  });
  await grid.getByRole('status').filter({hasText: '3 CSV rows loaded'}).waitFor();
  assert.equal(await grid.getByRole('textbox', {name: 'Row 1, column 1', exact: true}).inputValue(), 'July, 29');
  assert.equal(await grid.getByRole('textbox', {name: 'Row 3, column 1', exact: true}).inputValue(), 'July "31"');
  await button('Apply').click();
  await text('36.1').waitFor();

  await button('+ Add page').click();
  await button('Add chart').click();
  await set(page.getByLabel('Chart title', {exact: true}), 'Change from target');
  await combo('Data source').selectOption({label: 'Climate readings'});
  await combo('Style').selectOption('line');
  assert.equal(await combo('Series 1').locator('option:checked').textContent(), 'Open bay');
  assert.equal(await combo('Series 2').locator('option:checked').textContent(), 'Shaded bay');
  await text('Open bay').waitFor();
  await text('Shaded bay').waitFor();
  await paper.locator('text').filter({hasText: /^-\d+$/}).first().waitFor();
  assert.equal(await marks.count(), 3); // Legend plus two markers with no line across the gap.

  await source();
  await grid.getByRole('textbox', {name: 'Row 2, column 3', exact: true}).fill('−3');
  await button('Apply').click();
  await marks.nth(5).waitFor();
  assert.equal(await marks.count(), 6);
  await button('1 · Page 1').click();
  await text('−3').waitFor();
  await button('2 · Untitled page').click();
  await text('Change from target').click();
  await source();
  await grid.getByRole('textbox', {name: 'Header 3', exact: true}).click();
  await button('Delete column').click();
  await button('Apply').click();
  await text('Choose a label column and available value columns.').waitFor();
  await button('Export PDF').click();
  const review = page.getByRole('dialog', {name: 'Review export'});
  await review.getByRole('button', {name: /available value columns/}).click();
  await button('Undo').click();
  await text('Shaded bay').waitFor();
  await source();
  await page.locator('#table-csv-file').setInputFiles({
    name: 'reordered.csv', mimeType: 'text/csv',
    buffer: Buffer.from('Day,Shaded bay,Open bay\n"July, 29",-5,31\nJuly 30,−3,36.1\nJuly 31,27,32\n')
  });
  await grid.getByRole('status').filter({hasText: '3 CSV rows loaded'}).waitFor();
  await button('Apply').click();
  await text('Shaded bay').waitFor();
  assert.equal(await combo('Series 2').locator('option:checked').textContent(), 'Shaded bay');

  await download('Export PDF', 'studio-linked-chart.pdf');
  const file = await download('Save project', 'studio-linked-chart.folio.json');
  const saved = JSON.parse(await readFile(file, 'utf8'));
  const binding = saved.pages[1].items[0].chart.binding;
  assert.equal(binding.tableId, saved.pages[0].items[0].tableFrame.tableId);
  assert.equal(binding.series[1].column, saved.tables[binding.tableId].columns[1].id);
  await page.locator('#open-file').setInputFiles(file);
  await text('−3').waitFor();
  await button('2 · Untitled page').click();
  await text('Change from target').click();
  await page.keyboard.press('Control+c');
  await create('Independent linked chart');
  await page.keyboard.press('Control+v');
  await text('Shaded bay').waitFor();
  await source();
  assert.equal(await grid.getByRole('textbox', {name: 'Row 2, column 2', exact: true}).inputValue(), '−3');
  await button('Cancel').click();
  await button('Detach chart data').click();
  assert.equal(await marks.count(), 6);

  await page.locator('#template').selectOption('how-a-leaf-learns-summer');
  await text('learns').waitFor();
  await button('3 · Page 3').click();
  await button('Layers').click();
  await button('Canopy temperature').click();
  await button('Copy values to a new data page').click();
  await paper.getByText('Open bay', {exact: true}).waitFor();
  await set(page.getByLabel('Frame height (pt)', {exact: true}), '352');
  await button('Add chart').click();
  await combo('Data source').selectOption({label: 'Canopy temperature data'});
  await combo('Style').selectOption('line');
  await combo('Value axis').selectOption('fit');
  await set(page.getByLabel('Chart title', {exact: true}), 'Canopy temperature by treatment');
  await set(page.getByLabel('Value unit', {exact: true}), '°C');
  await set(page.getByLabel('Chart width (pt)', {exact: true}), '540');
  await set(page.getByLabel('Chart height (pt)', {exact: true}), '330');
  await set(page.getByLabel('X (pt)', {exact: true}), '36');
  await set(page.getByLabel('Y (pt)', {exact: true}), '410');
  await text('40 °C').waitFor();
  assert.equal(await combo('Series 3').locator('option:checked').textContent(), '50% shade');
  await page.screenshot({path: join(output, 'studio-linked-chart.png')});
  await download('Export PDF', 'how-a-leaf-learns-summer-linked-chart.pdf');
  await download('Save project', 'how-a-leaf-learns-summer-linked-chart.folio.json');
  assert.deepEqual(errors, []);
  console.log('Linked charts verified: CSV quoting, stable columns, signed series, gaps, edit propagation, preflight, cross-project copy, and charting the original Leaf readings.');
} finally {
  await browser.close();
}
