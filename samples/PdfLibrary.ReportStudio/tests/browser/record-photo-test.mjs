import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';
import {importReportPages} from '../../wwwroot/page-import.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio/record-photography';
const folder = await mkdtemp(join(tmpdir(), 'folio-record-photo-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const client = new Client({name: 'folio-record-photo-test', version: '1.0.0'});

const rows = [
  {code: 'N-14', name: 'North Ridge', photo: 'wind', observation: 'Inspect the turbine access corridor before the next scheduled field visit.'},
  {code: 'W-08', name: 'West Basin', photo: 'greenhouse', observation: 'Verify enclosure shading and complete the afternoon temperature check.'},
  {code: 'S-23', name: 'South Quay', photo: null, observation: 'Confirm the next solar inspection window with the site team.'}
];
const data = records => ({datasets: {sites: records}});
const frame = (name, x, y, width, height) => ({name, x, y, width, height});
const text = (name, parts, x, y, width, height, size, font = 'sans', color = '#17363c') =>
  ({kind: 'text', ...frame(name, x, y, width, height), parts, size, font, color});
const design = {
  title: 'Site photography · Field record', author: 'Tideglass Energy Lab',
  inputs: [{key: 'sites', mode: 'dataset', name: 'Site photographs', sample: rows,
    fields: [{key: 'code', label: 'Site code'}, {key: 'name', label: 'Site name'},
      {key: 'photo', label: 'Asset key'}, {key: 'observation', label: 'Field observation'}]}],
  masters: [{key: 'detail', name: 'Site imprint',
    under: [text('Masthead', ['TIDEGLASS   /   FIELD OPERATIONS'], 44, 35, 440, 22, 10, 'mono')],
    over: [
      text('Footer', ['SITE PHOTOGRAPHY  /  ILLUSTRATIVE FIELD RECORD'], 44, 746, 445, 22, 9, 'mono'),
      {kind: 'page-field', name: 'Folio', field: 'folio', x: 568, y: 759, align: 'right', size: 9}
    ]}],
  pages: [{name: 'Site detail', master: 'detail', backgroundColor: '#f5f6ee', bookmark: 1,
    repeatFor: {input: 'sites', keyField: 'code'}, layers: [
      {kind: 'rectangle', ...frame('Masthead rule', 44, 63, 524, 1), color: '#b0c3b9'},
      text('Site code', ['SITE  /  ', {recordField: 'code'}], 44, 101, 524, 24, 10, 'mono', '#326450'),
      text('Site heading', [{recordField: 'name'}], 44, 137, 524, 77, 46, 'serif'),
      {kind: 'image', ...frame('Site photo', 44, 231, 524, 310), asset: 'solar', fit: 'cover', recordImageField: 'photo'},
      text('Observation heading', ['Field observation'], 44, 581, 524, 46, 25, 'serif'),
      text('Observation', [{recordField: 'observation'}], 44, 635, 510, 68, 16),
      {kind: 'rectangle', ...frame('Footer rule', 44, 728, 524, 1), color: '#b0c3b9'}
    ]}]
};

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  async function call(name, args) {
    const result = await client.callTool({name, arguments: args});
    if (result.isError) assert.fail(JSON.stringify(result.content));
    return result.structuredContent;
  }
  await call('folio_author_template', {design, output: 'sites.folio.json'});
  const authored = JSON.parse(await readFile(join(folder, 'sites.folio.json'), 'utf8'));
  const sourceId = authored.templateInputs[0].tableId;
  const photoField = authored.templateInputs[0].columns.find(column => column.key === 'photo').id;
  const image = authored.pages[0].items.find(item => item.name === 'Site photo');
  assert.deepEqual(image.recordPhoto, {tableId: sourceId, columnId: photoField});

  const page = await browser.newPage({viewport: {width: 1440, height: 1120}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  const record = page.getByRole('combobox', {name: 'Preview record', exact: true});
  const raster = paper.locator('[data-item="' + image.id + '"] image');
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  await page.goto(url);
  await page.locator('html[data-folio-ready=true]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(join(folder, 'sites.folio.json'));
  await paper.locator('[data-item="' + image.id + '"] image[href$="/wind"]').waitFor({state: 'attached'});
  await button('Layers').click();
  await button('Site photo').click();
  const binding = page.getByRole('combobox', {name: 'Record photo column', exact: true});
  await binding.waitFor({timeout: 4000}).catch(async error => {
    throw Error((await page.locator('folio-record-photo').innerHTML()) + '\n' + errors.join('\n'), {cause: error});
  });
  await binding.selectOption({label: 'Use frame image'});
  await paper.locator('[data-item="' + image.id + '"] image[href$="/solar"]').waitFor({state: 'attached'});
  await binding.selectOption({label: 'Asset key'});
  await paper.locator('[data-item="' + image.id + '"] image[href$="/wind"]').waitFor({state: 'attached'});
  const windAspect = Number(await raster.getAttribute('width')) / Number(await raster.getAttribute('height'));
  assert.ok(windAspect < 1, 'The portrait source is cropped at its own aspect ratio.');
  await record.selectOption({label: '2 · W-08'});
  await paper.locator('[data-item="' + image.id + '"] image[href$="/greenhouse"]').waitFor({state: 'attached'});
  const greenhouseAspect = Number(await raster.getAttribute('width')) / Number(await raster.getAttribute('height'));
  assert.ok(greenhouseAspect > 1, 'The landscape source keeps its proportions.');
  await button('Edit crop on page').click();
  await page.getByRole('slider', {name: /Photo zoom/}).press('ArrowRight');
  await button('Apply crop').click();
  const edited = await download('Save project');
  const template = JSON.parse(edited);
  const savedPhoto = template.pages[0].items.find(item => item.id === image.id);
  assert.deepEqual(savedPhoto.crop.frame, image.crop.frame);
  assert.equal(savedPhoto.crop.aspect, image.crop.aspect);
  assert.ok(savedPhoto.crop.zoom > image.crop.zoom);
  assert.equal(savedPhoto.commands.find(command => command.op === 'image').text, 'solar');

  await record.selectOption({label: '1 · N-14'});
  await paper.locator('[data-item="' + image.id + '"] image[href$="/wind"]').waitFor({state: 'attached'});
  await button('Print proof').click();
  await button('Photo resolution').click();
  const resolution = page.getByRole('dialog', {name: 'Photo resolution'});
  await resolution.getByRole('button', {name: /Locate .* on page 2$/}).click();
  await resolution.waitFor({state: 'hidden'});
  assert.equal(await record.locator('option:checked').textContent().then(text => text.trim()), '2 · W-08');
  await paper.locator('[data-item="' + image.id + '"] image[href$="/greenhouse"]').waitFor({state: 'attached'});

  const visual = await download('Export PDF');
  await writeFile(join(folder, 'edited.folio.json'), edited);
  await writeFile(join(folder, 'records.json'), JSON.stringify(data(rows)));
  await call('folio_render_report', {template: 'edited.folio.json', data: 'records.json', output: 'sites.pdf'});
  assert.deepEqual(await readFile(join(folder, 'sites.pdf')), visual);
  const pdfImages = await page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const pdf = await loader.promise;
      const sizes = [];
      for (let index = 1; index <= pdf.numPages; index++) {
        const sheet = await pdf.getPage(index);
        const {fnArray, argsArray} = await sheet.getOperatorList();
        const position = fnArray.indexOf(pdfjs.OPS.paintImageXObject);
        sizes.push(argsArray[position].slice(1, 3));
      }
      return sizes;
    } finally { await loader.destroy(); }
  }, visual.toString('base64'));
  assert.equal(pdfImages.length, 3);
  assert.ok(pdfImages[0][1] > pdfImages[0][0], 'North Ridge embeds the portrait photo.');
  assert.notDeepEqual(pdfImages[1], pdfImages[2], 'West Basin and South Quay embed distinct landscape photos.');

  await writeFile(join(folder, 'missing.json'), JSON.stringify(data([{...rows[0], photo: 'unknown-photo-key'}])));
  const missing = await call('folio_preflight_report', {template: 'edited.folio.json', data: 'missing.json'});
  assert.equal(missing.ready, false);
  assert.match(missing.issues[0].detail, /unknown-photo-key/);
  assert.equal(missing.issues[0].page.name, 'Site detail · N-14');

  const assetKey = 'upload-' + crypto.randomUUID();
  const asset = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 18;
    canvas.height = 12;
    const context = canvas.getContext('2d');
    context.fillStyle = '#234f47';
    context.fillRect(0, 0, canvas.width, canvas.height);
    return canvas.toDataURL('image/png').split(',')[1];
  });
  const embedded = structuredClone(template);
  embedded.images[assetKey] = asset;
  embedded.imageNames[assetKey] = 'Field verification image';
  const index = embedded.tables[sourceId].columns.findIndex(column => column.id === photoField);
  embedded.tables[sourceId].rows[0][index] = assetKey;
  const imported = importReportPages(template, embedded, new Set([0]), 1);
  assert.equal(imported.images[assetKey], asset);
  await page.locator('#open-file').setInputFiles({name: 'embedded.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(embedded))});
  await paper.locator('[data-item="' + image.id + '"] image[href^="data:image/png"]').waitFor({state: 'attached'});
  await button('Place image').click();
  await button('Details for Field verification image').click();
  const library = page.getByRole('dialog', {name: 'Place image', exact: true});
  assert.equal(await library.getByLabel('Image key', {exact: true}).inputValue(), assetKey);
  assert.equal(await button('Remove unused').isDisabled(), true);

  await mkdir(output, {recursive: true});
  await writeFile(join(output, 'site-photography.pdf'), visual);
  await writeFile(join(output, 'site-photography.folio.json'), edited);
  await writeFile(join(output, 'site-photography.data.json'), JSON.stringify(data(rows), null, 2));
  assert.deepEqual(errors, []);
  console.log('Record photos verified through the image library, live crop, PDF raster dimensions, asset import, preflight and exact MCP export.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
