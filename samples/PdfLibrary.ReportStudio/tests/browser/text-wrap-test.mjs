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
  const button = name => page.getByRole('button', {name, exact: true});
  const select = name => page.getByRole('combobox', {name, exact: true});
  const paper = page.locator('#paper');
  const basename = 'how-a-leaf-learns-summer-wrapped-photo';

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

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  const original = await (await page.request.get(url + '/api/templates/how-a-leaf-learns-summer')).json();
  const leaf = original.pages[2].items;
  const photo = leaf.find(item => item.name === 'greenhouse');
  const lead = leaf.find(item => item.textBlock?.binding === 'leaf-heat');
  const photoNode = paper.locator('[data-item="' + photo.id + '"]');
  const leadNode = paper.locator('[data-item="' + lead.id + '"]');
  const leadLines = () => leadNode.locator('text').evaluateAll(nodes => {
    const lines = new Map();
    for (const node of nodes) {
      const baseline = node.transform.baseVal.getItem(0).matrix.f;
      lines.set(baseline, (lines.get(baseline) || '') + node.textContent);
    }
    return [...lines.values()];
  });
  await page.locator('#template').selectOption('how-a-leaf-learns-summer');
  await paper.getByText('How a leaf', {exact: true}).waitFor();
  await button('3 · Page 3').click();
  await button('Layers').click();
  await button(lead.name).click();
  await number('Wrap width (pt)', '540');
  await number('Y (pt)', '268');
  const natural = await leadLines();

  await button(photo.name).click();
  await button('Crop photo').click();
  await select('Mask').selectOption('ellipse');
  await select('Wrap mode').selectOption('bounds');
  const bounds = await leadLines();
  assert.ok(bounds[0].length < natural[0].length);
  await select('Wrap mode').selectOption('contour');
  const contour = await leadLines();
  assert.ok(contour[0].length > bounds[0].length);
  assert.ok(contour[0].length < natural[0].length);
  assert.equal(contour.join(' '), natural.join(' '));

  // The glyph runs update while the mouse is still down.
  const start = await photoNode.evaluate(node => {
    const point = new DOMPoint(480, 160).matrixTransform(node.getScreenCTM());
    const end = new DOMPoint(480, 410).matrixTransform(node.getScreenCTM());
    return {x: point.x, y: point.y, end: end.y};
  });
  await page.mouse.move(start.x, start.y);
  await page.mouse.down();
  await page.mouse.move(start.x, start.end, {steps: 8});
  await page.waitForFunction(({id, firstLine}) => {
    const nodes = [...document.querySelectorAll('#paper [data-item="' + id + '"] text')];
    return nodes.filter(node => node.transform.baseVal.getItem(0).matrix.f === nodes[0].transform.baseVal.getItem(0).matrix.f)
      .map(node => node.textContent).join('') === firstLine;
  }, {id: lead.id, firstLine: natural[0]});
  await page.mouse.up();
  assert.deepEqual(await leadLines(), natural);
  await button('Undo').click();
  assert.deepEqual(await leadLines(), contour);

  await button(photo.name).click();
  await number('Wrap gap (pt)', '24');
  assert.notDeepEqual(await leadLines(), contour);
  await button('Undo').click();
  assert.deepEqual(await leadLines(), contour);
  await button(photo.name).click();
  await select('Wrap mode').selectOption('none');
  assert.deepEqual(await leadLines(), natural);
  await button('Undo').click();
  assert.deepEqual(await leadLines(), contour);

  await button('FICTIONAL TRIAL').click();
  await number('Y (pt)', '212');
  const project = await download('Save project', basename + '.folio.json');
  const saved = JSON.parse(await readFile(project, 'utf8'));
  assert.deepEqual(saved.pages[2].items.find(item => item.id === photo.id).textWrap, {mode: 'contour', gap: 12});
  assert.deepEqual(saved.pages[2].items.find(item => item.textBlock?.binding === 'leaf-title').commands,
    leaf.find(item => item.textBlock?.binding === 'leaf-title').commands);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Pages').click();
  await button('3 · Page 3').click();
  assert.deepEqual(await leadLines(), contour);
  await paper.screenshot({path: join(output, basename + '.png')});
  await download('Export PDF', basename + '.pdf');
  await page.getByRole('button', {name: 'Add page'}).click();
  const point = (x, y) => paper.locator('svg').first().evaluate((svg, {x, y}) => {
    const p = new DOMPoint(x, y).matrixTransform(svg.getScreenCTM());
    return {x: p.x, y: p.y};
  }, {x, y});
  async function draw(tool, x1, y1, x2, y2) {
    await button(tool).click();
    const start = await point(x1, y1);
    const end = await point(x2, y2);
    await page.mouse.move(start.x, start.y);
    await page.mouse.down();
    await page.mouse.move(end.x, end.y, {steps: 5});
    await page.mouse.up();
  }

  await draw('Text', 40, 85, 420, 164);
  const opening = paper.getByText('New text', {exact: true});
  await opening.dblclick();
  const dialog = page.getByRole('dialog', {name: 'Edit text on page'});
  await dialog.getByRole('textbox', {name: 'Page text'}).fill('Test one\nTest two\nTest three\nTest four');
  await dialog.getByRole('button', {name: 'Apply', exact: true}).click();
  const storyLine = label => paper.getByText(label, {exact: true});
  await storyLine('Test two').waitFor();
  assert.equal(await storyLine('Test three').count(), 0);
  await button('Continue on next page').click();
  await storyLine('Test three').waitFor();
  assert.equal(await storyLine('Test two').count(), 0);
  await button('4 · Untitled page').click();
  await draw('Rectangle', 38, 83, 422, 117);
  await select('Wrap mode').selectOption('bounds');
  assert.equal(await storyLine('Test two').count(), 0);
  await button('5 · Continued').click();
  await storyLine('Test two').waitFor();
  await storyLine('Test four').waitFor();
  await button('4 · Untitled page').click();
  await button('Layers').click();
  await page.locator('.layer-name').filter({hasText: /^Rectangle$/}).click();
  await button('Open path').click();
  assert.equal(await select('Wrap mode').count(), 0);
  await storyLine('Test two').waitFor();
  await button('Undo').click();
  await button('Pages').click();
  await button('5 · Continued').click();
  await storyLine('Test two').waitFor();
  await button('Undo').click();
  await button('5 · Continued').click();
  await storyLine('Test three').waitFor();
  assert.equal(await storyLine('Test two').count(), 0);

  await button('+ Add page').click();
  await draw('Rectangle', 32, 172, 428, 245);
  await select('Wrap mode').selectOption('bounds');
  await number('Wrap gap (pt)', '0');
  await draw('Text', 40, 85, 420, 164);
  await opening.dblclick();
  await dialog.getByRole('textbox', {name: 'Page text'}).fill(
    'First line\nSecond line\nThird line\nFourth line');
  await dialog.getByRole('button', {name: 'Apply', exact: true}).click();
  await page.locator('folio-text-fit').getByText('Omitted text', {exact: true}).click();
  await button('Grow frame to fit').click();
  const lastLine = storyLine('Fourth line');
  await lastLine.waitFor();
  const bottomBaseline = await lastLine.evaluate(node => node.transform.baseVal.getItem(0).matrix.f);
  assert.ok(bottomBaseline > 245, 'The grown text frame must wrap around objects it newly intersects.');
  assert.equal(await page.locator('folio-text-fit .omitted-text').count(), 0);
  await button('Undo').click();
  assert.equal(await lastLine.count(), 0);

  assert.deepEqual(errors, []);
  console.log('Photo wrap verified with frame and contour modes, live dragging, gap, undo, persistence, PDF export and redistribution across linked frames.');
} finally {
  await browser.close();
}
