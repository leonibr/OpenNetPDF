import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-baseline-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const client = new Client({name: 'folio-baseline-grid-test', version: '1.0.0'});
const width = 432;
const height = 338;
const frame = {width: 140, size: 10, leading: 12, alignToBaselineGrid: true};
const story = (name, y, height) => ({kind: 'story', name, x: 52, y, height, ...frame, story: 'news'});
const design = {
  title: 'Baseline proof',
  masters: [{key: 'body', name: 'Editorial master', width, height, baselineGrid: {step: 14, offset: 5}}],
  stories: [{key: 'news', text: 'News first\nNews continued'}],
  pages: [{
    name: 'Editorial', width, height, master: 'body', margins: {top: 50, left: 40, right: 40, bottom: 40},
    layers: [
      {kind: 'text', name: 'Left body', x: 52, y: 65, height: 130, ...frame,
        parts: ['Left one\nLeft two café\nLeft three']},
      {kind: 'text', name: 'Right body', x: 234, y: 66, height: 130, ...frame, font: 'serif', size: 11,
        parts: ['Right one\nRight two\nRight three']},
      story('Story start', 180, 24)
    ]
  }, {
    name: 'Continuation', width, height, master: 'body', margins: {top: 46, left: 40, right: 40, bottom: 40},
    baselineGrid: {step: 16, offset: 3}, layers: [story('Story end', 72, 70)]
  }]
};

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder, STUDIO_URL: url}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  const authored = await call('folio_author_template', {design, output: 'baseline.folio.json'});
  const inspected = await call('folio_inspect_design', {design: authored.template});
  assert.deepEqual(inspected.masters[0].baselineGrid, {step: 14, offset: 5});
  assert.deepEqual(inspected.pages[1].baselineGrid, {step: 16, offset: 3});
  assert.equal(inspected.pages[0].layers[0].textFrame.alignToBaselineGrid, true);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  const guides = paper.locator('.baseline-grid-guides');
  const options = page.getByRole('region', {name: 'Baseline grid', exact: true});
  async function baseline(text) {
    const node = paper.locator('text').filter({hasText: text});
    return node.evaluate(element => {
      const toScreen = element.getScreenCTM();
      const toPage = element.closest('#paper > svg').getScreenCTM().inverse();
      const origin = new DOMPoint(0, Number(element.getAttribute('y')));
      return origin.matrixTransform(toScreen).matrixTransform(toPage).y;
    });
  }
  async function onGrid(line, origin, step) {
    const y = await baseline(line);
    const row = (y - origin) / step;
    assert.ok(Math.abs(row - Math.round(row)) < .0001, line + ' at ' + y);
    return y;
  }
  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(join(folder, authored.template));
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Layout guides').click();
  assert.equal(await guides.getAttribute('data-inherited'), 'true');
  const left = await onGrid('Left one', 55, 14);
  assert.ok(Math.abs(left - await onGrid('Right one', 55, 14)) < .0001);
  assert.ok(Math.abs(await onGrid('Left two', 55, 14) - left - 14) < .0001);
  assert.ok(Math.abs(await onGrid('Right two', 55, 14) - left - 14) < .0001);
  await onGrid('News first', 55, 14);
  assert.equal(await paper.getByText('News continued', {exact: true}).count(), 0);

  await options.getByRole('combobox', {name: 'Text baselines'}).selectOption('off');
  await guides.waitFor({state: 'detached'});
  assert.ok(Math.abs(await baseline('Left one') - left) > .01);
  await button('Undo').click();
  await onGrid('Left one', 55, 14);

  await paper.getByText('Left one', {exact: true}).click();
  const alignment = page.getByRole('checkbox', {name: 'Align to baseline grid', exact: true});
  assert.equal(await alignment.isChecked(), true);
  await alignment.uncheck();
  assert.ok(Math.abs(await baseline('Left one') - left) > .01);
  await alignment.check();
  await onGrid('Left one', 55, 14);
  await button('1 · Editorial').click();

  await button('Edit master').click();
  const spacing = options.getByRole('spinbutton', {name: 'Baseline spacing (pt)'});
  await spacing.fill('16');
  await spacing.press('Tab');
  await button('Back to page').click();
  const finalLeft = await onGrid('Left one', 55, 16);
  await button('2 · Continuation').click();
  assert.equal(await guides.getAttribute('data-inherited'), 'false');
  const finalStory = await onGrid('News continued', 49, 16);

  const saved = await download('Save project');
  const pdf = await download('Export PDF');
  await button('Layout guides').click();
  await guides.waitFor({state: 'detached'});
  assert.deepEqual(await download('Export PDF'), pdf);
  await page.locator('#open-file').setInputFiles({name: 'edited.folio.json', mimeType: 'application/json', buffer: saved});
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.ok(Math.abs(await onGrid('Left one', 55, 16) - finalLeft) < .0001);

  const native = await page.evaluate(async (encoded) => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const doc = await loader.promise;
      const pages = [];
      for (let index = 1; index <= doc.numPages; index++) {
        const sheet = await doc.getPage(index);
        const {items} = await sheet.getTextContent();
        pages.push(items.map(item => [item.str, sheet.view[3] - item.transform[5]]));
      }
      return pages;
    } finally { await loader.destroy(); }
  }, pdf.toString('base64'));
  assert.ok(Math.abs(native[0].find(([line]) => line === 'Left one')?.[1] - finalLeft) < .001);
  assert.ok(Math.abs(native[1].find(([line]) => line === 'News continued')?.[1] - finalStory) < .001);
  await writeFile(join(folder, 'edited.folio.json'), saved);
  await writeFile(join(folder, 'values.json'), '{}');
  await call('folio_render_report', {template: 'edited.folio.json', data: 'values.json', output: 'baseline.pdf'});
  assert.deepEqual(await readFile(join(folder, 'baseline.pdf')), pdf);
  await mkdir(output, {recursive: true});
  await writeFile(join(output, 'folio-baseline-grid.pdf'), pdf);
  await button('Layout guides').click();
  await page.screenshot({path: join(output, 'folio-baseline-grid.png')});
  assert.deepEqual(errors, []);
  console.log('Baseline grid verified across fonts, linked stories, master inheritance, page overrides, and identical editor and MCP PDFs.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
