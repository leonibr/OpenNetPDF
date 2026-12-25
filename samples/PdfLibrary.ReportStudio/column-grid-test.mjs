import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const paper = page.locator('#paper');
  const button = name => page.getByRole('button', {name, exact: true});
  const grid = page.getByRole('region', {name: 'Column grid', exact: true});
  const columns = grid.getByRole('combobox', {name: 'Guide columns'});
  const gutter = unit => grid.getByRole('spinbutton', {name: 'Guide gutter (' + unit + ')'});
  const guides = paper.locator('.column-grid-guides');
  const edges = guides.locator('.column-grid-edge');
  const positions = () => edges.evaluateAll(lines => lines.map(line => Number(line.getAttribute('x1'))));

  async function set(control, value) {
    await control.fill(String(value));
    await control.press('Tab');
  }

  async function point(x, y) {
    return paper.locator(':scope > svg').evaluate((node, [x, y]) => {
      const screen = new DOMPoint(x, y).matrixTransform(node.getScreenCTM());
      return [screen.x, screen.y];
    }, [x, y]);
  }

  async function drag(from, to) {
    await page.mouse.move(...await point(...from));
    await page.mouse.down();
    await page.mouse.move(...await point(...to), {steps: 10});
    await page.mouse.up();
  }

  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }

  async function showGridOptions() {
    if (!(await columns.isVisible())) await grid.getByText('Column grid', {exact: true}).click();
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await button('New').click();
  await page.getByLabel('Report title', {exact: true}).fill('Editorial grid proof');
  await button('Create report').click();
  const blank = await download('Export PDF');
  await showGridOptions();
  await columns.selectOption('3');
  await set(gutter('in'), .25);
  assert.deepEqual(await positions(), [204, 222, 390, 408]);
  assert.equal(await guides.getAttribute('data-inherited'), 'false');
  await set(gutter('in'), 4.25);
  await page.getByText('Use a gutter that leaves at least 2 points for each column.', {exact: true}).waitFor();
  assert.equal(await gutter('in').inputValue(), '0.25');
  await page.getByLabel('Ruler unit', {exact: true}).selectOption('cm');
  assert.equal(await gutter('cm').inputValue(), '0.635');
  await page.getByLabel('Ruler unit', {exact: true}).selectOption('in');
  assert.deepEqual(await download('Export PDF'), blank);

  await button('Rectangle').click();
  await drag([224, 148], [388, 213]);
  assert.equal(await page.getByRole('spinbutton', {name: 'X (pt)', exact: true}).inputValue(), '222');
  assert.equal(await page.getByRole('spinbutton', {name: 'Width (pt)', exact: true}).inputValue(), '168');
  await drag([304, 177], [488, 177]);
  assert.equal(await page.getByRole('spinbutton', {name: 'X (pt)', exact: true}).inputValue(), '408');
  await button('Undo').click();

  await button('Masters').click();
  await button('+ New master').click();
  await showGridOptions();
  await columns.selectOption('4');
  assert.deepEqual(await positions(), [162, 174, 300, 312, 438, 450]);
  await button('Back to page').click();
  await page.getByRole('combobox', {name: 'Page master', exact: true}).selectOption({label: 'Master 1'});
  await columns.selectOption('master');
  assert.deepEqual(await positions(), [162, 174, 300, 312, 438, 450]);
  assert.equal(await guides.getAttribute('data-inherited'), 'true');
  await columns.selectOption('1');
  await guides.waitFor({state: 'detached'});
  await button('Undo').click();
  await guides.waitFor();
  assert.equal(await guides.getAttribute('data-inherited'), 'true');

  const saved = await download('Save project');
  const project = JSON.parse(saved.toString());
  assert.equal(project.pages[0].columnGrid, undefined);
  assert.deepEqual(project.masters[0].columnGrid, {count: 4, gutter: 12});
  await page.locator('#open-file').setInputFiles({name: 'grid.folio.json', mimeType: 'application/json', buffer: saved});
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.deepEqual(await positions(), [162, 174, 300, 312, 438, 450]);
  await set(page.getByRole('spinbutton', {name: 'Page width (pt)', exact: true}), 432);
  assert.deepEqual(await positions(), [120, 128, 212, 220, 304, 312]);
  await button('Undo').click();
  assert.deepEqual(await positions(), [162, 174, 300, 312, 438, 450]);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-column-grid.png')});
  const guided = await download('Export PDF');
  await button('Layout guides').click();
  await guides.waitFor({state: 'detached'});
  assert.deepEqual(await download('Export PDF'), guided);
  assert.deepEqual(faults, []);
  console.log('Column grids verified: editor units, gutter validation, drawing and moving snaps, master inheritance, overrides, portable projects, and identical PDFs.');
} finally {
  await browser.close();
}
