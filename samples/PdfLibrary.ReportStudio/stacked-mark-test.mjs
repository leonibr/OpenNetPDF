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
  const title = 'Evening dispatch';
  const slug = 'grid-dispatch-authored-from-blank';
  const markCount = color => paper.locator('path[fill="' + color + '"]').evaluateAll(paths =>
    paths.reduce((sum, path) => sum + (path.getAttribute('d').match(/M/g)?.length ?? 0), 0) - 1);
  const total = colors => Promise.all(colors.map(markCount));
  const colors = ['#f7cf5b', '#5e93c9', '#ff7a45'];

  async function set(name, value) {
    const input = properties.getByLabel(name, {exact: true});
    await input.fill(value);
    await input.press('Tab');
  }

  async function editCell(name, value) {
    await button('Edit source data').click();
    await sheet.getByRole('textbox', {name, exact: true}).fill(value);
    await sheet.evaluate(dialog => {
      dialog.dataset.testClosed = 'false';
      dialog.addEventListener('close', () => {dialog.dataset.testClosed = 'true';}, {once: true});
    });
    await button('Apply').click();
    await page.locator('#table-cells[data-test-closed="true"]').waitFor({state: 'attached'});
  }

  async function download(name, filename) {
    const pending = page.waitForEvent('download');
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

  await page.goto(url);
  await text('The Grid').waitFor();
  const template = await (await page.request.get(url + '/api/templates/the-grid-at-dusk')).json();
  const dispatch = template.pages[1].items.find(item => item.figure?.type === 'dispatch').figure;
  const csv = ['Time,Solar,Calm output,Schedule,Windy output', ...dispatch.data.map(([schedule, solar, calm, windy], index) =>
    [dispatch.labels[index], solar, calm, schedule, windy].join(','))].join('\n');
  const expected = dispatch.data.reduce(([sun, wind, shortfall], [schedule, solar, calm]) =>
    [sun + solar / 2, wind + (calm - solar) / 2, shortfall + (schedule - calm) / 2], [0, 0, 0]);

  await button('New').click();
  await page.getByLabel('Report title').fill('Evening dispatch from raw readings');
  await page.locator('#new-paper').selectOption('custom');
  await page.locator('#new-width').fill('612');
  await page.locator('#new-height').fill('560');
  await button('Create report').click();
  await set('Page name', 'Source readings');
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Dispatch readings');
  await button('Create table').click();
  await button('Edit cells').click();
  await page.locator('#table-csv-file').setInputFiles({name: 'dispatch.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)});
  await sheet.getByRole('status').filter({hasText: '14 CSV rows loaded'}).waitFor();
  await button('Apply').click();
  await page.getByText('Table data updated', {exact: true}).waitFor();
  await set('Frame height (pt)', '488');

  await button('+ Add page').click();
  await set('Page name', 'Dispatch chart');
  await button('Move up').click();
  await button('Add chart').click();
  await combo('Style').selectOption('stacked-marks');
  await set('Chart title', title);
  await set('Chart width (pt)', '540');
  await set('Chart height (pt)', '472');
  await set('X (pt)', '36');
  await set('Y (pt)', '44');
  await set('Value unit', 'MW');
  await set('Value per mark', '2');
  await set('Label color', '#e3edf7');
  await set('Background', '#101b2b');
  await combo('Data source').selectOption({label: 'Dispatch readings'});
  await button('Remove series 4').click();
  const subtract = async (n, label) => {
    await combo('Subtract from series ' + n).selectOption({label});
  };
  await subtract(2, 'Solar');
  await subtract(3, 'Calm output');
  await set('Series 2 legend', 'Wind delivered');
  await set('Series 3 legend', 'Short of schedule');
  for (const [index, color] of colors.entries()) await set('Series ' + (index + 1) + ' color', color);
  await text('One bar = 2 MW').waitFor();
  await text('Wind delivered').waitFor();
  await text('Short of schedule').waitFor();
  assert.deepEqual(await total(colors), expected);

  await button('Move series 2 down the stack').click();
  assert.deepEqual(await total(colors), expected);
  assert.ok(await paper.getByText('Wind delivered', {exact: true}).evaluate(node =>
    node.getBoundingClientRect().left < [...document.querySelectorAll('#paper text')].find(el => el.textContent === 'Solar').getBoundingClientRect().left));
  await button('Undo').click();

  await button('Add chart data row').click();
  await combo('Row 1 value column').selectOption({label: 'Windy output'});
  await set('Row 1 label', 'Windy MW');
  await text('Windy MW').waitFor();
  await combo('Label peak series').selectOption({label: 'Short of schedule'});
  await set('Peak label suffix', 'short');
  await text('36 MW short').waitFor();
  await editCell('Row 7, column 5', '154');
  await text('154').waitFor();
  assert.deepEqual(await total(colors), expected);
  await button('Undo').click();
  await text('152').waitFor();

  await editCell('Row 7, column 4', '150');
  await text('38 MW short').waitFor();
  assert.deepEqual(await total(colors), [expected[0], expected[1], expected[2] + 1]);
  await editCell('Row 7, column 4', '');
  assert.deepEqual(await total(colors), [expected[0], expected[1] - 56, expected[2] - 18]);
  await button('Undo').click();
  await editCell('Row 7, column 4', '149');
  await paper.getByText(/non-negative multiples/).waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /multiples/}).click();
  await button('Undo').click();
  await button('Undo').click();
  assert.deepEqual(await total(colors), expected);

  const project = await download('Save project', slug + '.folio.json');
  const model = JSON.parse(await readFile(project, 'utf8'));
  const chart = model.pages[0].items[0].chart;
  const source = model.tables[chart.binding.tableId];
  assert.equal(chart.binding.series[1].subtractColumn, source.columns[1].id);
  assert.equal(chart.binding.series[2].subtractColumn, source.columns[2].id);
  assert.equal(chart.marks.valuePerMark, 2);
  assert.equal(chart.markTable.rows[0].column, source.columns[4].id);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.deepEqual(await total(colors), expected);
  await paper.screenshot({path: join(output, slug + '.png')});
  await download('Export PDF', slug + '.pdf');

  await text(title).click();
  await button('Detach chart data').click();
  await text('Windy MW').waitFor();
  await text('152').waitFor();
  await text('36 MW short').waitFor();
  assert.deepEqual(await total(colors), expected);
  assert.deepEqual(errors, []);
  console.log('Recreated the Grid dispatch mark stacks from its raw readings with subtraction, reordering, source edits, gap handling, PDF preflight, project reopening and native export.');
} finally {
  await browser.close();
}
