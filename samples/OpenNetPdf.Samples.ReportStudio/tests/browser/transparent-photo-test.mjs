import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const temp = await mkdtemp(join(tmpdir(), 'folio-alpha-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

const design = {title: 'Brand artwork proof', pages: [{name: 'Color proof', layers: [
  {kind: 'text', name: 'Heading', x: 48, y: 42, width: 516, height: 60, font: 'serif', size: 32,
    parts: ['Brand artwork proof']},
  {kind: 'text', name: 'Lead', x: 48, y: 102, width: 516, height: 45, font: 'sans', size: 14,
    parts: ['Transparent, translucent, and opaque artwork on a printed color panel.']},
  {kind: 'rectangle', name: 'Color panel', x: 48, y: 160, width: 500, height: 270, color: '#204080'},
  {kind: 'image', name: 'Brand artwork', x: 80, y: 190, width: 300, height: 200, asset: 'solar', imageKey: 'brand'}
]}]};

try {
  const {template} = await authorTemplate(design);
  template.pages[0].items.find(item => item.kind === 'image').shadow =
    {x: 22, y: 20, blur: 0, color: '#000000', opacity: .55};
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper');
  const data = page.getByRole('dialog', {name: 'Template data'});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const pixels = async pdf => page.evaluate(async base64 => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(base64), wasmUrl: runtime + 'wasm/',
      isEvalSupported: false, enableXfa: false});
    try {
      const report = await loader.promise;
      const page = await report.getPage(1);
      const display = page.getViewport({scale: 1});
      const canvas = document.createElement('canvas');
      canvas.width = display.width;
      canvas.height = display.height;
      const context = canvas.getContext('2d');
      await page.render({canvas, canvasContext: context, viewport: display}).promise;
      return [[125, 245], [230, 196], [330, 265], [390, 380]].map(([x, y]) =>
        [...context.getImageData(x, y, 1, 1).data].slice(0, 3));
    } finally { await loader.destroy(); }
  }, pdf.toString('base64'));
  const near = (actual, expected, label) => assert.ok(actual.every((value, i) => Math.abs(value - expected[i]) < 5),
    label + ': ' + actual.join(', ') + ' instead of ' + expected.join(', '));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  const png = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 1500;
    canvas.height = 1000;
    const context = canvas.getContext('2d');
    context.fillStyle = 'rgba(224, 64, 32, .5)';
    context.fillRect(500, 0, 500, 1000);
    context.fillStyle = '#f0c820';
    context.fillRect(1000, 0, 500, 1000);
    return canvas.toDataURL('image/png').split(',')[1];
  });
  const file = {name: 'brand-artwork.png', mimeType: 'image/png', buffer: Buffer.from(png, 'base64')};
  await page.locator('#open-file').setInputFiles({name: 'brand.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await canvas.getByText('Brand artwork proof', {exact: true}).waitFor();
  await button('Template data').click();
  await data.getByLabel('Image for brand', {exact: true}).setInputFiles(file);
  await data.getByRole('status').filter({hasText: 'Image loaded'}).waitFor();
  const supplied = JSON.parse(await data.getByRole('textbox', {name: 'Data JSON'}).inputValue());
  assert.match(supplied.images.brand.png, /^iVBORw0KGgo/);
  const response = page.waitForResponse(value => value.url().endsWith('/api/export?proof=true'));
  await button('Proof with data').click();
  const rendered = await response;
  if (!rendered.ok()) assert.fail(await rendered.text());
  await proof.locator('canvas').waitFor({timeout: 30000}).catch(async error => {
    throw Error(await proof.locator('#proof-message').textContent(), {cause: error});
  });

  const native = await download('Download PDF');
  await proof.getByRole('button', {name: 'Photo resolution'}).click();
  const resolution = page.getByRole('dialog', {name: 'Photo resolution'});
  await resolution.getByText('1500 × 1000', {exact: true}).waitFor();
  assert.equal(await resolution.getByRole('button', {name: /^Locate/}).count(), 0);
  await resolution.press('Escape');
  await resolution.waitFor({state: 'hidden'});
  assert.ok(native.length < 2_000_000, 'Compress the PNG color and alpha streams in the native PDF.');
  const [clear, semi, solid, shadowOnly] = await pixels(native);
  near(clear, [32, 64, 128], 'Clear region keeps the panel color');
  near(semi, [128, 64, 80], 'Half-alpha region blends with the panel');
  near(solid, [240, 200, 32], 'Opaque region keeps its color');
  assert.ok(shadowOnly.every((value, channel) => value < clear[channel]), 'The opaque silhouette casts a shadow');
  const automated = join(temp, 'brand.pdf');
  await renderPdf(template, supplied, automated);
  assert.deepEqual(await readFile(automated), native);
  assert.equal((await page.request.post(url + '/api/export', {data: {
    ...template, images: {['upload-' + crypto.randomUUID()]: 'dGhpcyBpcyBub3QgYW4gaW1hZ2U='}
  }})).status(), 400);

  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-transparent-photos.png')});
  await writeFile(join(output, 'folio-transparent-photos.pdf'), native);
  await writeFile(join(output, 'folio-transparent-photos.folio.json'), JSON.stringify(template));
  await writeFile(join(output, 'folio-transparent-photos.data.json'), JSON.stringify(supplied));

  await proof.getByRole('button', {name: 'Close print proof', exact: true}).click();
  await proof.waitFor({state: 'hidden'});
  assert.deepEqual(JSON.parse(await data.getByRole('textbox', {name: 'Data JSON'}).inputValue()), supplied);
  assert.equal(await canvas.locator('image[href^="data:image/png"]').count(), 0);
  await button('Apply data').click();
  await data.waitFor({state: 'hidden'});
  await button('Place image').click();
  await page.locator('#image-file').setInputFiles(file);
  await canvas.locator('image[href^="data:image/png"]').nth(1).waitFor();
  const saved = JSON.parse((await download('Save project')).toString());
  assert.equal(Object.values(saved.images).filter(image => image.startsWith('iVBORw0KGgo')).length, 2);

  const oversized = Buffer.from(supplied.images.brand.png, 'base64');
  oversized.writeUInt32BE(1601, 16);
  const invalid = {...template, images: {['upload-' + crypto.randomUUID()]: oversized.toString('base64')}};
  const rejected = await page.request.post(url + '/api/export', {data: invalid});
  assert.equal(rejected.status(), 400);
  assert.match((await rejected.json()).error, /PNG exceeds the image dimensions or pixel budget/);
  assert.deepEqual(errors, []);
  console.log('Transparent artwork verified: visual upload, PNG slot data, native alpha and silhouette shadow, and matching automated PDF.');
} finally {
  await browser.close();
  await rm(temp, {recursive: true, force: true});
}
