import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(12000);
  const button = name => page.getByRole('button', {name, exact: true});
  const input = name => page.locator('#properties').getByLabel(name, {exact: true});
  const paper = page.locator('#paper');
  const captionText = 'Fig. 1. Evening wind observation.';
  const photoId = '1'; // The existing .NET report samples use numeric layer IDs.
  const frame = [70, 500, 270, 640];
  const fixture = {title: 'Photo story', pages: [{id: randomUUID(), name: 'Opening', width: 612, height: 792,
    items: [{id: photoId, name: 'Wind observation', kind: 'image', x: 0, y: 0,
      rotation: 0, scaleX: 1, scaleY: 1, commands: [
        {op: 'push', values: []},
        {op: 'move', values: [70, 500]}, {op: 'line', values: [270, 500]},
        {op: 'line', values: [270, 640]}, {op: 'line', values: [70, 640]},
        {op: 'close', values: []}, {op: 'clip', values: []}, {op: 'end', values: []},
        {op: 'image', values: [50, 470, 260, 195], text: 'wind'}, {op: 'pop', values: []}
      ]}]
  }]};

  async function set(name, value) {
    const field = input(name);
    await field.fill(String(value));
    await field.press('Tab');
  }
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const snapshot = async () => JSON.parse(await download('Save project'));
  const caption = id => paper.locator('[data-item="' + id + '"]');
  const bounds = id => caption(id).locator('rect[pointer-events="all"]').first().evaluate(node =>
    ['x', 'y', 'width', 'height'].map(name => Number(node.getAttribute(name))));
  const pdfCaption = async () => page.evaluate(async data => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: new Uint8Array(data), wasmUrl: runtime + 'wasm/', isEvalSupported: false});
    try {
      const pdf = await loader.promise;
      const content = await (await pdf.getPage(1)).getTextContent();
      return content.items.filter(item => item.str);
    } finally { await loader.destroy(); }
  }, [...await download('Export PDF')]);

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'photo-story.folio.json',
    mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(fixture))});
  const image = paper.locator('image[href="/photos/wind"]');
  await image.waitFor();
  await button('Layers').click();
  await button('Wind observation').click();
  await button('Add caption').click();
  await set('Text', captionText);
  const original = (await snapshot()).pages[0].items.find(entry => entry.captionAnchor);
  assert.equal(original.captionAnchor.photoId, photoId);
  assert.deepEqual(await bounds(original.id), [70, 298, 200, 40]);

  await button('Select photo').click();
  const point = await image.evaluate(node => {
    const matrix = node.closest('[data-item]').getScreenCTM();
    const {x, y} = new DOMPoint(170, 222).matrixTransform(matrix);
    return {x, y};
  });
  await page.mouse.move(point.x, point.y);
  await page.mouse.down();
  await page.mouse.move(point.x + 50, point.y + 32, {steps: 8});
  await page.waitForFunction(id => +document.querySelector(
    '#paper [data-item="' + id + '"] rect[pointer-events="all"]').getAttribute('x') > 90, original.id);
  await page.mouse.up();
  await set('Width (pt)', 180);
  await set('Rotation (°)', 90);
  await button('Select caption').click();
  await input('Caption placement').selectOption('above');
  await set('Caption gap (pt)', 12);
  const saved = await download('Save project');
  const {items} = JSON.parse(saved).pages[0];
  const changed = items.find(entry => entry.id === original.id);
  const photo = items.find(entry => entry.id === photoId);
  const crop = photo.crop?.frame ?? frame;
  const [, top, width, height] = await bounds(original.id);
  assert.ok(Math.abs(width - (crop[3] - crop[1]) * photo.scaleY) < .00001);
  assert.ok(Math.abs(top + height + 12 - (photo.y + crop[0] * photo.scaleX)) < .00001);
  const printed = await pdfCaption();
  assert.equal(printed.map(item => item.str).join(' '), captionText);
  assert.ok(printed.length > 1, 'The caption rewraps to the narrower rotated frame');
  assert.ok(Math.abs(printed[0].transform[5] - (792 - changed.textBlock.baseline)) < .01);

  const photoLayer = page.locator('[data-layer-id="' + photoId + '"]');
  await photoLayer.getByRole('button', {name: 'Hide layer'}).click();
  await caption(original.id).waitFor({state: 'detached'});
  assert.deepEqual(await pdfCaption(), []);
  await photoLayer.getByRole('button', {name: 'Show layer'}).click();
  await button('Wind observation').click();
  await page.keyboard.press('Control+d');
  const duplicates = (await snapshot()).pages[0].items;
  const newCaption = duplicates.find(entry => entry.captionAnchor && entry.id !== original.id);
  assert.ok(newCaption && newCaption.captionAnchor.photoId !== photoId);
  assert.equal(duplicates.find(entry => entry.id === newCaption.captionAnchor.photoId).kind, 'image');
  await button('Undo').click();

  await page.locator('#import-pages-file').setInputFiles({name: 'photo-story.folio.json',
    mimeType: 'application/json', buffer: saved});
  await page.getByRole('dialog', {name: 'Import report pages'}).getByRole('button', {name: 'Import selected pages'}).click();
  await page.getByRole('dialog', {name: 'Import report pages'}).waitFor({state: 'hidden'});
  const imported = (await snapshot()).pages[1].items;
  const importedCaption = imported.find(entry => entry.captionAnchor);
  assert.equal(importedCaption.captionAnchor.photoId, imported.find(entry => entry.kind === 'image').id);
  assert.notEqual(imported.find(entry => entry.kind === 'image').id, photoId);
  await button('Layers').click();
  await page.locator('[data-layer-id="' + importedCaption.id + '"] .layer-name').click();
  await button('Detach caption').click();
  await button('Wind observation').click({modifiers: ['Shift']});
  await button('Attach selected text as caption').click();
  assert.ok((await snapshot()).pages[1].items.some(entry => entry.captionAnchor));
  if (process.env.STUDIO_TEST_OUTPUT)
    await writeFile(join(process.env.STUDIO_TEST_OUTPUT, 'folio-photo-caption.folio.json'), saved);
  assert.deepEqual(errors, []);
  console.log('Photo captions follow a clipped photo live, appear in native PDF, and survive duplicate and import.');
} finally {
  await browser.close();
}
