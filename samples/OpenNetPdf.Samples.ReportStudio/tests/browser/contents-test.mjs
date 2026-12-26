import assert from 'node:assert/strict';
import {mkdtemp, mkdir, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-contents-'));
const client = new Client({name: 'folio-contents-test', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const frame = {x: 36, y: 112, width: 360, height: 150};
const title = name => ({kind: 'text', name, ...frame, y: 44, height: 56, parts: [name], font: 'serif', size: 32});
const pageSize = {width: 432, height: 330};
const rows = Array.from({length: 7}, (_, index) => ({dock: 'Pier ' + (index + 1)}));
const design = {
  title: 'Port report',
  firstPageNumber: 11,
  inputs: [
    {mode: 'values', key: 'review', name: 'Review', fields: [{key: 'season', label: 'Season', sample: 'Spring'}]},
    {mode: 'dataset', key: 'register', name: 'Register rows', paginate: true,
      fields: [{key: 'dock', label: 'Dock'}], sample: rows}
  ],
  pages: [
    {...pageSize, name: 'Front matter', bookmark: 1, layers: [title('Contents'),
      {kind: 'contents', name: 'Contents frame', ...frame}]},
    {...pageSize, name: 'Register', bookmark: 1, layers: [title('Register'),
      {kind: 'table', name: 'Dock register', ...frame, height: 83, input: 'register'}]},
    {...pageSize, name: 'Spring annex', bookmark: 2,
      showWhen: {input: 'review', field: 'season', operator: 'equals', value: 'Spring'}, layers: [title('Spring annex')]},
    {...pageSize, name: 'Summary', bookmark: 1, layers: [title('Report summary')]}
  ]
};

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  const authored = await call('folio_author_template', {design, output: 'ports.folio.json'});
  const inspected = await call('folio_inspect_design', {design: authored.template});
  assert.equal(inspected.firstPageNumber, 11);
  assert.deepEqual(inspected.pages.map(page => page.bookmark), [1, 1, 2, 1]);
  assert.equal(inspected.pages[0].layers[1].contents.maxLevel, 3);
  const path = join(folder, authored.template);
  const model = JSON.parse(await readFile(path, 'utf8'));
  assert.deepEqual(model.pages[0].items[1].commands, []);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper');
  async function number(name, value) {
    const control = page.getByRole('spinbutton', {name, exact: true});
    await control.fill(value);
    await control.press('Tab');
  }
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const readPdf = bytes => page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const pdf = await loader.promise;
      const first = await pdf.getPage(1);
      const annotations = await first.getAnnotations();
      const links = await Promise.all(annotations.map(async ({dest}) => {
        const destination = typeof dest === 'string' ? await pdf.getDestination(dest) : dest;
        return pdf.getPageIndex(destination[0]);
      }));
      return {labels: await pdf.getPageLabels(), links,
        text: (await first.getTextContent()).items.map(item => item.str).join(' ').trim()};
    } finally {
      await loader.destroy();
    }
  }, bytes.toString('base64'));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(path);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const entry = name => canvas.getByText(name, {exact: true});
  await entry('Spring annex').waitFor();
  await entry('15').waitFor();
  assert.equal(await entry('Front matter').count(), 0);
  await button('Preview links').click();
  await canvas.getByRole('link', {name: 'Go to Summary'}).click();
  await entry('Report summary').waitFor();
  await button('Preview links').click();
  const rename = page.getByRole('textbox', {name: 'Page name', exact: true});
  await rename.fill('Closing summary');
  await rename.press('Tab');
  await button('Move up').click();
  await button('Outline').click();
  await button('Front matter').click();
  assert.match((await canvas.locator('text').allTextContents()).join(' '), /Closing summary 14 Spring annex 15/);
  await button('Undo').click();
  await button('Front matter').click();
  assert.match((await canvas.locator('text').allTextContents()).join(' '), /Spring annex 14 Closing summary 15/);

  await button('Insert table of contents').click();
  await page.getByRole('combobox', {name: 'Include bookmark levels', exact: true}).selectOption('1');
  assert.equal(await entry('Spring annex').count(), 1, 'The added frame skips subsection bookmarks');
  await button('Undo').click();
  await button('Undo').click();
  await button('Layers').click();
  await button('Contents frame').click();
  await number('Contents height (pt)', '24');
  await page.getByText('2 contents entries overset.', {exact: false}).waitFor();
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Overset text'}).getByRole('button', {name: /2 contents entries overset/}).click();
  await button('Undo').click();
  await entry('Spring annex').waitFor();
  assert.equal(await entry('15').count(), 1);

  const spring = await readPdf(await download('Export PDF'));
  assert.deepEqual(spring.labels, ['11','12','13','14','15']);
  assert.deepEqual(spring.links, [1,3,4]);
  assert.match(spring.text, /Register\s+12\s+Spring annex\s+14\s+Closing summary\s+15/);

  const portable = await download('Save project');
  const edited = JSON.parse(portable.toString());
  assert.equal(edited.pages[0].items.filter(item => item.contents).length, 1);
  assert.deepEqual(edited.pages[0].items.find(item => item.contents).commands, []);
  const data = {values: {review: {season: 'Autumn'}}, datasets: {register: rows}};
  await button('Template data').click();
  await page.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(data));
  await button('Proof with data').click();
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  await proof.locator('canvas').waitFor();
  await proof.getByRole('navigation', {name: 'Proof pages'}).getByRole('button', {name: '14 Closing summary'}).waitFor();
  await button('Find in proof').click();
  const query = proof.getByRole('searchbox', {name: 'Find PDF text'});
  await query.fill('Spring annex');
  await proof.locator('#proof-find-count').getByText('No matches', {exact: true}).waitFor();
  await query.fill('Closing summary');
  await proof.locator('#proof-find-count').getByText('1 of 1', {exact: true}).waitFor();
  await proof.locator('.proof-match').first().waitFor();
  await button('Close proof find').click();
  await mkdir(output, {recursive: true});
  await proof.screenshot({path: join(output, 'folio-contents-proof.png')});
  await proof.getByRole('link', {name: 'Go to Closing summary', exact: true}).click();
  await proof.locator('#proof-viewport[data-page="4"] canvas').waitFor();
  await button('Back to link').click();
  await proof.locator('#proof-viewport[data-page="1"] canvas').waitFor();
  const trial = await download('Download PDF');
  const autumn = await readPdf(trial);
  assert.deepEqual(autumn.labels, ['11','12','13','14']);
  assert.deepEqual(autumn.links, [1,3]);
  assert.match(autumn.text, /Register\s+12\s+Closing summary\s+14/);
  assert.doesNotMatch(autumn.text, /Spring annex/);
  await writeFile(join(folder, 'edited.folio.json'), portable);
  await writeFile(join(folder, 'data.json'), JSON.stringify(data));
  await call('folio_render_report', {template: 'edited.folio.json', data: 'data.json', output: 'trial.pdf'});
  assert.deepEqual(await readFile(join(folder, 'trial.pdf')), trial);
  assert.deepEqual(faults, []);
  console.log('Contents verified in the editor, native links and page labels, conditional pagination, and MCP.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
