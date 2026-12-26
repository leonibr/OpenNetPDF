import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, realpath, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const root = await mkdtemp(join(tmpdir(), 'folio-template-images-'));
const folder = await realpath(root);
const client = new Client({name: 'folio-image-test', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

const design = {title: 'Field notes', pages: [{name: 'Study summary', layers: [
  {kind: 'text', name: 'Heading', x: 45, y: 38, width: 522, height: 60, font: 'serif', size: 34,
    parts: ['Field notes']},
  {kind: 'text', name: 'Lead', x: 45, y: 106, width: 410, height: 60, size: 15,
    parts: ['One source photo can serve both the cover story and its detail panel.']},
  {kind: 'image', name: 'Cover image', x: 45, y: 184, width: 522, height: 234, imageKey: 'feature', asset: 'crops', fit: 'cover'},
  {kind: 'image', name: 'Detail image', x: 45, y: 454, width: 190, height: 190, asset: 'crops', fit: 'contain',
    photoPlacement: {x: 28, y: 450, width: 252, height: 196}},
  {kind: 'text', name: 'Detail heading', x: 259, y: 460, width: 280, height: 80, size: 18, font: 'serif',
    parts: ['A second frame, a different fit.']},
  {kind: 'rectangle', name: 'Foot rule', x: 45, y: 699, width: 522, height: 1, color: '#247463'}
]}]};
const photos = project => project.pages[0].items.filter(item => item.kind === 'image');
const imageKey = item => item.commands.find(command => command.op === 'image').text;
let fault;

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  async function call(name, arguments_) {
    const reply = await client.callTool({name, arguments: arguments_});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  const authored = await call('folio_author_template', {design, output: 'field.folio.json'});
  assert.deepEqual(authored.sample, {images: {feature: null}});
  const authoredPath = join(folder, 'field.folio.json');
  const source = JSON.parse(await readFile(authoredPath, 'utf8'));
  const originalFrames = photos(source).map(photo => photo.crop.frame);
  const detailPlacement = photos(source)[1].crop.placement;
  assert.deepEqual(detailPlacement, [28, 146, 252, 196]);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.on('pageerror', error => {fault = error;});
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Template data'});
  const canvas = page.locator('#paper');
  const json = dialog.getByRole('textbox', {name: 'Data JSON'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function applyImages(values) {
    await button('Template data').click();
    await json.fill(JSON.stringify({images: values}));
    await button('Apply data').click();
    await dialog.waitFor({state: 'hidden', timeout: 12000}).catch(async error => {
      throw Error('Image update did not close the dialog. ' + (await dialog.locator('#template-data-status').textContent()), {cause: error});
    });
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(authoredPath);
  await canvas.getByText('Field notes', {exact: true}).waitFor();
  await button('Template data').click();
  await dialog.getByRole('textbox', {name: 'Image key for Detail image'}).fill('feature');
  await button('Save inputs').click();
  await dialog.waitFor({state: 'hidden'});
  const portable = await download('Save project');
  await writeFile(join(folder, 'visual.folio.json'), portable);
  const inspected = await call('folio_inspect_design', {design: 'visual.folio.json'});
  const inspectedDetail = inspected.pages[0].layers.find(layer => layer.name === 'Detail image');
  assert.equal(inspectedDetail.imageKey, 'feature');
  assert.deepEqual(inspectedDetail.photoPlacement, design.pages[0].layers[3].photoPlacement);
  assert.ok(inspected.images.some(image => image.key === 'wind'));

  await applyImages({feature: {asset: 'wind'}});
  assert.equal(await canvas.locator('image[href="/photos/wind"]').count(), 2);

  // Make a synthetic, wide JPEG to exercise a different aspect ratio without using another source file.
  const jpeg = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 360;
    canvas.height = 110;
    const pen = canvas.getContext('2d');
    const colors = ['#052f3e', '#16685e', '#459c7c', '#a6ce83', '#e6df99', '#d99e52'];
    colors.forEach((color, index) => {
      pen.fillStyle = color;
      pen.fillRect(index * 60, 0, 60, 110);
    });
    return canvas.toDataURL('image/jpeg', .93).split(',')[1];
  });
  await button('Template data').click();
  await dialog.getByLabel('Image for feature', {exact: true}).setInputFiles({
    name: 'field-colors.jpg', mimeType: 'image/jpeg', buffer: Buffer.from(jpeg, 'base64')
  });
  await dialog.getByRole('status').filter({hasText: 'Image loaded'}).waitFor();
  const supplied = JSON.parse(await json.inputValue());
  assert.match(supplied.images.feature.jpeg, /^\/9j\//);
  await button('Apply data').click();
  await dialog.waitFor({state: 'hidden'});
  assert.equal(await canvas.locator('image[href^="data:image/jpeg"]').count(), 2);
  const resolved = JSON.parse((await download('Save project')).toString());
  assert.deepEqual(photos(resolved).map(item => item.crop.frame), originalFrames);
  assert.deepEqual(photos(resolved).map(item => item.crop.fit), ['cover', 'contain']);
  assert.deepEqual(photos(resolved)[1].crop.placement, detailPlacement);
  assert.equal(photos(resolved).map(imageKey)[0], photos(resolved).map(imageKey)[1]);
  assert.equal(Object.keys(resolved.images).length, 1);

  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-template-images.png')});
  const pdf = await download('Export PDF');
  const nativeImages = await page.evaluate(async bytes => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: new Uint8Array(bytes), wasmUrl: runtime + 'wasm/',
      isEvalSupported: false, enableXfa: false});
    try {
      const report = await loader.promise;
      const operations = await (await report.getPage(1)).getOperatorList();
      return operations.argsArray.filter((_, index) => operations.fnArray[index] === pdfjs.OPS.paintImageXObject)
        .map(args => args[0]);
    } finally { await loader.destroy(); }
  }, [...pdf]);
  assert.equal(nativeImages.length, 2);
  assert.equal(nativeImages[0], nativeImages[1]);

  await writeFile(join(folder, 'data.json'), JSON.stringify(supplied));
  await call('folio_render_report', {template: 'visual.folio.json', data: 'data.json', output: 'field.pdf'});
  assert.deepEqual(await readFile(join(folder, 'field.pdf')), pdf);

  await button('Template data').click();
  await json.fill(JSON.stringify({images: {feature: {jpeg: 'bm90IGpwZWc='}}}));
  await button('Apply data').click();
  await dialog.getByRole('status').filter({hasText: 'valid JPEG'}).waitFor();
  await button('Close template data').click();
  await dialog.waitFor({state: 'hidden'});
  assert.equal(await canvas.locator('image[href^="data:image/jpeg"]').count(), 2);
  await applyImages({feature: {asset: 'solar'}});
  assert.equal(await canvas.locator('image[href="/photos/solar"]').count(), 2);
  const replaced = JSON.parse((await download('Save project')).toString());
  assert.equal(Object.keys(replaced.images).length, 0);
  assert.deepEqual(photos(replaced)[1].crop.placement, detailPlacement);
  assert.equal(fault, undefined);

  await writeFile(join(output, 'folio-template-images.folio.json'), portable);
  await writeFile(join(output, 'folio-template-images.data.json'), JSON.stringify(supplied));
  await writeFile(join(output, 'folio-template-images.pdf'), pdf);
  console.log('Image slots verified through MCP and the editor: grouped frames, upload, stable crop geometry, rejected invalid JPEG, and identical native PDFs.');
} finally {
  await client.close();
  await browser.close();
  await rm(root, {recursive: true, force: true});
}
