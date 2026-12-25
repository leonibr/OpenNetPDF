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
  const field = name => page.locator('#properties').getByLabel(name, {exact: true});
  const choices = name => page.getByRole('combobox', {name, exact: true});
  const unit = page.getByLabel('Ruler unit', {exact: true});
  const vertical = paper.locator('.alignment-guide').filter({has: page.locator('.vertical')});
  const lines = paper.locator('.alignment-guide-line');

  async function point(x, y) {
    return paper.locator(':scope > svg').evaluate((node, [x,y]) => {
      const screen = new DOMPoint(x, y).matrixTransform(node.getScreenCTM());
      return [screen.x, screen.y];
    }, [x,y]);
  }

  async function drag(from, to) {
    await page.mouse.move(...from);
    await page.mouse.down();
    await page.mouse.move(...to, {steps: 12});
    await page.mouse.up();
  }

  async function fromRuler(side, x, y, shift = false) {
    const ruler = await page.locator('#ruler-' + side).boundingBox();
    if (shift) await page.keyboard.down('Shift');
    await drag([ruler.x + ruler.width / 2, ruler.y + ruler.height / 2], await point(x, y));
    if (shift) await page.keyboard.up('Shift');
  }

  async function set(name, value) {
    const control = field(name);
    await control.fill(value);
    await control.press('Tab');
  }

  async function download(action, file) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    await button(action).click();
    const path = join(output, file);
    await (await pending).saveAs(path);
    return path;
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('New').click();
  await page.getByLabel('Report title', {exact: true}).fill('Ruler guide proof');
  await button('Create report').click();

  const inspector = page.locator('folio-guide-inspector');
  const summary = inspector.getByText('Alignment guides', {exact: true});
  await summary.press('Enter');
  await button('Add vertical guide').press('Enter');
  const position = field('Guide position (in)');
  await position.and(page.locator(':focus')).waitFor();
  assert.equal(await position.inputValue(), '4.25');
  assert.equal(await lines.first().getAttribute('x1'), '306');
  await set('Guide position (in)', '100');
  await inspector.getByRole('alert').filter({hasText: 'Place the guide within the page'}).waitFor();
  assert.equal(await position.inputValue(), '4.25');
  assert.equal(await lines.first().getAttribute('x1'), '306');
  await page.mouse.click(...await point(390, 400));
  await button('Vertical · 4.25 in').press('Enter');
  await position.and(page.locator(':focus')).waitFor();
  await button('Remove guide').press('Enter');
  await summary.and(page.locator(':focus')).waitFor();
  assert.equal(await lines.count(), 0);


  await fromRuler('left', 205, 190);
  await vertical.waitFor({state: 'attached'});
  assert.equal(await button('Layout guides').getAttribute('aria-pressed'), 'true');
  await set('Guide position (in)', '3.125');
  assert.equal(await lines.first().getAttribute('x1'), '225');
  await unit.selectOption('cm');
  assert.equal(await field('Guide position (cm)').inputValue(), '7.9375');
  await unit.selectOption('in');

  await fromRuler('bottom', 340, 213, true);
  assert.deepEqual(await lines.evaluateAll(elements => elements.map(line => [line.getAttribute('x1'), line.getAttribute('y1')])),
    [['225', '0'], ['0', '216']]);
  await button('Undo').click();
  assert.equal(await lines.count(), 1);
  await button('Redo').click();
  assert.equal(await lines.count(), 2);

  await drag(await point(225, 245), await point(242, 245));
  const moved = Number(await lines.first().getAttribute('x1'));
  assert.ok(Math.abs(moved - 242) < 1);
  await drag(await point(moved, 245), await point(-10, 245));
  assert.equal(await lines.count(), 1);
  await button('Undo').click();
  assert.equal(await lines.count(), 2);
  await page.mouse.click(...await point(moved, 245));
  await set('Guide position (in)', '3.125');

  await button('Rectangle').click();
  await drag(await point(72, 120), await point(172, 180));
  await drag(await point(100, 145), await point(251, 145));
  assert.equal(await field('X (pt)').inputValue(), '225');
  await button('Layout guides').click();
  assert.equal(await lines.count(), 0);
  await drag(await point(250, 145), await point(311, 145));
  assert.ok(Number(await field('X (pt)').inputValue()) > 280);
  await button('Undo').click();
  assert.equal(await field('X (pt)').inputValue(), '225');
  await button('Layout guides').click();

  await button('+ Add page').click();
  await button('Masters').click();
  await button('+ New master').click();
  await set('Master name', 'Shared guides');
  await fromRuler('top', 320, 141, true);
  await set('Guide position (in)', '2');
  assert.equal(await lines.first().getAttribute('y1'), '144');
  await button('Back to page').click();
  await choices('Page master').selectOption({label: 'Shared guides'});
  await button('Apply master to all pages').click();
  assert.equal(await paper.locator('.alignment-guide.inherited .alignment-guide-line').getAttribute('y1'), '144');
  await button('1 · Page 1').click();
  assert.equal(await lines.count(), 3);
  assert.equal(await paper.locator('.alignment-guide.inherited .alignment-guide-hit').count(), 0);

  const saved = await download('Save project', 'studio-alignment-guides.folio.json');
  const project = JSON.parse(await readFile(saved, 'utf8'));
  assert.deepEqual(project.pages[0].guides.map(guide => [guide.axis, guide.position]), [['x', 225], ['y', 216]]);
  assert.equal(project.masters[0].guides[0].position, 144);

  await page.locator('#open-file').setInputFiles(saved);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await lines.count(), 3);
  await paper.screenshot({path: join(output, 'studio-alignment-guides.png')});
  const exported = await download('Export PDF', 'studio-alignment-guides.pdf');
  const flattened = structuredClone(project);
  for (const owner of [...flattened.pages, ...flattened.masters]) delete owner.guides;
  const response = await page.request.post(url + '/api/export', {data: flattened});
  assert.equal(response.status(), 200);
  assert.ok((await readFile(exported)).equals(await response.body()));

  project.pages[1].width = 500;
  project.pages[1].height = 700;
  await page.locator('#open-file').setInputFiles({
    name: 'mixed-size-guides.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(project))
  });
  await button('2 · Untitled page').click();
  const inherited = Number(await paper.locator('.alignment-guide.inherited .alignment-guide-line').getAttribute('y1'));
  const scale = 500 / 612;
  assert.ok(Math.abs(inherited - ((700 - 792 * scale) / 2 + 144 * scale)) < .001);

  await page.locator('#template').selectOption('the-grid-at-dusk');
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await fromRuler('left', 36, 260, true);
  await fromRuler('right', 576, 260, true);
  await fromRuler('top', 340, 48);
  await set('Guide position (in)', '0.666666667');
  await fromRuler('bottom', 340, 742);
  await set('Guide position (in)', '10.305555556');
  assert.equal(await lines.count(), 4);
  await page.mouse.click(...await point(594, 400));
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-ruler-guides.png')});
  await download('Save project', 'the-grid-at-dusk-ruler-guides.folio.json');
  const cover = await download('Export PDF', 'the-grid-at-dusk-ruler-guides.pdf');
  const stock = await page.request.get(url + '/api/templates/the-grid-at-dusk');
  const native = await page.request.post(url + '/api/export', {data: await stock.json()});
  assert.equal(native.status(), 200);
  assert.ok((await readFile(cover)).equals(await native.body()));

  assert.deepEqual(errors, []);
  console.log('Ruler and inspector guides verified with keyboard editing, unit entry, tick snapping, object snapping, drag removal, master inheritance, project reopen, and byte-identical PDF export.');
} finally {
  await browser.close();
}
