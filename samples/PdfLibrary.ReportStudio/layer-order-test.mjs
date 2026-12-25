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
  const paper = page.locator('#paper');
  const nav = page.locator('#nav-scroll');
  const rows = nav.locator('.layer');
  const row = name => rows.filter({has: button(name)});
  const id = layer => layer.getAttribute('data-layer-id');
  const order = () => rows.evaluateAll(layers => layers.map(layer => layer.dataset.layerId));

  async function set(name, value) {
    const input = field(name);
    await input.fill(value);
    await input.press('Tab');
  }

  async function drag(source, target, above) {
    const box = await target.boundingBox();
    await source.locator('.layer-kind').dragTo(target, {
      targetPosition: {x: 26, y: above ? 4 : box.height - 4}
    });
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

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('Layers').click();
  const tint = row('Tint'), photo = row('wind'), background = row('Paper');
  const original = await order();
  const tintId = await id(tint), photoId = await id(photo), paperId = await id(background);
  assert.ok(original.indexOf(tintId) < original.indexOf(photoId));
  const frontBefore = await paper.screenshot();
  await drag(tint, photo, false);
  const moved = await order();
  assert.equal(moved.indexOf(tintId), moved.indexOf(photoId) + 1);
  assert.equal(moved.at(-1), paperId);
  assert.equal(await rows.locator('.layer-dragging').count(), 0);
  assert.ok(!(await paper.screenshot()).equals(frontBefore));

  await button('Undo').click();
  assert.deepEqual(await order(), original);
  await button('Redo').click();
  assert.deepEqual(await order(), moved);
  await tint.getByRole('button', {name: 'Tint', exact: true}).press('Alt+ArrowUp');
  assert.deepEqual(await order(), original);
  assert.equal(await tint.locator('.layer-name').evaluate(element => element === document.activeElement), true);

  await button('Tint').click();
  const upperFade = row('Photo fade').first();
  const fadeId = await id(upperFade);
  await upperFade.getByRole('button', {name: 'Photo fade', exact: true}).click({modifiers: ['Shift']});
  await drag(tint, photo, true);
  const pair = await order();
  assert.equal(pair[pair.indexOf(photoId) - 1], tintId);
  assert.equal(pair[pair.indexOf(photoId) - 2], fadeId);
  assert.equal(await rows.locator('.layer-name[aria-pressed=true]').count(), 2);
  await button('Undo').click();
  assert.deepEqual(await order(), original);

  await button('Tint').click();
  await button('Bring to front').click();
  assert.equal((await order())[0], tintId);
  await button('Send to back').click();
  assert.deepEqual((await order()).slice(-2), [tintId, paperId]);
  await drag(tint, background, false);
  assert.deepEqual((await order()).slice(-2), [tintId, paperId]);
  await button('Undo').click();
  await button('Undo').click();
  assert.deepEqual(await order(), original);

  await button('Rectangle').click();
  const box = await paper.boundingBox();
  const point = (x, y) => [box.x + x * box.width / 612, box.y + y * box.height / 792];
  await page.mouse.move(...point(1, 1));
  await page.mouse.down();
  await page.mouse.move(...point(610, 350), {steps: 10});
  await page.mouse.up();
  await set('Layer name', 'Violet sky tint');
  await page.getByRole('combobox', {name: 'Fill type', exact: true}).selectOption('gradient');
  await set('Angle (°)', '90');
  await set('Start color', '#4e2e72');
  await set('End color', '#4e2e72');
  await set('End opacity (%)', '0');
  await set('Fill opacity (%)', '31');
  const sky = row('Violet sky tint');
  const skyId = await id(sky);
  await drag(sky, photo, true);
  const finish = await order();
  assert.equal(finish[finish.indexOf(photoId) - 1], skyId);
  assert.equal(finish[finish.indexOf(skyId) - 1], tintId);
  const project = await download('Save project', 'the-grid-at-dusk-layered-cover.folio.json');
  const raw = JSON.parse(await readFile(project, 'utf8'));
  assert.deepEqual(raw.pages[0].items.map(item => item.id), [...finish].reverse());
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Layers').click();
  assert.deepEqual(await order(), finish);
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-layered-cover.png')});
  await download('Export PDF', 'the-grid-at-dusk-layered-cover.pdf');

  await button('Masters').click();
  await button('+ New master').click();
  await button('Insert page field').click();
  await set('Layer name', 'Brand underlay');
  await page.getByRole('combobox', {name: 'Master placement', exact: true}).selectOption('under');
  await button('Insert page field').click();
  await set('Layer name', 'Folio overlay');
  await button('Insert page field').click();
  await set('Layer name', 'Header overlay');
  await button('Layers').click();
  const master = await order();
  await drag(row('Folio overlay'), row('Brand underlay'), false);
  assert.deepEqual(await order(), master);
  await drag(row('Folio overlay'), row('Header overlay'), true);
  assert.equal((await order())[0], await id(row('Folio overlay')));
  assert.equal((await order()).at(-1), await id(row('Brand underlay')));

  await page.setViewportSize({width: 1440, height: 680});
  await page.locator('#template').selectOption('how-a-leaf-learns-summer');
  await paper.getByText('How a leaf', {exact: true}).waitFor();
  await button('Layers').click();
  const top = rows.first();
  const initialTop = await id(top);
  const grab = await top.locator('.layer-kind').boundingBox();
  const panel = await nav.boundingBox();
  await page.mouse.move(grab.x + grab.width / 2, grab.y + grab.height / 2);
  await page.mouse.down();
  await page.mouse.move(panel.x + 32, panel.y + 110, {steps: 6});
  await page.mouse.move(panel.x + 32, panel.y + panel.height - 8, {steps: 6});
  await page.waitForFunction(() => document.querySelector('#nav-scroll').scrollTop > 70);
  await page.mouse.move(panel.x + 32, panel.y + panel.height / 2, {steps: 6});
  await page.mouse.up();
  assert.notEqual((await order())[0], initialTop);

  assert.deepEqual(errors, []);
  console.log('Layer drag, multi-selection, keyboard, protected paper, master bands, project reopening, and PDF export verified.');
} finally {
  await browser.close();
}
