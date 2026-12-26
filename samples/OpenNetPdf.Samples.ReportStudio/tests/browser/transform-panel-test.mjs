import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {newItem} from '../../wwwroot/scene.js';
import {rectangleVector, vectorCommands} from '../../wwwroot/vectors.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const rect = (name, x, y, width, height, color) => {
  const vector = rectangleVector({x: 0, y: 0, width, height}, color);
  return {...newItem('shape', name, vectorCommands(vector, 792)), x, y, vector};
};
const card = rect('Scale sample', 90, 155, 120, 64, '#29677a');
const affine = {...rect('Sheared sample', 300, 410, 90, 50, '#914c2d'), basis: [1, .3, -.55, 1, 0, 0]};
const project = {
  title: 'Geometry proof', images: {}, tables: {}, pages: [{
    id: crypto.randomUUID(), name: 'Layout', width: 612, height: 792,
    items: [rect('Layout panel', 54, 106, 504, 530, '#eef4f3'),
      rect('Accent rule', 54, 95, 504, 3, '#68a99d'), card, affine]
  }]
};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const region = page.getByRole('region', {name: 'Transform', exact: true});
  const units = region.getByRole('combobox', {name: 'Transform units'});
  const input = name => region.getByRole('spinbutton', {name, exact: true});
  const mark = page.locator('[data-pivot="' + card.id + '"]');
  const handle = page.locator('[data-rotate="' + card.id + '"]');

  async function set(name, value) {
    const field = input(name);
    await field.fill(String(value));
    await field.press('Tab');
  }
  async function waitForRotation(expected, tolerance = .001) {
    const field = await input('Rotation (°)').elementHandle();
    await page.waitForFunction(([control, value, delta]) => Math.abs(control.valueAsNumber - value) < delta,
      [field, expected, tolerance]);
  }
  async function coordinates(unit) {
    return Promise.all(['X', 'Y'].map(async axis => Number(await input(axis + ' (' + unit + ')').inputValue())));
  }
  async function rotateOnCanvas(pivot, grip) {
    const marker = await pivot.boundingBox(), handle = await grip.boundingBox();
    const center = {x: marker.x + marker.width / 2, y: marker.y + marker.height / 2};
    const start = {x: handle.x + handle.width / 2, y: handle.y + handle.height / 2};
    const angle = Math.PI / 6, dx = start.x - center.x, dy = start.y - center.y;
    await page.mouse.move(start.x, start.y);
    await page.mouse.down();
    await page.mouse.move(center.x + Math.cos(angle) * dx - Math.sin(angle) * dy,
      center.y + Math.sin(angle) * dx + Math.cos(angle) * dy, {steps: 8});
    await page.mouse.up();
  }
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'geometry.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(project))});
  await button('Layers').click();
  await button('Scale sample').click();

  assert.deepEqual(await coordinates('pt'), [90, 155]);
  await button('Bottom right').click();
  await button('Bottom right').and(page.locator('[aria-pressed=true]')).waitFor();
  assert.deepEqual(await coordinates('pt'), [210, 219]);
  await mark.waitFor();
  await set('Scale X (%)', 150);
  assert.deepEqual(await coordinates('pt'), [210, 219]);
  await set('Rotation (°)', 90);
  assert.deepEqual(await coordinates('pt'), [210, 219]);
  assert.equal(await input('Scale Y (%)').inputValue(), '100');

  await region.getByRole('checkbox', {name: 'Keep proportions'}).check();
  await set('Scale X (%)', 225);
  assert.equal(await input('Scale Y (%)').inputValue(), '150');
  assert.deepEqual(await coordinates('pt'), [210, 219]);

  await units.selectOption('in');
  await set('X (in)', 3);
  await set('Y (in)', 4);
  assert.deepEqual(await coordinates('in'), [3, 4]);
  await units.selectOption('mm');
  assert.deepEqual(await coordinates('mm'), [76.2, 101.6]);
  const before = await mark.boundingBox();
  await rotateOnCanvas(mark, handle);
  await waitForRotation(120, 1);
  assert.deepEqual(await coordinates('mm'), [76.2, 101.6]);
  const after = await mark.boundingBox();
  assert.ok(Math.abs(after.x - before.x) < .1 && Math.abs(after.y - before.y) < .1);

  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-transform-pivot.png')});
  await button('Undo').click();
  await waitForRotation(90);
  assert.deepEqual(await coordinates('mm'), [76.2, 101.6]);
  await button('Redo').click();
  await waitForRotation(120, 1);
  await button('Automatic pivot').click();
  await mark.waitFor({state: 'detached'});
  const saved = await download('Save project');
  await page.locator('#open-file').setInputFiles({name: 'result.folio.json', mimeType: 'application/json', buffer: saved});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  const portable = JSON.parse(saved.toString()).pages[0].items.find(item => item.id === card.id);
  assert.equal(portable.scaleX, 2.25);
  assert.equal(portable.scaleY, 1.5);
  assert.match((await download('Export PDF')).toString('ascii', 0, 8), /^%PDF-/);
  await button('Scale sample').click();
  await units.selectOption('in');
  assert.equal(await input('Width (in)').inputValue(), '3.75');
  assert.equal(await input('Height (in)').inputValue(), '1.3333');
  await button('Bottom right').click();
  const fixed = await coordinates('in');
  await set('Width (in)', 4.5);
  assert.equal(await input('Width (in)').inputValue(), '4.5');
  assert.equal(await input('Height (in)').inputValue(), '1.6');
  assert.deepEqual(await coordinates('in'), fixed);
  await button('Undo').click();
  assert.equal(await input('Width (in)').inputValue(), '3.75');
  assert.equal(await input('Height (in)').inputValue(), '1.3333');
  await set('Rotation (°)', 360);
  await set('Rotation (°)', 400);
  assert.equal(await input('Rotation (°)').inputValue(), '360');
  await button('Sheared sample').click();
  await units.selectOption('pt');
  await region.getByRole('checkbox', {name: 'Keep proportions'}).uncheck();
  const affinePivot = page.locator('[data-pivot="' + affine.id + '"]');
  const affineGrip = page.locator('[data-resize="' + affine.id + '"][data-grip="se"]');
  const screenPoint = locator => locator.evaluate(element => {
    const {e, f} = element.getScreenCTM();
    return [e, f];
  });
  const fixedPivot = await screenPoint(affinePivot);
  assert.deepEqual(await coordinates('pt'), [390, 487]);
  assert.equal(await input('Width (pt)').inputValue(), '117.5');
  const gripPoint = await screenPoint(affineGrip);
  assert.ok(fixedPivot.every((value, axis) => Math.abs(value - gripPoint[axis]) < .002));
  await set('Width (pt)', 150);
  assert.equal(await input('Width (pt)').inputValue(), '150');
  assert.deepEqual(await coordinates('pt'), [390, 487]);
  await set('Rotation (°)', 45);
  assert.deepEqual(await coordinates('pt'), [390, 487]);
  await rotateOnCanvas(affinePivot, page.locator('[data-rotate="' + affine.id + '"]'));
  await waitForRotation(75, 1);
  assert.deepEqual(await coordinates('pt'), [390, 487]);
  const finalPivot = await screenPoint(affinePivot);
  assert.ok(fixedPivot.every((value, axis) => Math.abs(value - finalPivot[axis]) < .002));
  assert.match((await download('Export PDF')).toString('ascii', 0, 8), /^%PDF-/);
  assert.deepEqual(errors, []);
  console.log('Object transform verified: pivot coordinates, proportional scale and resizing, mixed units, canvas rotation, undo/redo, reopening, a shared affine pivot for the inspector and handles, and native PDF.');
} finally {
  await browser.close();
}
