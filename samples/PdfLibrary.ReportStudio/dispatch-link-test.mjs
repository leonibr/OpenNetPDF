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
  const button = name => page.getByRole('button', {name, exact: true});
  const text = value => paper.getByText(value, {exact: true});
  const chart = paper.locator('[data-item]').filter({has: page.getByText('one bar per MWh', {exact: true})});
  const review = page.getByRole('dialog', {name: 'Review export'});
  async function set(label, value) {
    const input = page.getByRole('spinbutton', {name: label, exact: true});
    await input.fill(value);
    await input.press('Tab');
  }
  async function showCover() {
    await button('Pages').click();
    await button('1 · Cover').click();
  }
  async function goToDispatch() {
    await button('Layers').click();
    await button('Cover shortfall').click();
    await button('Edit dispatch data').click();
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    pending.catch(() => {});
    const response = name === 'Export PDF' ? page.waitForResponse(candidate =>
      candidate.url().endsWith('/api/export') && candidate.request().method() === 'POST') : null;
    await button(name).click();
    if (response) {
      const exported = await response;
      if (!exported.ok()) assert.fail(await exported.text());
    }
    const path = join(output, filename);
    await (await pending).saveAs(path);
    return path;
  }
  const markCount = () => chart.locator('path').evaluateAll(paths =>
    paths.reduce((sum, path) => sum + (path.getAttribute('d').match(/M/g)?.length ?? 0), 0));

  await page.goto(url);
  await text('85 MWh short').waitFor();
  assert.equal(await markCount(), 85);
  await goToDispatch();
  await text('85 MWh').waitFor();
  await text('36 MW short').waitFor();
  await page.getByText('Paste series data', {exact: true}).press('Enter');
  const series = page.getByRole('textbox', {name: 'Series data', exact: true});
  const originalSeries = await series.inputValue();
  await series.fill(originalSeries.replace('18:00', 'renamed'));
  await series.press('Tab');
  await page.getByRole('status').filter({hasText: 'Keep the date or time labels'}).waitFor();
  await text('85 MWh').waitFor();
  const readings = originalSeries.split('\n').map(line => line.split(', '));
  readings.find(([label]) => label === '18:00')[3] = '108';
  await series.fill(readings.map(row => row.join('\t')).join('\n'));
  await series.press('Tab');
  await text('87 MWh').waitFor();
  await text('40 MW short').waitFor();
  await paper.getByText(/112 MW at 15:00 to 108 MW at 18:00/).waitFor();
  await button('Copy values to a new data page').click();
  await text('Scheduled').waitFor();
  const copiedPath = await download('Save project', 'dispatch-copied-values.folio.json');
  const copied = JSON.parse(await readFile(copiedPath, 'utf8'));
  const copyPage = copied.pages.find(entry => entry.name === 'Figure data');
  const rows = copied.tables[copyPage.items[0].tableFrame.tableId].rows;
  assert.equal(rows.find(([label]) => label === '18:00')[3], '108');
  await button('Undo').click();
  await text('87 MWh').waitFor();
  await showCover();
  await text('87 MWh short').waitFor();
  assert.equal(await markCount(), 87);

  await goToDispatch();
  await set('17:30 Calm output', '86');
  await showCover();
  await text('100 MWh short').waitFor();
  assert.equal(await markCount(), 100);
  await button('Undo').click();
  await text('87 MWh').waitFor();
  await showCover();

  await goToDispatch();
  await set('15:30 Calm output', '110');
  await text('89 MWh').waitFor();
  await showCover();
  await text('89 MWh short').waitFor();
  await chart.getByText('15:30', {exact: true}).waitFor();
  assert.equal(await markCount(), 89);
  await button('Undo').click();
  await text('87 MWh').waitFor();
  await button('Redo').click();
  await text('89 MWh short').waitFor();

  const projectPath = await download('Save project', 'the-grid-at-dusk-linked-dispatch.folio.json');
  const project = JSON.parse(await readFile(projectPath, 'utf8'));
  const cover = project.pages[0].items.find(item => item.chart?.dispatchSource);
  const total = project.pages[1].items.find(item => item.dispatchTotalSource);
  const figure = project.pages[1].items.find(item => item.figure?.dispatchId);
  assert.equal(cover.chart.dispatchSource, figure.figure.dispatchId);
  assert.equal(total.dispatchTotalSource, figure.figure.dispatchId);
  assert.equal(cover.chart.rows[0].label, '15:30');
  assert.equal(total.commands.find(command => command.op === 'text').text, '89 MWh');
  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await text('89 MWh short').waitFor();
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-linked-dispatch.png')});
  await download('Export PDF', 'the-grid-at-dusk-linked-dispatch.pdf');

  await goToDispatch();
  await page.locator('#properties').getByRole('button', {name: 'Delete', exact: true}).click();
  await button('Export PDF').click();
  await review.waitFor();
  assert.equal(await review.getByRole('button', {name: /evening dispatch figure is missing/}).count(), 6);
  await review.getByRole('button', {name: 'Close', exact: true}).click();
  await button('Undo').click();
  await text('40 MW short').waitFor();
  await showCover();
  await text('89 MWh short').waitFor();

  assert.deepEqual(errors, []);
  console.log('Dispatch edits and spreadsheet paste update both pages, copy editable data, expand the covered hours, and survive undo, save, reopen, and native PDF export.');
} finally {
  await browser.close();
}
