import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(25000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: typeof name === 'string'});
  const library = page.getByRole('dialog', {name: 'Place image', exact: true});
  const paper = page.locator('#paper');
  const embedded = () => paper.locator('image[href^="data:image/jpeg"]');
  const pick = name => library.getByRole('button', {name, exact: true});
  const details = name => pick('Details for ' + name);
  const info = page.locator('#image-information');
  const status = page.locator('#image-status');

  async function imageFile(name, color, width, height) {
    const encoded = await page.evaluate(({color, width, height}) => {
      const canvas = document.createElement('canvas');
      canvas.width = width;
      canvas.height = height;
      const context = canvas.getContext('2d');
      context.fillStyle = color;
      context.fillRect(0, 0, width, height);
      context.fillStyle = '#eaddae';
      context.fillRect(0, 0, Math.round(width / 13), height);
      return canvas.toDataURL().split(',')[1];
    }, {color, width, height});
    return {name, mimeType: 'image/png', buffer: Buffer.from(encoded, 'base64')};
  }

  async function upload(action, image) {
    const pending = page.waitForEvent('filechooser');
    await pick(action).click();
    await (await pending).setFiles(image);
  }

  async function save() {
    const pending = page.waitForEvent('download');
    await button('Save project').click();
    const bytes = await readFile(await (await pending).path());
    return {bytes, document: JSON.parse(bytes)};
  }

  function allImages(items) {
    return items.flatMap(item => [
      ...item.commands.filter(command => command.op === 'image').map(command => ({item, command})),
      ...allImages(item.children ?? [])
    ]);
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('Place image').click();
  await details('Wind turbines').click();
  await library.getByText(/1 · Cover · wind/).waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-image-library.png')});
  await library.getByRole('button', {name: /1 · Cover · wind/}).click();
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'wind');

  const original = await imageFile('Field sample.png', '#294d6f', 120, 72);
  const replacement = await imageFile('Autumn plate.png', '#914a29', 64, 114);
  const unused = await imageFile('Contact sheet.png', '#866a58', 90, 90);
  await button('Place image').click();
  await upload('Add to library…', unused);
  await status.filter({hasText: /^Image added to the library[.]$/}).waitFor();
  assert.equal(await embedded().count(), 0);
  await pick('Remove unused').click();
  await status.filter({hasText: /^Unused image removed[.]$/}).waitFor();
  assert.equal(await pick(unused.name).count(), 0);
  await upload('Add to library…', original);
  await info.filter({hasText: /120 × 72 px/}).waitFor();
  assert.equal(await embedded().count(), 0);
  await pick(original.name).click();
  await embedded().waitFor();
  const oldUrl = await embedded().getAttribute('href');

  await button('Crop photo').click();
  await page.getByRole('combobox', {name: 'Mask', exact: true}).selectOption('ellipse');
  const focus = page.getByLabel('X focus (%)', {exact: true});
  await focus.fill('65');
  await focus.press('Tab');
  const zoom = page.getByLabel('Crop zoom (%)', {exact: true});
  await zoom.fill('125');
  await zoom.press('Tab');

  await button('3 · Page 3').click();
  await button('Place image').click();
  await pick(original.name).click();
  await embedded().waitFor();
  assert.equal(await embedded().getAttribute('href'), oldUrl);
  await button('Create reusable graphic').click();
  await embedded().waitFor();
  const first = await save();
  const [key] = Object.keys(first.document.images);
  const before = allImages(first.document.pages[0].items).find(use => use.command.text === key);
  assert.equal(first.document.imageNames[key], original.name);
  assert.equal(before.item.crop.mask, 'ellipse');
  assert.equal(allImages(first.document.graphics[0].items)[0].command.text, key);

  await button('Place image').click();
  await details(original.name).click();
  assert.equal(await pick('Remove unused').isDisabled(), true);
  await library.getByText(/1 · Cover · Field sample.png/).waitFor();
  await library.getByText(/Graphic · .*Field sample.png/).waitFor();
  await page.getByRole('textbox', {name: 'Image name'}).fill('Field canopy');
  await pick('Rename').click();
  await status.filter({hasText: /^Image renamed[.]$/}).waitFor();
  await upload('Replace source…', replacement);
  await status.filter({hasText: /^Image source replaced across the report[.]$/}).waitFor();
  await info.filter({hasText: /64 × 114 px/}).waitFor();
  await pick('Close image library').click();

  const updated = await embedded().getAttribute('href');
  assert.notEqual(updated, oldUrl);
  await button('1 · Cover').click();
  assert.equal(await embedded().getAttribute('href'), updated);
  await button('Undo').click();
  assert.equal(await embedded().getAttribute('href'), oldUrl);
  await button('Redo').click();
  assert.equal(await embedded().getAttribute('href'), updated);

  const second = await save();
  assert.deepEqual(Object.keys(second.document.images), [key]);
  assert.notEqual(second.document.images[key], first.document.images[key]);
  assert.equal(second.document.imageNames[key], replacement.name);
  const after = allImages(second.document.pages[0].items).find(use => use.command.text === key);
  assert.deepEqual(after.item.crop.frame, before.item.crop.frame);
  assert.equal(after.item.crop.mask, before.item.crop.mask);
  assert.equal(after.item.crop.focusX, .65);
  assert.equal(after.item.crop.zoom, 125);
  assert.ok(Math.abs(after.item.crop.aspect - 64 / 114) < .00001);
  const {item: sharedFrame, command: shared} = allImages(second.document.graphics[0].items)[0];
  const [x, y, width, height] = allImages(first.document.graphics[0].items)[0].command.values;
  assert.equal(shared.text, key);
  assert.equal(sharedFrame.crop.fit, 'contain');
  assert.deepEqual(sharedFrame.crop.frame, [x, y, x + width, y + height]);
  assert.ok(Math.abs(shared.values[2] / shared.values[3] - 64 / 114) < .00001);

  await button('3 · Page 3').click();
  const samplePoint = await embedded().evaluate(node => {
    const box = node.getBBox();
    const matrix = node.ownerSVGElement.getScreenCTM().inverse().multiply(node.getScreenCTM());
    const point = new DOMPoint(box.x + box.width / 2, box.y + box.height / 2).matrixTransform(matrix);
    return [point.x, point.y];
  });
  const proofResponse = page.waitForResponse(response => response.url().endsWith('/api/export?proof=true'), {timeout: 45000});
  await button('Print proof').click();
  const proof = await proofResponse;
  if (!proof.ok()) assert.fail(await proof.text());
  const proofCanvas = page.locator('#proof-viewport[data-page="3"] canvas');
  await proofCanvas.waitFor({timeout: 55000});
  const pixel = await proofCanvas.evaluate((canvas, [x, y]) => [...canvas.getContext('2d')
    .getImageData(Math.floor(x * canvas.width / 612), Math.floor(y * canvas.height / 792), 1, 1).data], samplePoint);
  assert.ok(pixel[0] > pixel[1] + 45 && pixel[1] > pixel[2] + 12,
    'The native PDF shows the replacement photo at the shared graphic position, got ' + pixel.join(', '));
  await button('Close print proof').click();

  // Copy from the amended project to an older saved version of the same library.
  await button('1 · Cover').click();
  await button('Layers').click();
  await button(original.name).click();
  await page.keyboard.press('Control+c');
  await page.locator('#open-file').setInputFiles({name: 'previous.folio.json', mimeType: 'application/json', buffer: first.bytes});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  await page.keyboard.press('Control+v');
  await page.getByRole('status').filter({hasText: 'Objects added'}).waitFor();
  const collision = await save();
  const fresh = Object.keys(collision.document.images).find(id => id !== key);
  assert.equal(collision.document.images[key], first.document.images[key]);
  assert.equal(collision.document.images[fresh], second.document.images[key]);
  assert.equal(collision.document.imageNames[fresh], replacement.name);
  assert.equal(allImages(collision.document.pages[0].items).filter(use => use.command.text === fresh).length, 1);

  // Importing the page reuses that same version by its original key only if its bytes match.
  await page.locator('#import-pages-file').setInputFiles({name: 'relinked.folio.json', mimeType: 'application/json', buffer: second.bytes});
  const importDialog = page.getByRole('dialog', {name: 'Import report pages'});
  await importDialog.getByRole('checkbox').first().waitFor();
  const pages = await importDialog.getByRole('checkbox').all();
  for (const checkbox of pages.slice(1)) await checkbox.uncheck();
  await importDialog.getByRole('button', {name: 'Import selected pages'}).click();
  const importedStatus = page.getByRole('status').filter({hasText: 'Page imported'});
  const importError = page.locator('#import-pages-error').filter({hasText: /\S/});
  await importedStatus.or(importError).waitFor();
  if (await importError.isVisible()) assert.fail(await importError.textContent());
  const imported = await save();
  const importedImage = Object.entries(imported.document.images)
    .find(([id, data]) => id !== key && id !== fresh && data === second.document.images[key]);
  assert.ok(importedImage);
  assert.equal(imported.document.imageNames[importedImage[0]], replacement.name);
  assert.equal(imported.document.images[key], first.document.images[key]);

  await button('Place image').click();
  await details('Wind turbines').click();
  await upload('Replace source…', unused);
  await status.filter({hasText: /^Image source replaced across the report[.]$/}).waitFor();
  await pick('Close image library').click();
  const stock = await save();
  const replacementKey = Object.keys(stock.document.imageNames).find(id => stock.document.imageNames[id] === unused.name);
  assert.ok(replacementKey);
  const assets = stock.document.pages.flatMap(page => allImages(page.items));
  assert.equal(assets.filter(use => use.command.text === 'wind').length, 0);
  assert.equal(assets.filter(use => use.command.text === replacementKey).length, 2);
  assert.equal(stock.document.images[key], first.document.images[key]);

  assert.deepEqual(errors, []);
  console.log('Image library verified: import without placing, reuse, locate, rename, remove unused images, relink cropped and shared placements, undo/redo, native proof, and portable copy/import.');
} finally {
  await browser.close();
}
