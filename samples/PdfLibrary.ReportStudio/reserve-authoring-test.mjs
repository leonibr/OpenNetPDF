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
  const slug = 'grid-lease-comparison-authored-from-blank';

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
  async function editRow(cell, value) {
    await button('Edit lease source data').click();
    await sheet.getByRole('textbox', {name: cell, exact: true}).fill(value);
    await applyTable();
  }
  async function screenPoint(x, y) {
    return paper.locator('svg').first().evaluate((svg, {x, y}) => {
      const point = new DOMPoint(x, y).matrixTransform(svg.getScreenCTM());
      return {x: point.x, y: point.y};
    }, {x, y});
  }
  async function clickPoint(x, y) {
    const point = await screenPoint(x, y);
    await page.mouse.click(point.x, point.y);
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
  const shortfallMarks = async () => paper.locator('path[fill="#ff7a45"]').evaluateAll(paths =>
    paths.reduce((sum, path) => sum + (path.getAttribute('d').match(/M/g)?.length ?? 0), 0) - 1);
  const prose = async () => (await paper.locator('text').allTextContents()).join(' ');
  async function selectStudy() {
    await button('Layers').click();
    await button('Battery lease scenarios').click();
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  const original = await (await page.request.get(url + '/api/templates/the-grid-at-dusk')).json();
  const source = original.pages[1].items.find(item => item.figure?.type === 'dispatch').figure;
  const csv = ['Time,Solar,Calm output,Schedule,Windy output', ...source.data.map(([schedule, solar, calm, windy], index) =>
    [source.labels[index], solar, calm, schedule, windy].join(','))].join('\n');

  await button('New').click();
  await page.getByLabel('Report title').fill('Fictional evening dispatch and lease trial');
  await button('Create report').click();
  await set('Page name', 'Dispatch readings');
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Dispatch readings');
  await button('Create table').click();
  await button('Edit cells').click();
  await page.locator('#table-csv-file').setInputFiles({name: 'raw-dispatch.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)});
  await sheet.getByRole('status').filter({hasText: '14 CSV rows loaded'}).waitFor();
  await applyTable();
  await set('Frame height (pt)', '630');

  await button('+ Add page').click();
  await set('Page name', 'Dispatch chart');
  await button('Move up').click();
  await button('Add chart').click();
  await combo('Style').selectOption('stacked-marks');
  await set('Chart title', 'Evening dispatch');
  await set('Chart width (pt)', '540');
  await set('Chart height (pt)', '580');
  await set('X (pt)', '36');
  await set('Y (pt)', '106');
  await set('Value unit', 'MW');
  await set('Value per mark', '2');
  await set('Label color', '#e3edf7');
  await set('Background', '#101b2b');
  await combo('Data source').selectOption({label: 'Dispatch readings'});
  await button('Remove series 4').click();
  await combo('Subtract from series 2').selectOption({label: 'Solar'});
  await combo('Subtract from series 3').selectOption({label: 'Calm output'});
  await set('Series 1 color', '#f7cf5b');
  await set('Series 2 color', '#5e93c9');
  await set('Series 3 color', '#ff7a45');
  await set('Series 2 legend', 'Wind delivered');
  await set('Series 3 legend', 'Short of schedule');
  assert.equal(await shortfallMarks(), 85);

  await button('+ Add page').click();
  await set('Page name', 'Lease trial');
  await button('Move up').click();
  await button('Rectangle').click();
  const top = await screenPoint(2, 2);
  const bottom = await screenPoint(610, 790);
  await page.mouse.move(top.x, top.y);
  await page.mouse.down();
  await page.mouse.move(bottom.x, bottom.y, {steps: 8});
  await page.mouse.up();
  await set('Path fill', '#eef2f5');
  await button('Text').click();
  await clickPoint(36, 47);
  await set('Text', 'FICTIONAL DISPATCH STUDY');
  await combo('Font').selectOption('3');
  await set('Size (pt)', '11');
  await set('Fill', '#4a586b');

  await button('Place lease comparison').click();
  await clickPoint(28, 263);
  await combo('Shortfall data source').selectOption({label: 'Dispatch readings'});
  await combo('Shortfall value column').selectOption({label: 'Schedule'});
  await combo('Subtract output column').selectOption({label: 'Calm output'});
  await combo('Source value unit').selectOption('MW');
  await set('First dispatch row', '3');
  await set('Dispatch slots', '9');
  await text('81 of 85 MWh').waitFor();
  await text('$1,429').waitFor();
  await text('Under 56').waitFor();
  await button('Insert linked trial summary').click();
  await text('Trial 30 MW.').waitFor();
  assert.match(await prose(), /Approve \$240,000.*81 of the 85 MWh/);

  await selectStudy();
  const calmEvenings = page.getByRole('spinbutton', {name: 'Calm evenings', exact: true});
  const previousEvenings = await calmEvenings.inputValue();
  const previousSummary = await prose();
  await set('Calm evenings', '400');
  await page.getByRole('status').filter({hasText: 'calm evenings no greater than trial days'}).waitFor();
  assert.equal(await calmEvenings.inputValue(), previousEvenings);
  assert.equal(await prose(), previousSummary);
  await set('Calm evenings', '12');
  await text('Under 65').waitFor();
  await set('Shortfall charge ($/MWh)', '400');
  await text('Under 50').waitFor();
  await text('$400 charge for each MWh we fail to deliver').waitFor();
  await set('Trial days', '60');
  await set('Trial starts', '2027-02-03');
  assert.match(await prose(), /60 days from 3 February 2027/);
  for (let i = 0; i < 4; i++) await button('Undo').click();
  await text('Under 56').waitFor();

  await editRow('Row 7, column 4', '150');
  await text('81 of 86 MWh').waitFor();
  assert.match(await prose(), /81 of the 86 MWh/);
  await button('Pages').click();
  await button('2 · Dispatch chart').click();
  assert.equal(await shortfallMarks(), 86);
  await button('1 · Lease trial').click();
  await selectStudy();
  await editRow('Row 3, column 3', '120');
  await text('79 of 84 MWh').waitFor();
  await button('Undo').click();
  await text('81 of 86 MWh').waitFor();
  await editRow('Row 7, column 1', '18:15');
  await properties.getByText(/consecutive half-hour readings/).waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /consecutive half-hour readings/}).click();
  await button('Undo').click();
  await button('Undo').click();
  await text('81 of 85 MWh').waitFor();

  const project = await download('Save project', slug + '.folio.json');
  const saved = JSON.parse(await readFile(project, 'utf8'));
  const study = saved.pages[0].items.find(item => item.reserveStudy).reserveStudy;
  assert.equal(study.tableBinding.tableId, saved.pages[1].items[0].chart.binding.tableId);
  assert.equal(study.tableBinding.tableId, saved.pages[2].items[0].tableFrame.tableId);
  assert.deepEqual(study.shortfalls, [2, 6, 11, 16, 18, 15, 10, 5, 2]);
  assert.equal(saved.pages[0].items.find(item => item.textBlock?.binding === 'reserve-summary').textBlock.reserveSource, study.id);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await text('81 of 85 MWh').waitFor();
  await paper.screenshot({path: join(output, slug + '.png')});
  await download('Export PDF', slug + '.pdf');

  await selectStudy();
  await combo('Shortfall data source').selectOption('');
  await set('Half-hour time, shortfall MWh', '18:00, 12\n18:30, 8\n19:00, 4');
  assert.equal(await text('24 of 24 MWh').count(), 2);
  assert.match(await prose(), /24 of the 24 MWh/);
  assert.deepEqual(errors, []);
  console.log('Lease trial authored from blank with shared dispatch readings, fixed assumptions, linked summary, stale-data preflight, persistence, and native PDF export.');
} finally {
  await browser.close();
}
