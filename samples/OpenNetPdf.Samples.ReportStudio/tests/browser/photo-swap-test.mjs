import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {readFile} from 'node:fs/promises';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(12000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const status = message => page.getByRole('status').getByText(message, {exact: true}).waitFor();
  const layer = (id, key) => page.locator('#paper [data-item="' + id + '"] image[href="/photos/' + key + '"]');
  const canvasCaption = page.locator('#paper [data-item="caption"]');
  const geometry = () => canvasCaption.locator('rect').first().evaluate(node =>
    ['x', 'y', 'width', 'height'].map(name => node.getAttribute(name)));
  const paper = {id: randomUUID(), name: 'Photo study', width: 612, height: 792, items: []};
  const item = (id, kind, name, commands) => ({id, kind, name, commands,
    x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0});
  const cmd = (op, values = [], text = null) => ({op, values, text});
  const wind = item('wind-frame', 'image', 'Wide photograph', [cmd('image', [48, 480, 270, 175], 'wind')]);
  const solar = item('solar-frame', 'image', 'Portrait photograph', [cmd('image', [363, 500, 135, 190], 'solar')]);
  wind.templateImage = 'opening_image';
  solar.rotation = 9;
  solar.crop = {frame: [363, 500, 498, 690], aspect: 135 / 190, fit: 'cover', zoom: 110,
    focusX: .28, focusY: .65, mask: 'ellipse', outline: []};
  const caption = item('caption', 'paragraph', 'Opening caption', []);
  caption.captionAnchor = {photoId: wind.id, position: 'below', gap: 7};
  caption.textBlock = {text: 'Field notes from the expedition', x: 0, baseline: 0, width: 100,
    height: 40, size: 10, leading: 12, font: 0, color: 0x192940};
  paper.items.push(wind, solar, caption);

  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const snapshot = async () => JSON.parse(await download('Save project'));
  const pdfImages = bytes => page.evaluate(async data => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: new Uint8Array(data), wasmUrl: runtime + 'wasm/', isEvalSupported: false});
    try {
      const pdf = await loader.promise;
      const operations = await (await pdf.getPage(1)).getOperatorList();
      return operations.argsArray.filter((_, index) => operations.fnArray[index] === pdfjs.OPS.paintImageXObject)
        .map(([, width, height]) => [width, height]);
    } finally { await loader.destroy(); }
  }, [...bytes]);

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'swap.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify({title: 'Field notes', pages: [paper]}))});
  await layer(wind.id, 'wind').waitFor();
  const original = await snapshot();
  const originalPdf = await download('Export PDF');
  const originalCaption = await geometry();
  await button('Layers').click();
  await button(wind.name).click();
  await button(solar.name).click({modifiers: ['Shift']});
  await button('Swap photo sources').press('Enter');
  await status('Photo sources swapped');
  await layer(wind.id, 'solar').waitFor();
  await layer(solar.id, 'wind').waitFor();
  const swapped = await snapshot();
  const [left, right, note] = swapped.pages[0].items;
  assert.deepEqual(left.crop.frame, [48, 480, 318, 655]);
  assert.deepEqual(right.crop.frame, solar.crop.frame);
  assert.equal(right.crop.mask, 'ellipse');
  assert.equal(right.crop.zoom, 110);
  assert.equal(right.crop.focusX, .28);
  assert.equal(right.crop.focusY, .65);
  assert.equal(right.rotation, 9);
  assert.equal(left.name, wind.name);
  assert.equal(right.name, solar.name);
  assert.equal(left.templateImage, wind.templateImage);
  assert.deepEqual(note.captionAnchor, caption.captionAnchor);
  assert.deepEqual(await geometry(), originalCaption);
  assert.deepEqual(swapped.images, original.images);
  const swappedPdf = await download('Export PDF');
  const originalImages = await pdfImages(originalPdf);
  assert.equal(originalImages.length, 2);
  assert.notDeepEqual(originalImages[0], originalImages[1]);
  assert.deepEqual(await pdfImages(swappedPdf), originalImages.toReversed());

  await button('Undo').click();
  await layer(wind.id, 'wind').waitFor();
  assert.deepEqual(await download('Export PDF'), originalPdf);
  await button('Redo').click();
  assert.deepEqual(await download('Export PDF'), swappedPdf);

  // Decoding both sources must succeed before either frame is changed.
  let failedRequests = 0;
  await page.route('**/photos/solar', route => {
    failedRequests++;
    return route.abort();
  });
  await button('Swap photo sources').click();
  await status('A photo source could not be opened. Both frames kept their current photos.');
  assert.ok(failedRequests);
  assert.deepEqual((await snapshot()).pages, swapped.pages);
  await page.locator('[data-layer-id="' + wind.id + '"]').getByRole('button', {name: 'Lock layer'}).click();
  await button('Swap photo sources').waitFor({state: 'hidden'});
  assert.deepEqual(errors, []);
  console.log('Swapping photo sources preserves crops, captions, a template image key, PDF output and atomic undo.');
} finally {
  await browser.close();
}
