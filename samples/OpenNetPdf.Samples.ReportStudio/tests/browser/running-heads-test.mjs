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
const folder = await mkdtemp(join(tmpdir(), 'folio-running-heads-'));
const client = new Client({name: 'folio-running-heads-test', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const size = {width: 432, height: 330};
const pageSettings = {...size, master: 'running', margins: {top: 54, right: 36, bottom: 48, left: 36}};
const rows = Array.from({length: 7}, (_, index) => ({dock: 'Pier ' + (index + 1)}));
const heading = name => ({kind: 'text', name, x: 36, y: 64, width: 360, height: 45, size: 26, font: 'serif', parts: [name]});
const field = (field, name, x, y, align, prefix) =>
  ({kind: 'page-field', field, name, x, y, align, prefix, size: 11, color: '#174f56'});
const design = {
  title: 'Harbor operations',
  firstPageNumber: 9,
  masters: [{key: 'running', name: 'Publication furniture', ...size, under: [
    {kind: 'rectangle', name: 'Header rule', x: 36, y: 43, width: 360, height: 1, color: '#174f56'}
  ], over: [
    field('chapter-title', 'Chapter header', 36, 32, 'left', 'Chapter '),
    field('section-title', 'Section header', 396, 32, 'right', 'Section '),
    field('section-folio', 'Local folio', 36, 309, 'left', 'Section page '),
    field('folio', 'Printed folio', 396, 309, 'right', 'Folio ')
  ]}],
  inputs: [
    {mode: 'values', key: 'edition', name: 'Edition', fields: [{key: 'season', label: 'Season', sample: 'Spring'}]},
    {mode: 'dataset', key: 'register', name: 'Dock register', paginate: true,
      fields: [{key: 'dock', label: 'Dock'}], sample: rows}
  ],
  pages: [
    {...pageSettings, name: 'Cover notes', layers: [heading('Front matter')]},
    {...pageSettings, name: 'Operations', bookmark: 1, layers: [heading('Operations register'),
      {kind: 'table', name: 'Dock register', x: 36, y: 121, width: 360, height: 82, input: 'register'}]},
    {...pageSettings, name: 'Spring annex', bookmark: 2, layers: [heading('Seasonal appendix')],
      showWhen: {input: 'edition', field: 'season', operator: 'equals', value: 'Spring'}},
    {...pageSettings, name: 'Notes', layers: [heading('Operating notes')]},
    {...pageSettings, name: 'Outlook', bookmark: 1, layers: [heading('Outlook summary')]},
    {...pageSettings, name: 'Outlook detail', layers: [heading('Planning details')]}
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
  const authored = await call('folio_author_template', {design, output: 'harbor.folio.json'});
  const inspected = await call('folio_inspect_design', {design: authored.template});
  const [master] = inspected.masters;
  assert.equal(master.name, 'Publication furniture');
  assert.ok(inspected.pages.every(page => page.masterId === master.id));
  assert.equal(master.layers[0].masterLayer, 'under');
  assert.equal(master.layers[2].pageField.kind, 'section-title');

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper');
  const entry = name => canvas.getByText(name, {exact: true});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function pagesOf(pdf) {
    return page.evaluate(async encoded => {
      const pdfjs = await import('/proof-runtime/pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
      const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
      try {
        const doc = await loader.promise;
        const pages = [];
        for (let index = 1; index <= doc.numPages; index++) {
          const sheet = await doc.getPage(index);
          const {items} = await sheet.getTextContent();
          pages.push(items.map(item => item.str).join(' ').replace(/\s+/g, ' ').trim());
        }
        return pages;
      } finally { await loader.destroy(); }
    }, pdf.toString('base64'));
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(join(folder, authored.template));
  await page.getByText('Project opened', {exact: true}).waitFor();
  await entry('Folio 9 of 15').waitFor();
  assert.doesNotMatch(await canvas.textContent(), /Chapter |Section /);
  await button('4 · Notes').click();
  await entry('Chapter Operations').waitFor();
  await entry('Section Spring annex').waitFor();
  await entry('Section page 2 of 2').waitFor();
  await entry('Folio 13 of 15').waitFor();
  assert.equal(await canvas.locator('.master-layer').count(), 2);
  await page.getByRole('combobox', {name: 'Bookmark level', exact: true}).selectOption('2');
  await entry('Section Notes').waitFor();
  await entry('Section page 1 of 1').waitFor();
  await button('Undo').click();
  await entry('Section Spring annex').waitFor();

  await button('Edit master').click();
  await button('Layers').click();
  await button('Chapter header').click();
  const prefix = page.getByRole('textbox', {name: 'Prefix', exact: true});
  await prefix.fill('Division ');
  await prefix.press('Tab');
  await button('Back to page').click();
  await entry('Division Operations').waitFor();
  const springPdf = await download('Export PDF');
  const spring = await pagesOf(springPdf);
  assert.equal(spring.length, 7);
  assert.doesNotMatch(spring[0], /Division |Section /);
  assert.match(spring[1], /Division Operations Section Operations Section page 1 of 2 Folio 10 of 15/);
  assert.match(spring[2], /Division Operations Section Operations Section page 2 of 2 Folio 11 of 15/);
  assert.match(spring[3], /Division Operations Section Spring annex Section page 1 of 2 Folio 12 of 15/);
  assert.match(spring[6], /Division Outlook Section Outlook Section page 2 of 2 Folio 15 of 15/);

  const saved = await download('Save project');
  const replacement = {values: {edition: {season: 'Autumn'}}, datasets: {register: rows}};
  await button('Template data').click();
  await page.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(replacement));
  await button('Proof with data').click();
  await proof.locator('canvas').waitFor();
  const visual = await download('Download PDF');
  const autumn = await pagesOf(visual);
  assert.equal(autumn.length, 6);
  assert.match(autumn[1], /Division Operations Section Operations Section page 1 of 3 Folio 10 of 14/);
  assert.match(autumn[2], /Division Operations Section Operations Section page 2 of 3 Folio 11 of 14/);
  assert.match(autumn[3], /Division Operations Section Operations Section page 3 of 3 Folio 12 of 14/);
  assert.match(autumn[4], /Division Outlook Section Outlook Section page 1 of 2 Folio 13 of 14/);
  assert.doesNotMatch(autumn.join(' '), /Spring annex/);
  await writeFile(join(folder, 'edited.folio.json'), saved);
  await writeFile(join(folder, 'replacement.json'), JSON.stringify(replacement));
  await call('folio_render_report', {template: 'edited.folio.json', data: 'replacement.json', output: 'autumn.pdf'});
  assert.deepEqual(await readFile(join(folder, 'autumn.pdf')), visual);
  await proof.press('Escape');
  await button('Apply data').click();
  await entry('Section Operations').waitFor();
  await entry('Section page 3 of 3').waitFor();
  await entry('Folio 12 of 14').waitFor();
  assert.deepEqual(await download('Export PDF'), visual);
  await mkdir(output, {recursive: true});
  await writeFile(join(output, 'folio-running-heads.pdf'), visual);
  assert.deepEqual(faults, []);
  console.log('Running page fields verified across a reusable MCP master, section edits, conditional pages, and generated continuations.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
