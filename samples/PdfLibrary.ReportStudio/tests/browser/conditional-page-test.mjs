import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';
import {validVisibilityRule} from '../../wwwroot/layer-visibility.js';
import {importReportPages} from '../../wwwroot/page-import.js';
import {newItem} from '../../wwwroot/scene.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-conditional-page-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const heading = title => ({kind: 'text', name: title, x: 36, y: 35, width: 360, height: 48,
  font: 'serif', size: 28, parts: [title]});
const table = height => ({kind: 'table', name: 'Ledger', x: 36, y: 102, width: 360, height, input: 'ledger'});
const photo = (name, asset) => ({kind: 'image', name, asset, x: 36, y: 284, width: 128, height: 72});
const rows = ['East Quay', 'North Wharf', 'West Basin'].map((name, index) => ({name, loads: index + 5}));
const edition = {input: 'options', field: 'appendix', operator: 'equals', value: 'include'};
const size = {width: 432, height: 396};
const design = {
  title: 'Harbor ledger',
  inputs: [
    {key: 'options', mode: 'values', name: 'Report options',
      fields: [{key: 'appendix', label: 'Appendix edition', sample: 'include'}]},
    {key: 'ledger', mode: 'dataset', name: 'Vessel ledger',
      fields: [{key: 'name', label: 'Terminal'}, {key: 'loads', label: 'Loads'}], sample: rows}
  ],
  pages: [
    {...size, name: 'Cover', layers: [heading('Harbor ledger')]},
    {...size, name: 'Optional appendix', showWhen: edition, layers: [heading('Appendix detail'), table(45), photo('Appendix photo', 'solar')]},
    {...size, name: 'Audit register', layers: [heading('Audit register'), table(170), photo('Register photo', 'wind')]}
  ]
};
const shortData = {values: {options: {appendix: null}}, datasets: {ledger: rows}};

try {
  const {template, sample} = await authorTemplate(design);
  const [cover, appendix, register] = template.pages;
  const sourceId = template.templateInputs.find(input => input.key === 'options').tableId;
  assert.equal(appendix.visibilityRule.tableId, sourceId);
  assert.equal(validVisibilityRule(appendix.visibilityRule), true);
  assert.equal(validVisibilityRule(null), false);
  assert.equal(validVisibilityRule({operator: 'filled'}), false);
  assert.equal(validVisibilityRule({...appendix.visibilityRule, operator: 'invalid', value: undefined}), false);
  for (const owner of template.pages) owner.bookmark = 1;
  cover.items.push({...newItem('link', 'Appendix link', []),
    link: {x: 36, y: 35, width: 360, height: 48, target: appendix.id}});
  const masterId = crypto.randomUUID();
  const folio = {...newItem('text', 'Folio', [{op: 'text', values: [1, 36, 19, 10, 150], text: 'Folio'}]),
    pageField: {kind: 'folio', alignment: 'left', prefix: 'Folio ', suffix: ''}};
  template.masters = [{id: masterId, name: 'Ledger master', ...size, items: [folio]}];
  for (const owner of [cover, appendix, register]) owner.masterId = masterId;

  const imported = importReportPages({...structuredClone(template), paragraphStyles: []}, template, new Set([1]), 3);
  const importedRule = imported.pages[3].visibilityRule;
  assert.notEqual(importedRule.tableId, sourceId);
  assert.equal(imported.tables[importedRule.tableId].rows[0][1], 'include');

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  const inspectPdf = bytes => page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const pdf = await loader.promise;
      const pages = [];
      for (let number = 1; number <= pdf.numPages; number++) {
        const sheet = await pdf.getPage(number);
        pages.push((await sheet.getTextContent()).items.map(item => item.str).join(' '));
      }
      const links = (await (await pdf.getPage(1)).getAnnotations()).filter(item => item.subtype === 'Link');
      return {pages, links: links.length, outline: (await pdf.getOutline()).map(item => item.title)};
    } finally { await loader.destroy(); }
  }, bytes.toString('base64'));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'ledger.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await button('2 · Optional appendix').click();
  const conditional = page.getByRole('region', {name: 'Conditional page'});
  await conditional.getByLabel('Condition').selectOption('filled');
  await conditional.getByRole('button', {name: 'Apply rule'}).click();
  await conditional.getByText('Condition met with current data.').waitFor();
  const saved = await download('Save project');
  const portable = JSON.parse(saved.toString());
  assert.equal(portable.pages[1].visibilityRule.operator, 'filled');
  assert.equal(portable.pages[0].items.find(item => item.link).link.target, appendix.id);

  await button('Template data').click();
  const data = page.getByRole('dialog', {name: 'Template data'});
  await data.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(shortData));
  await button('Proof with data').click();
  await proof.locator('#proof-viewport[data-page="2"] canvas').waitFor();
  assert.equal(await proof.getByRole('navigation').getByRole('button', {name: '2 Audit register'}).getAttribute('aria-current'), 'true');
  const short = await download('Download PDF');
  const limited = await inspectPdf(short);
  assert.equal(limited.links, 0);
  assert.deepEqual(limited.outline, ['Cover', 'Audit register']);
  assert.match(limited.pages[0], /Folio 1 of 2/);
  assert.match(limited.pages[1], /Folio 2 of 2/);
  for (const {name} of rows) assert.ok(limited.pages[1].includes(name));
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-conditional-page-proof.png')});
  await proof.press('Escape');
  await data.getByRole('button', {name: 'Close template data'}).click();
  assert.deepEqual(await download('Save project'), saved);
  await button('Template data').click();
  await data.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(shortData));
  await data.getByRole('button', {name: 'Apply data'}).click();
  await page.getByRole('button', {name: /Optional appendix Excluded by data/}).waitFor();
  await conditional.getByText('Page excluded by current data.').waitFor();
  assert.deepEqual(await download('Export PDF'), short);
  await button('Print proof').click();
  await proof.locator('#proof-viewport[data-page="2"] canvas').waitFor();
  await proof.getByRole('button', {name: 'Photo resolution'}).click();
  const resolution = page.getByRole('dialog', {name: 'Photo resolution'});
  const locate = resolution.getByRole('button', {name: 'Locate Wind turbines on page 2'});
  await locate.waitFor();
  assert.equal(await resolution.getByRole('button', {name: /Locate Solar farm/}).count(), 0);
  await locate.click();
  await proof.waitFor({state: 'hidden'});
  await page.getByLabel('Layer name', {exact: true}).waitFor();
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'Register photo');

  const automated = join(folder, 'short.pdf');
  await renderPdf(portable, shortData, automated);
  assert.deepEqual(await readFile(automated), short);
  const completePath = join(folder, 'complete.pdf');
  await renderPdf(portable, sample, completePath);
  const complete = await inspectPdf(await readFile(completePath));
  assert.deepEqual(complete.outline, ['Cover', 'Optional appendix', 'Audit register']);
  assert.equal(complete.links, 1);
  assert.match(complete.pages[1], /Appendix detail/);
  assert.match(complete.pages[2], /Folio 3 of 3/);
  await assert.rejects(renderPdf({...portable, pages: [portable.pages[1]]}, shortData, join(folder, 'empty.pdf')),
    /excludes every page/);
  assert.deepEqual(errors, []);
  console.log('Conditional pages verified: visual and automated rules, optional table flow, folios, bookmarks, links, page import, and empty-report validation.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
