import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(20000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper'), facing = page.locator('#facing-paper');
  const viewport = page.getByRole('region', {name: 'Report canvas'});
  const fit = page.locator('#zoom-label'), fitSelection = button('Fit selection');
  const scroll = () => viewport.evaluate(element => [element.scrollLeft, element.scrollTop]);
  const pageMeta = page.locator('#page-meta');
  const artwork = root => root.locator('[data-item]').count();

  async function wheel(x, y, delta) {
    const previous = await fit.textContent();
    await page.mouse.move(x, y);
    await page.keyboard.down('Control');
    await page.mouse.wheel(0, delta);
    await page.keyboard.up('Control');
    await page.waitForFunction(value => document.querySelector('#zoom-label').textContent !== value, previous);
  }

  function point(box, x, y) {
    return {x: box.x + x * box.width, y: box.y + y * box.height};
  }

  async function zoomAt(root, x, y) {
    const before = await root.boundingBox();
    const cursor = point(before, x, y);
    await wheel(cursor.x, cursor.y, -125);
    const after = await root.boundingBox();
    assert.ok(after.width > before.width * 1.2);
    const anchored = point(after, x, y);
    assert.ok(Math.abs(anchored.x - cursor.x) < 2, 'Horizontal zoom anchor');
    assert.ok(Math.abs(anchored.y - cursor.y) < 2, 'Vertical zoom anchor');
  }

  async function drag(from, dx, dy, mouseButton = 'left', release = true) {
    await page.mouse.move(from.x, from.y);
    await page.mouse.down({button: mouseButton});
    await page.mouse.move(from.x + dx, from.y + dy, {steps: 6});
    if (release) await page.mouse.up({button: mouseButton});
  }

  async function downloadPdf() {
    const pending = page.waitForEvent('download');
    await button('Export PDF').click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await canvas.getByText('The Grid', {exact: true}).waitFor();
  const originalGrid = await downloadPdf();
  const fitWidth = (await canvas.boundingBox()).width;
  assert.ok(await fitSelection.isDisabled());
  for (let i = 0; i < 3; i++) await button('Zoom in').click();
  await zoomAt(canvas, .48, .47);

  await button('Layers').click();
  await button('Rectangle').click();
  const count = await artwork(canvas);
  await viewport.focus();
  await page.keyboard.down('Space');
  const center = point(await viewport.boundingBox(), .64, .6);
  const initial = await scroll();
  await drag(center, -61, -73);
  await page.keyboard.up('Space');
  assert.deepEqual(await scroll(), [initial[0] + 61, initial[1] + 73]);
  assert.equal(await artwork(canvas), count);
  assert.ok(await button('Undo').isDisabled());
  assert.match(await button('Rectangle').getAttribute('class'), /active/);
  assert.match(await viewport.getAttribute('class'), /^(?!.*hand-)/);
  await button('Select').click();

  const pan = button('Pan canvas');
  await pan.click();
  assert.equal(await pan.getAttribute('aria-pressed'), 'true');
  const beforeCancel = await scroll();
  await drag(center, 56, 61, 'left', false);
  assert.notDeepEqual(await scroll(), beforeCancel);
  await page.keyboard.press('Escape');
  await page.mouse.up();
  assert.deepEqual(await scroll(), beforeCancel);
  await page.keyboard.press('Escape');
  assert.equal(await pan.getAttribute('aria-pressed'), 'false');
  await drag(center, 45, 51, 'middle');
  assert.deepEqual(await scroll(), [beforeCancel[0] - 45, beforeCancel[1] - 51]);
  assert.ok(await button('Undo').isDisabled());

  await viewport.focus();
  await page.keyboard.press('0');
  assert.deepEqual(await scroll(), [0, 0]);
  assert.equal((await canvas.boundingBox()).width, fitWidth);
  await button('Pages').click();
  await button('Facing pages').click();
  await button('2 · Page 2').click();
  await facing.waitFor();
  for (let i = 0; i < 3; i++) await button('Zoom in').click();
  await viewport.evaluate(element => element.scrollLeft = element.scrollWidth - element.clientWidth);
  const side = await facing.boundingBox();
  const view = await viewport.boundingBox();
  const x = (view.x + view.width * .62 - side.x) / side.width;
  const y = (view.y + view.height * .52 - side.y) / side.height;
  await zoomAt(facing, x, y);
  const leftScale = await canvas.locator('svg').evaluate(element => element.getScreenCTM().a);
  const rightScale = await facing.locator('svg').evaluate(element => element.getScreenCTM().a);
  assert.ok(Math.abs(leftScale - rightScale) < .001);
  await viewport.focus();
  await page.keyboard.down('Space');
  await drag(point(await viewport.boundingBox(), .68, .54), 24, 35);
  await page.keyboard.up('Space');
  assert.match(await pageMeta.textContent(), /2 of 3/);
  assert.ok(await button('Undo').isDisabled());
  assert.deepEqual(await downloadPdf(), originalGrid);

  await page.getByRole('combobox', {name: 'Report template'}).selectOption('how-a-leaf-learns-summer');
  await canvas.getByText('learns', {exact: true}).waitFor();
  const originalLeaf = await downloadPdf();
  await button('Facing pages').click();
  await button('3 · Page 3').click();
  await button('Layers').click();
  await button('Canopy temperature').click();
  const bounds = canvas.locator('polygon.selection-rect');
  const small = await bounds.boundingBox();
  await fitSelection.click();
  const fitted = await bounds.boundingBox();
  const available = await viewport.boundingBox();
  assert.ok(fitted.width > small.width * 1.3);
  assert.ok(fitted.x >= available.x + 12 && fitted.x + fitted.width < available.x + available.width - 12);
  assert.ok(fitted.y >= available.y + 12 && fitted.y + fitted.height < available.y + available.height - 12);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'how-a-leaf-learns-summer-fit-selection.png')});
  await button('greenhouse').click({modifiers: ['Shift']});
  await viewport.focus();
  await page.keyboard.press('Shift+Digit2');
  const multi = await canvas.locator('rect.selection-rect').all();
  assert.equal(multi.length, 2);
  for (const selection of multi) {
    const frame = await selection.boundingBox();
    assert.ok(frame.x >= available.x && frame.x + frame.width <= available.x + available.width);
    assert.ok(frame.y >= available.y && frame.y + frame.height <= available.y + available.height);
  }
  assert.ok(await button('Undo').isDisabled());
  assert.deepEqual(await downloadPdf(), originalLeaf);
  assert.deepEqual(errors, []);
  console.log('Canvas navigation verified on both reports: anchored wheel zoom, synchronized spreads, Space and middle-button panning, cancellation, fit page, fit artwork, and unchanged native PDFs.');
} finally {
  await browser.close();
}
