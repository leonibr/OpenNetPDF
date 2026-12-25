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
  const filename = 'leaf-canopy-authored-from-blank';
  const title = 'Midday canopy temperature';
  const band = paper.locator('path[fill="#eabd68"][fill-opacity="0.34"]');
  const range = paper.locator('path[fill="#f4ca73"][fill-opacity="0.45"]');
  const polygons = async () => (await band.getAttribute('d')).match(/M/g)?.length ?? 0;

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
    await button('Edit source data').click();
    await sheet.getByRole('textbox', {name, exact: true}).fill(value);
    await applyTable();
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

  await page.goto(url);
  await text('The Grid').waitFor();
  const templates = await page.request.get(url + '/api/templates/how-a-leaf-learns-summer');
  const report = await templates.json();
  const canopy = report.pages[2].items.find(item => item.name === 'Canopy temperature').figure;
  const csv = [['Date', ...canopy.columns], ...canopy.data.map((row, i) => [canopy.labels[i], ...row])]
    .map(row => row.join(',')).join('\n');

  await button('New').click();
  await page.getByLabel('Report title').fill('Greenhouse heat and shade');
  await page.locator('#new-paper').selectOption('custom');
  await page.locator('#new-width').fill('612');
  await page.locator('#new-height').fill('500');
  await button('Create report').click();
  await set('Page name', 'Canopy readings');
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Canopy readings');
  await button('Create table').click();
  await button('Edit cells').click();
  await page.locator('#table-csv-file').setInputFiles({name: 'canopy.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)});
  await sheet.getByRole('status').filter({hasText: '12 CSV rows loaded'}).waitFor();
  await applyTable();
  await set('Frame height (pt)', '428');

  await button('+ Add page').click();
  await set('Page name', 'Canopy temperature');
  await button('Move up').click();
  await button('Add chart').click();
  await combo('Style').selectOption('line');
  await combo('Value axis').selectOption('fit');
  await combo('Target grid intervals').selectOption('6');
  await set('Chart title', title);
  await set('Chart width (pt)', '540');
  await set('Chart height (pt)', '412');
  await set('X (pt)', '36');
  await set('Y (pt)', '44');
  await set('Value unit', '°C');
  await set('Chart paper', '#f6f0e1');
  await set('Chart ink', '#1f3a2c');
  await combo('Data source').selectOption({label: 'Canopy readings'});
  await combo('Series labels').selectOption('end');
  await set('Series 1 color', '#9a4a1c');
  await set('Series 2 color', '#4f8138');
  await set('Series 3 color', '#2f5e48');
  await button('Add comparison fill').click();
  await set('Comparison color', '#eabd68');
  await button('Draw range on chart').click();
  const july27 = await text('27 Jul').boundingBox();
  const august3 = await text('3 Aug').boundingBox();
  const from = july27.x + july27.width / 2;
  const to = (from + august3.x + august3.width / 2) / 2;
  const y = (july27.y + (await text(title).boundingBox()).y) / 2;
  await page.mouse.move(from, y);
  await page.mouse.down();
  await page.mouse.move(to, y, {steps: 6});
  await paper.locator('.chart-range-preview').waitFor();
  await page.mouse.up();
  assert.equal(await combo('Highlight from').inputValue(), '27 Jul');
  assert.equal(await combo('Highlight through').inputValue(), '30 Jul');
  await set('Range caption', 'Hot spell');
  await text('Hot spell').waitFor();
  await text('36 °C').waitFor();
  await range.waitFor();
  await text('35.6').waitFor();
  await text('30.4').waitFor();
  await text('28.9').waitFor();
  assert.equal(await polygons(), 11);
  await button('Remove highlighted range').press('Enter');
  await text('Hot spell').waitFor({state: 'hidden'});
  await button('Add highlighted range').press('Enter');
  await combo('Highlight from').waitFor();
  await button('Undo').click();
  await button('Undo').click();
  await text('Hot spell').waitFor();
  assert.equal(await combo('Highlight through').inputValue(), '30 Jul');

  // Crossing series split the filled span. Blank readings open a gap.
  await editCell('Row 7, column 2', '25.2');
  assert.equal(await polygons(), 13);
  await button('Undo').click();
  await editCell('Row 8, column 3', '');
  assert.equal(await polygons(), 9);
  assert.equal(await text('30.4').count(), 0);
  await button('Undo').click();
  await editCell('Row 8, column 2', '36.3');
  await text('36.3').waitFor();
  await button('Undo').click();
  await text('35.6').waitFor();

  await editCell('Row 7, column 1', 'Renamed');
  await properties.getByText(/Choose unique available dates/).waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /highlighted range/}).click();
  await button('Undo').click();
  await text('Hot spell').waitFor();

  const project = await download('Save project', filename + '.folio.json');
  const saved = JSON.parse(await readFile(project, 'utf8'));
  const chart = saved.pages[0].items[0].chart;
  assert.equal(chart.lineStyle.highlight.from, '27 Jul');
  assert.equal(chart.lineStyle.highlight.to, '30 Jul');
  assert.equal(chart.lineStyle.band.first, chart.binding.series[0].column);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await polygons(), 11);
  await paper.screenshot({path: join(output, filename + '.png')});
  await download('Export PDF', filename + '.pdf');

  await text(title).click();
  await button('Detach chart data').click();
  assert.equal(await polygons(), 11);
  await text('Hot spell').waitFor();

  await button('Undo').click();
  await text(title).click();
  await page.getByText('Chart scale and target', {exact: true}).click();
  await combo('Horizontal axis').selectOption('date');
  await button('Apply scale and target').click();
  await properties.getByText(/Enter dates as YYYY-MM-DD/).waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /dates as YYYY-MM-DD/}).click();
  await button('Edit source data').click();
  const datedCsv = [['Date', ...canopy.columns], ...canopy.data.map((row, i) => [new Date(Date.UTC(2026, 6,
    6 + Math.floor(i / 2) * 7 + i % 2 * 3)).toISOString().slice(0, 10), ...row])]
    .map(row => row.join(',')).join('\n');
  await page.locator('#table-csv-file').setInputFiles({name: 'dates.csv', mimeType: 'text/csv', buffer: Buffer.from(datedCsv)});
  await sheet.getByRole('status').filter({hasText: '12 CSV rows loaded'}).waitFor();
  await applyTable();
  await combo('Highlight from').selectOption('2026-07-27');
  await combo('Highlight through').selectOption('2026-07-30');
  const calendarTick = await text('27 Jul').boundingBox();
  const nextTick = await text('3 Aug').boundingBox();
  const calendarStart = calendarTick.x + calendarTick.width / 2;
  const calendarEnd = calendarStart + (nextTick.x + nextTick.width / 2 - calendarStart) * 3 / 7;
  await button('Draw range on chart').click();
  await page.mouse.move(calendarStart, y);
  await page.mouse.down();
  await page.mouse.move(calendarEnd, y, {steps: 6});
  await paper.locator('.chart-range-preview').waitFor();
  await page.mouse.up();
  assert.equal(await combo('Highlight from').inputValue(), '2026-07-27');
  assert.equal(await combo('Highlight through').inputValue(), '2026-07-30');
  await editCell('Row 2, column 1', '2026-07-06');
  await properties.getByText(/Enter dates as YYYY-MM-DD/).waitFor();
  await button('Undo').click();
  await text('Hot spell').waitFor();
  await download('Export PDF', 'leaf-canopy-calendar-axis.pdf');
  assert.deepEqual(errors, []);
  console.log('Canopy chart rebuilt from raw readings with calendar spacing, range highlights, live callouts, comparison fill, data preflight, and native PDF export.');
} finally {
  await browser.close();
}
