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
  const canvas = page.locator('#paper');
  const viewport = page.getByRole('region', {name: 'Report canvas'});
  const crop = canvas.locator('.crop-view'), hit = crop.locator('[data-crop-pan]');
  const apply = button('Apply crop');
  const slider = page.getByRole('slider', {name: 'Photo zoom'});
  const status = page.locator('#feedback');
  function average(data) {
    const sum = [0, 0, 0];
    for (let index = 0; index < data.length; index += 4) {
      for (let channel = 0; channel < 3; channel++) sum[channel] += data[index + channel];
    }
    return sum.map(value => value * 4 / data.length);
  }

  const image = key => canvas.locator('.scene-node image[href="/photos/' + key + '"]');
  const placement = photo => photo.evaluate(node => ({
    transform: node.getAttribute('transform'),
    width: +node.getAttribute('width'), height: +node.getAttribute('height'),
    object: node.closest('[data-item]').getAttribute('transform'),
    aperture: node.closest('[clip-path]')?.getAttribute('clip-path')
  }));
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function drag(x, y, dx, dy, release = true) {
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x + dx, y + dy, {steps: 8});
    if (release) await page.mouse.up();
  }

  await page.goto(url);
  const wind = image('wind');
  await wind.waitFor();
  const originalGrid = await download('Export PDF');
  await button('Layers').click();
  await button('wind').click();
  const originalWind = await placement(wind);
  await button('Edit crop on page').click();
  await hit.waitFor();
  assert.ok(await apply.isDisabled());
  assert.deepEqual(await placement(wind), originalWind, 'Entering a crop preserves the current recorded placement');
  const grid = await canvas.boundingBox();
  await drag(grid.x + grid.width * .6, grid.y + grid.height * .55, 0, -72);
  const movedWind = await placement(wind);
  assert.notEqual(movedWind.transform, originalWind.transform);
  assert.equal(movedWind.width, originalWind.width);
  assert.equal(movedWind.object, originalWind.object);
  assert.equal(movedWind.aperture, originalWind.aperture);
  assert.ok(await button('Undo').isDisabled());
  await button('Export PDF').click();
  assert.match(await status.textContent(), /Apply or cancel/);
  await drag(grid.x + grid.width * .55, grid.y + grid.height * .48, 0, -33, false);
  await page.keyboard.press('Escape');
  await page.mouse.up();
  assert.deepEqual(await placement(wind), movedWind, 'Escape cancels only the active gesture first');
  await page.keyboard.press('Escape');
  await crop.waitFor({state: 'hidden'});
  assert.deepEqual(await download('Export PDF'), originalGrid);

  await button('Edit crop on page').click();
  await drag(grid.x + grid.width * .6, grid.y + grid.height * .55, 0, -78);
  await slider.press('PageUp');
  assert.ok((await placement(wind)).width > originalWind.width);
  await page.getByRole('checkbox', {name: 'Show outside frame'}).uncheck();
  assert.ok(await crop.locator('image.crop-outside').isHidden());
  await page.getByRole('checkbox', {name: 'Show outside frame'}).check();
  await apply.click();
  await crop.waitFor({state: 'hidden'});
  const cropped = JSON.parse((await download('Save project')).toString());
  const croppedWind = cropped.pages[0].items.find(entry => entry.name === 'wind');
  assert.ok(croppedWind.crop.zoom > 100);
  assert.ok(croppedWind.crop.focusY > 0);
  assert.equal(croppedWind.crop.mask, 'original');
  assert.notDeepEqual(await download('Export PDF'), originalGrid);
  await button('Undo').click();
  assert.deepEqual(await download('Export PDF'), originalGrid);
  await button('Redo').click();
  const afterRedo = JSON.parse((await download('Save project')).toString());
  assert.deepEqual(afterRedo.pages[0].items.find(entry => entry.name === 'wind').crop, croppedWind.crop);

  await page.getByRole('combobox', {name: 'Report template'}).selectOption('how-a-leaf-learns-summer');
  await canvas.getByText('learns', {exact: true}).waitFor();
  const originalLeaf = await download('Export PDF');
  await button('Pages').click();
  await button('3 · Page 3').click();
  const greenhouse = image('greenhouse');
  await greenhouse.waitFor();
  await button('Layers').click();
  await button('greenhouse').click();
  assert.equal(await button('Fill page trim').count(), 0, 'An original shaped mask stays available for direct crop editing');
  const originalOutline = await greenhouse.evaluate(node => {
    const reference = node.closest('[clip-path]').getAttribute('clip-path').slice(5, -1);
    return document.getElementById(reference).querySelector('path').getAttribute('d');
  });
  await button('Edit crop on page').click();
  assert.equal(await crop.locator('.crop-aperture').getAttribute('d'), originalOutline);
  await slider.press('PageUp');
  const photo = await hit.boundingBox();
  const view = await viewport.boundingBox();
  const cx = Math.min(photo.x + photo.width * .53, view.x + view.width - 24);
  const cy = Math.max(photo.y + photo.height * .54, view.y + 32);
  const originalArch = await placement(greenhouse);
  await drag(cx, cy, -42, 32);
  assert.notEqual((await placement(greenhouse)).transform, originalArch.transform);
  await viewport.focus();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'how-a-leaf-learns-summer-crop-on-page.png')});
  const sample = {x: 489, y: 163};
  const onScreen = await canvas.locator('svg').first().evaluate((svg, point) =>
    new DOMPoint(point.x, point.y).matrixTransform(svg.getScreenCTM()).toJSON(), sample);
  const patch = await page.screenshot({clip: {x: Math.floor(onScreen.x) - 5, y: Math.floor(onScreen.y) - 5,
    width: 11, height: 11}});
  const previewPixels = await page.evaluate(async encoded => {
    const picture = new Image();
    picture.src = 'data:image/png;base64,' + encoded;
    await picture.decode();
    const context = document.createElement('canvas').getContext('2d');
    context.drawImage(picture, 0, 0);
    return [...context.getImageData(0, 0, 11, 11).data];
  }, patch.toString('base64'));
  await page.keyboard.press('Enter');
  await crop.waitFor({state: 'hidden'});
  const changedLeaf = JSON.parse((await download('Save project')).toString());
  const changedGreenhouse = changedLeaf.pages[2].items.find(entry => entry.name === 'greenhouse');
  assert.equal(changedGreenhouse.crop.mask, 'original');
  assert.ok(changedGreenhouse.crop.outline.filter(command => command.op === 'line').length > 20);
  assert.notDeepEqual(await download('Export PDF'), originalLeaf);
  await button('Print proof').click();
  const proof = page.locator('#proof-viewport[data-page="3"] canvas');
  await proof.waitFor({timeout: 45000});
  const proofPixels = await proof.evaluate((canvas, sample) => {
    const radius = Math.max(2, Math.round(canvas.width * 5.5 / 612));
    const x = Math.round(canvas.width * sample.x / 612), y = Math.round(canvas.height * sample.y / 792);
    return [...canvas.getContext('2d').getImageData(x - radius, y - radius, 2 * radius + 1, 2 * radius + 1).data];
  }, sample);
  const proofColor = average(proofPixels);
  assert.ok(average(previewPixels).every((value, channel) => Math.abs(value - proofColor[channel]) < 24),
    'Native PDF photo patch matches its on-page preview');
  await button('Close print proof').click();
  await button('Undo').click();
  assert.deepEqual(await download('Export PDF'), originalLeaf);

  await button('greenhouse').click();
  const rotation = page.getByRole('spinbutton', {name: 'Rotation (°)'});
  await rotation.fill('27');
  await rotation.press('Tab');
  await button('Edit crop on page').click();
  await slider.press('PageUp');
  const rotated = await placement(greenhouse);
  const point = await crop.locator('.crop-aperture').evaluate(node => {
    const box = node.getBBox();
    const point = new DOMPoint(box.x + box.width / 2, box.y + box.height / 2).matrixTransform(node.getScreenCTM());
    return {x: point.x, y: point.y};
  });
  await drag(point.x, point.y, -24, 28);
  const reframed = await placement(greenhouse);
  assert.notEqual(reframed.transform, rotated.transform);
  assert.equal(reframed.object, rotated.object);
  assert.equal(reframed.aperture, rotated.aperture);
  await apply.click();
  await crop.waitFor({state: 'hidden'});
  await page.getByRole('combobox', {name: 'Report template'}).selectOption('the-grid-at-dusk');
  await canvas.getByText('The Grid', {exact: true}).waitFor();
  await page.locator('summary').getByText('Page layout', {exact: true}).click();
  const allBleed = page.getByRole('spinbutton', {name: 'Bleed all sides (in)', exact: true});
  await allBleed.fill('0.125');
  await allBleed.press('Tab');
  const rightBleed = page.getByRole('spinbutton', {name: 'Bleed right (in)', exact: true});
  await rightBleed.fill('0.25');
  await rightBleed.press('Tab');
  await page.getByRole('checkbox', {name: 'Print crop marks', exact: true}).check();
  await button('Layers').click();
  await button('wind').click();
  const beforeFill = await placement(wind);
  const sourceCrop = JSON.parse((await download('Save project')).toString()).pages[0].items.find(item => item.name === 'wind').crop;
  await button('Fill page bleed').click();
  await status.filter({hasText: /^Photo fills page bleed$/}).waitFor();
  const project = JSON.parse((await download('Save project')).toString());
  const filledWind = project.pages[0].items.find(item => item.name === 'wind');
  assert.deepEqual(filledWind.crop.frame, [-9, -9, 630, 801]);
  assert.equal(filledWind.crop.fit, 'cover');
  assert.equal(filledWind.crop.focusX, sourceCrop.focusX);
  assert.equal(filledWind.crop.focusY, sourceCrop.focusY);
  const naturalAspect = await wind.evaluate(async node => {
    const picture = new Image();
    picture.src = node.getAttribute('href');
    await picture.decode();
    return picture.naturalWidth / picture.naturalHeight;
  });
  const box = await placement(wind);
  assert.ok(Math.abs(box.width / box.height - naturalAspect) < .000002);
  await button('Edit crop on page').click();
  await hit.waitFor();
  assert.ok(await apply.isDisabled());
  await page.keyboard.press('Escape');
  await crop.waitFor({state: 'hidden'});

  await button('Print proof').click();
  const dialog = page.getByRole('dialog', {name: 'Print proof', exact: true});
  await dialog.getByRole('button', {name: 'Print guides', exact: true}).click();
  const sheet = dialog.locator('#proof-viewport[data-box="Full sheet"][data-page="1"] canvas');
  await sheet.waitFor();
  const pixels = await sheet.evaluate(canvas => {
    const ink = canvas.getContext('2d');
    const sample = (x, y) => Array.from(ink.getImageData(Math.round(x * canvas.width / 675),
      Math.round(y * canvas.height / 846), 1, 1).data.slice(0, 3));
    return {left: sample(22, 380), right: sample(649, 380), outside: sample(8, 380)};
  });
  assert.deepEqual(pixels.outside, [255, 255, 255]);
  assert.ok(pixels.left.some(channel => channel < 235) && pixels.right.some(channel => channel < 235));
  await dialog.screenshot({path: join(output, 'the-grid-full-bleed-photo.png')});
  await button('Close print proof').click();

  await button('Fill page trim').click();
  await status.filter({hasText: /^Photo fills page trim$/}).waitFor();
  const trimmed = JSON.parse((await download('Save project')).toString()).pages[0].items.find(item => item.name === 'wind');
  assert.deepEqual(trimmed.crop.frame, [0, 0, 612, 792]);
  await button('Undo').click();
  const undone = JSON.parse((await download('Save project')).toString()).pages[0].items.find(item => item.name === 'wind');
  assert.deepEqual(undone.crop, filledWind.crop);
  await button('Undo').click();
  const restored = await placement(wind);
  assert.equal(restored.transform, beforeFill.transform);
  assert.equal(restored.width, beforeFill.width);

  assert.deepEqual(errors, []);
  console.log('On-page photo crops verified on both reports: unchanged entry and cancel, fixed masks, live repositioning and zoom, rotated placement, one-step undo/redo, portable crop, and native PDF export.');
} finally {
  await browser.close();
}
