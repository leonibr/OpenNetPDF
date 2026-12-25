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
  const text = value => paper.getByText(value, {exact: true});
  const layer = name => nav.getByRole('button', {name, exact: true});
  const input = page.getByRole('textbox', {name: 'Text on canvas'});
  async function set(name, value) {
    const control = field(name);
    await control.fill(value);
    await control.press('Tab');
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    pending.catch(() => {});
    const response = name === 'Export PDF' ? page.waitForResponse(candidate =>
      candidate.url().endsWith('/api/export') && candidate.request().method() === 'POST') : null;
    await button(name).click();
    if (response) {
      const reply = await response;
      if (!reply.ok()) assert.fail(await reply.text());
    }
    const path = join(output, filename);
    await (await pending).saveAs(path);
    return path;
  }
  async function glyphPoint(locator) {
    return locator.evaluate(node => {
      const box = node.getExtentOfChar(0);
      const point = new DOMPoint(box.x + box.width / 3, box.y + box.height * .69);
      const screen = point.matrixTransform(node.getScreenCTM());
      return [screen.x, screen.y];
    });
  }
  async function origin(locator) {
    return locator.evaluate(node => {
      const {e, f} = node.getScreenCTM();
      return [e, f];
    });
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  await button('Layers').click();
  await layer('The Grid').click();
  await layer('at Dusk').click({modifiers: ['Shift']});
  await button('Group').click();
  await set('Layer name', 'Cover headline');
  assert.equal(await paper.locator('[data-item]').filter({hasText: 'at Dusk'}).count(), 1);
  const subtitle = await origin(text('at Dusk'));
  await page.mouse.dblclick(...await glyphPoint(text('The Grid')));
  await button('Exit group').waitFor();
  assert.equal(await nav.locator('.layer-name').count(), 2);
  await text('Lumen Coast Energy').waitFor();
  assert.ok((await page.locator('#page-label').textContent()).endsWith('Cover headline'));

  await layer('The Grid').click();
  await button('Edit on page').click();
  await input.fill('Our Grid');
  await input.press('Enter');
  await layer('Our Grid').waitFor();
  assert.deepEqual(await origin(text('at Dusk')), subtitle);

  const box = await paper.boundingBox();
  const point = (x, y) => [box.x + x * box.width / 612, box.y + y * box.height / 792];
  await button('Rectangle').click();
  await page.mouse.move(...point(32, 292));
  await page.mouse.down();
  await page.mouse.move(...point(134, 300), {steps: 7});
  await page.mouse.up();
  await set('Layer name', 'Headline accent');
  await set('Path fill', '#ff7a45');
  await button('Send to back').click();
  assert.equal(await nav.locator('.layer-name').last().textContent(), 'Headline accent');
  await button('Undo').click();
  assert.equal(await nav.locator('.layer-name').first().textContent(), 'Headline accent');
  await button('Redo').click();
  assert.equal(await nav.locator('.layer-name').last().textContent(), 'Headline accent');
  await button('Exit group').click();
  const project = await download('Save project', 'the-grid-at-dusk-grouped-headline.folio.json');
  const raw = JSON.parse(await readFile(project, 'utf8'));
  const group = raw.pages[0].items.find(item => item.name === 'Cover headline');
  assert.deepEqual(group.children.map(child => child.name), ['Headline accent', 'Our Grid', 'at Dusk']);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-grouped-headline.png')});
  await download('Export PDF', 'the-grid-at-dusk-grouped-headline.pdf');

  await button('Layers').click();
  await layer('Cover headline').click();
  await set('Rotation (°)', '12');
  await set('Scale X (%)', '82');
  await layer('Lumen Coast Energy').click({modifiers: ['Shift']});
  await button('Group').click();
  await set('Layer name', 'Nested cover');
  await button('Edit group').click();
  await layer('Cover headline').click();
  await button('Edit group').click();
  assert.equal(await nav.locator('.layer-name').count(), 3);
  await button('Snap').click();

  const before = await origin(text('Our Grid'));
  const grab = await glyphPoint(text('Our Grid'));
  await page.mouse.move(...grab);
  await page.mouse.down();
  await page.mouse.move(grab[0] + 30, grab[1] + 16, {steps: 8});
  await page.mouse.up();
  const after = await origin(text('Our Grid'));
  assert.ok(Math.abs(after[0] - before[0] - 30) < .1);
  assert.ok(Math.abs(after[1] - before[1] - 16) < .1);
  await layer('Our Grid').press('Escape');
  assert.ok((await page.locator('#page-label').textContent()).endsWith('Nested cover'));
  assert.equal(await nav.locator('.layer-name').count(), 2);
  await button('Exit group').click();
  assert.ok((await page.locator('#page-label').textContent()).endsWith('Cover  /  1'));
  await layer('wind').click();
  await layer('Tint').click({modifiers: ['Shift']});
  await button('Group').click();
  await button('Edit group').click();
  await layer('wind').click();
  await button('Replace photo').click();
  await button('Solar farm').click();
  await paper.locator('image[href="/photos/solar"]').waitFor();
  await button('Crop photo').click();
  await page.getByRole('combobox', {name: 'Mask', exact: true}).selectOption('ellipse');
  const photoGroup = await download('Save project', 'studio-group-photo-edit.folio.json');
  const cropped = JSON.parse(await readFile(photoGroup, 'utf8')).pages[0].items
    .flatMap(item => item.children ?? []).find(item => item.commands.some(command => command.op === 'image' && command.text === 'solar'));
  assert.equal(cropped.crop.mask, 'ellipse');
  assert.equal(cropped.name, 'Solar farm');
  await download('Export PDF', 'studio-group-photo-edit.pdf');

  assert.deepEqual(errors, []);
  console.log('In-place group editing verified with scoped layers, grouped photo replacement and crop, native export, undo, and transformed nested groups.');
} finally {
  await browser.close();
}
