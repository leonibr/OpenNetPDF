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
  const button = name => page.getByRole('button', {name, exact: true});
  const select = name => page.getByRole('combobox', {name, exact: true});
  const glyph = name => paper.locator('text').filter({hasText: new RegExp('^' + name + '$')});
  const position = node => {
    const {e, f} = node.transform.baseVal.getItem(0).matrix;
    return {x: e, y: f};
  };

  async function number(name, value) {
    const input = page.getByRole('spinbutton', {name, exact: true});
    await input.fill(value);
    await input.press('Tab');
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

  const point = (x, y) => paper.locator('svg').first().evaluate((svg, {x, y}) => {
    const screen = new DOMPoint(x, y).matrixTransform(svg.getScreenCTM());
    return {x: screen.x, y: screen.y};
  }, {x, y});
  async function draw(tool, x1, y1, x2, y2) {
    await button(tool).click();
    const start = await point(x1, y1);
    const end = await point(x2, y2);
    await page.mouse.move(start.x, start.y);
    await page.mouse.down();
    await page.mouse.move(end.x, end.y, {steps: 6});
    await page.mouse.up();
  }

  await page.goto(url);
  await glyph('The Grid').waitFor();
  const template = await (await page.request.get(url + '/api/templates/the-grid-at-dusk')).json();
  const dispatch = template.pages[1].items.find(item => item.textBlock?.binding === 'dispatch-ramp');
  const runs = paper.locator('[data-item="' + dispatch.id + '"] text');
  const positions = async () => (await runs.evaluateAll(nodes => nodes.map(node => {
    const {e, f} = node.transform.baseVal.getItem(0).matrix;
    return {x: e, y: f};
  })));
  const slug = 'the-grid-at-dusk-balanced-columns';

  await button('2 · Page 2').click();
  await button('Layers').click();
  await button(dispatch.name).click();
  await number('Frame height (pt)', '110');
  await number('Size (pt)', '10.75');
  await select('Columns').selectOption('2');
  await number('Column gutter (pt)', '24');
  assert.equal(await paper.locator('.column-guide').count(), 2);
  assert.equal(new Set((await positions()).map(({x}) => x)).size, 1);
  await select('Column fill').selectOption('balance');

  const balanced = await positions();
  const left = balanced.filter(({x}) => x === 36);
  const right = balanced.filter(({x}) => x === 313);
  assert.ok(left.length > 0 && right.length > 0);
  assert.equal(left[0].y, right[0].y);
  assert.ok(Math.abs(left.length - right.length) <= 1);
  assert.equal((await runs.allTextContents()).join(' '), dispatch.textBlock.text);
  await button('Undo').click();
  assert.equal(new Set((await positions()).map(({x}) => x)).size, 1);
  await button('Redo').click();
  assert.deepEqual(await positions(), balanced);

  const edge = await paper.locator('.column-grip').last().boundingBox();
  const start = {x: edge.x + edge.width / 2, y: edge.y + edge.height / 2};
  await page.mouse.move(start.x, start.y);
  await page.mouse.down();
  await page.mouse.move(start.x + 11, start.y, {steps: 6});
  await page.waitForFunction(({id, before}) => [...document.querySelectorAll('#paper [data-item="' + id + '"] text')]
    .some(node => node.transform.baseVal.getItem(0).matrix.e > before), {id: dispatch.id, before: 313});
  await page.mouse.up();
  assert.ok(Number(await page.getByRole('spinbutton', {name: 'Column gutter (pt)'}).inputValue()) > 24);
  await button('Undo').click();
  assert.deepEqual(await positions(), balanced);

  const project = await download('Save project', slug + '.folio.json');
  const saved = JSON.parse(await readFile(project, 'utf8'));
  const savedDispatch = saved.pages[1].items.find(item => item.id === dispatch.id);
  assert.deepEqual(savedDispatch.textBlock.columns, {count: 2, gutter: 24, balance: true});
  assert.equal(savedDispatch.textBlock.binding, 'dispatch-ramp');
  assert.equal(savedDispatch.textBlock.overflow, 0);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Pages').click();
  await button('2 · Page 2').click();
  assert.deepEqual(await positions(), balanced);
  assert.equal(await paper.locator('.column-guide').count(), 0);
  await paper.screenshot({path: join(output, slug + '.png')});
  await download('Export PDF', slug + '.pdf');

  await button('Layers').click();
  await button(dispatch.name).click();
  await button('Edit dispatch data').click();
  await number('18:00 Calm output', '108');
  assert.match((await runs.allTextContents()).join(' '), /112 MW at 15:00 to 108 MW at 18:00/);
  assert.equal(new Set((await positions()).map(({x}) => x)).size, 2);
  await button('Undo').click();
  assert.deepEqual(await positions(), balanced);

  await button('New').click();
  await page.getByLabel('Report title').fill('Column flow proof');
  await button('Create report').click();
  await draw('Text', 40, 85, 420, 164);
  await glyph('New text').dblclick();
  const dialog = page.getByRole('dialog', {name: 'Edit text on page'});
  const source = dialog.getByRole('textbox', {name: 'Page text'});
  await source.fill('First line\nSecond line\nThird line\nFourth line\nFifth line\nSixth line');
  await source.evaluate(node => {
    const from = node.value.indexOf('Third line');
    node.setSelectionRange(from, from + 'Third line'.length);
  });
  await dialog.getByRole('button', {name: 'Bold'}).click();
  await dialog.getByRole('button', {name: 'Apply'}).click();
  await select('Columns').selectOption('2');
  await glyph('Fourth line').waitFor();
  assert.equal((await glyph('First line').evaluate(position)).y, (await glyph('Third line').evaluate(position)).y);
  const rightColumn = (await glyph('Third line').evaluate(position)).x;
  assert.ok(rightColumn > 220);
  assert.equal(await glyph('Third line').getAttribute('font-family'), 'ReportBold');
  assert.equal(await glyph('Fifth line').count(), 0);
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Overset text'}).waitFor();
  await page.keyboard.press('Escape');
  await button('Continue on next page').click();
  await glyph('Fifth line').waitFor();
  assert.equal(await glyph('Fourth line').count(), 0);

  await button('Pages').click();
  await button('1 · Page 1').click();
  await draw('Rectangle', 38, 83, 218, 165);
  await select('Wrap mode').selectOption('bounds');
  await number('Wrap gap (pt)', '0');
  assert.equal((await glyph('First line').evaluate(position)).x, rightColumn);
  assert.equal(await glyph('Third line').count(), 0);
  await button('2 · Continued').click();
  await glyph('Third line').waitFor();
  assert.equal(await glyph('Third line').getAttribute('font-family'), 'ReportBold');
  await glyph('Sixth line').waitFor();
  await download('Export PDF', 'studio-linked-text-columns.pdf');
  assert.deepEqual(errors, []);
  console.log('Text columns verified on the Grid report and a linked story with balance, styling, text wrap, overset, persistence and PDF export.');
} finally {
  await browser.close();
}
