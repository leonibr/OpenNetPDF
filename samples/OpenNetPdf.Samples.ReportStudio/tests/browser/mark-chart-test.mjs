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
  const button = name => page.getByRole('button', {name, exact: true});
  const field = name => page.locator('#properties').getByLabel(name, {exact: true});
  const combo = name => page.getByRole('combobox', {name, exact: true});
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const grid = page.getByRole('dialog', {name: 'Edit table data'});
  const markCount = layer => layer.locator('path').evaluateAll(paths =>
    paths.reduce((total, path) => total + (path.getAttribute('d').match(/M/g)?.length ?? 0), 0));

  async function set(name, value) {
    const input = field(name);
    await input.fill(value);
    await input.press('Tab');
  }

  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    pending.catch(() => {});
    const response = name === 'Export PDF' ? page.waitForResponse(res =>
      res.url().endsWith('/api/export') && res.request().method() === 'POST') : null;
    await button(name).click();
    if (response) {
      const accepted = await response;
      if (!accepted.ok()) assert.fail(await accepted.text());
    }
    const path = join(output, filename);
    await (await pending).saveAs(path);
    return path;
  }

  await page.goto(url);
  await text('85 MWh short').waitFor();
  const chart = paper.locator('[data-item]').filter({has: page.getByText('one bar per MWh', {exact: true})});
  assert.equal(await markCount(chart), 85);
  const originalExport = await download('Export PDF', 'the-grid-at-dusk-editable-mark-baseline.pdf');
  const original = await page.request.get(url + '/api/templates/the-grid-at-dusk');
  const baseline = await page.request.post(url + '/api/export', {data: await original.json()});
  assert.deepEqual(await readFile(originalExport), await baseline.body());

  await button('Layers').click();
  await button('Cover shortfall').click();
  await button('Detach dispatch data').click();
  const rows = await field('Label, value per line').inputValue();
  assert.match(rows, /18:00, 18/);
  await set('Label, value per line', rows.replace('18:00, 18', '18:00, 20'));
  await text('87 MWh short').waitFor();
  assert.equal(await markCount(chart), 87);

  await set('Label, value per line', rows.replace('18:00, 18', '18:00, 18.5'));
  await text('Use whole values from 0 to 200 and at most 2,000 marks in total.').waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /Use whole values/}).click();
  await button('Undo').click();
  await text('87 MWh short').waitFor();

  const edited = await download('Save project', 'the-grid-at-dusk-edited-marks.folio.json');
  const scene = JSON.parse(await readFile(edited, 'utf8'));
  assert.equal(scene.pages[0].items.find(item => item.chart?.style === 'marks').chart.rows[4].value, 20);
  await page.locator('#open-file').setInputFiles(edited);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await markCount(chart), 87);
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-edited-marks.png')});
  await download('Export PDF', 'the-grid-at-dusk-edited-marks.pdf');

  await button('New').click();
  await page.getByLabel('Report title').fill('Mark chart from table');
  await button('Create report').click();
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Survey counts');
  await button('Create table').click();
  await button('Edit cells').click();
  await page.locator('#table-csv-file').setInputFiles({
    name: 'counts.csv', mimeType: 'text/csv', buffer: Buffer.from('Team,Responses,Previous\nNorth,3,2\nWest,5,3\n')
  });
  await grid.getByRole('status').filter({hasText: '2 CSV rows loaded'}).waitFor();
  await button('Apply').click();

  await button('+ Add page').click();
  await button('Add chart').click();
  await combo('Style').selectOption('marks');
  await combo('Data source').selectOption({label: 'Survey counts'});
  await combo('Heading').selectOption('total');
  await set('Total suffix', 'responses');
  await combo('Series 1').locator('option:checked').filter({hasText: 'Responses'}).waitFor({state: 'attached'});
  await text('8 responses').waitFor();
  const linked = paper.locator('[data-item]').filter({has: page.getByText('one bar per unit', {exact: true})});
  assert.equal(await markCount(linked), 8);
  await button('Edit source data').click();
  await grid.getByRole('textbox', {name: 'Row 1, column 2', exact: true}).fill('4');
  await button('Apply').click();
  await text('9 responses').waitFor();
  assert.equal(await markCount(linked), 9);
  await download('Export PDF', 'studio-linked-marks.pdf');

  await combo('Style').selectOption('total');
  await combo('Subtract from series 1').selectOption({label: 'Previous'});
  await set('Series 1 multiplier', '2');
  await text('8').waitFor();
  await text('Performance by period').waitFor();

  assert.deepEqual(errors, []);
  console.log('Native mark charts match the original cover, recalculate totals, and update from a linked data table.');
} finally {
  await browser.close();
}
