import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {draftTemplate} from '../../template-design.mjs';
import {inspectDesign} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const size = {width: 432, height: 338};
const draft = draftTemplate({
  title: 'Survey labels',
  inputs: [{mode: 'values', key: 'edition', name: 'Edition',
    fields: [{key: 'label', label: 'Default site', sample: 'Outer basin'}]}],
  pages: [{name: 'Reach A', ...size, layers: [
    {kind: 'rectangle', name: 'Site card', x: 45, y: 62, width: 155, height: 82, color: '#0d4d59'},
    {kind: 'text', name: 'Site label', x: 61, y: 84, width: 124, height: 33, size: 16, color: '#ffffff',
      parts: [{input: 'edition', field: 'label'}]}
  ]}, {name: 'Reach B', width: 480, height: 378, layers: []}]
});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  const slots = page.getByRole('region', {name: 'Placement text', exact: true});
  const localText = slots.getByRole('textbox', {name: 'Site label', exact: true});

  async function open(buffer) {
    await page.locator('#open-file').setInputFiles({name: 'survey-labels.folio.json', mimeType: 'application/json', buffer});
    await page.getByText('Project opened', {exact: true}).waitFor();
  }

  async function go(name) {
    await button('Pages').click();
    await button(name).click();
  }

  async function setLocal(value) {
    await localText.fill(value);
    await localText.press('Tab');
  }

  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  const prepared = await page.evaluate(async project => {
    const {prepareAuthoredTemplate} = await import('/studio.js');
    return prepareAuthoredTemplate(project);
  }, draft);
  await open(Buffer.from(JSON.stringify(prepared)));

  await button('Layers').click();
  await button('Site card').click();
  await button('Site label').click({modifiers: ['Shift']});
  await button('Create reusable graphic').click();
  await button('Edit shared graphic').click();
  const name = page.getByLabel('Graphic name', {exact: true});
  await name.fill('Survey card');
  await name.press('Tab');
  await button('Site label').click();
  await page.getByRole('checkbox', {name: 'Allow text overrides on placements'}).check();
  await button('Return to layout').click();
  await paper.getByText('Outer basin', {exact: true}).click();
  await setLocal('North reach');
  await paper.getByText('North reach', {exact: true}).waitFor();
  await go('2 · Reach B');
  await button('Graphic library').click();
  await button('Place Survey card').click();
  await paper.getByText('Outer basin', {exact: true}).waitFor();
  await setLocal('South reach');
  await paper.getByText('South reach', {exact: true}).waitFor();

  await setLocal('A long field label that must wrap beyond the height of this compact card');
  await button('Preflight').click();
  const review = page.getByRole('dialog', {name: 'Preflight', exact: true});
  await review.getByRole('button', {name: /Reach B.*Site label.*characters overset/}).click();
  await localText.waitFor();
  await setLocal('South reach');

  await go('1 · Reach A');
  await paper.getByText('North reach', {exact: true}).waitFor();
  await button('Template data').click();
  await page.getByRole('textbox', {name: 'Data JSON', exact: true})
    .fill(JSON.stringify({values: {edition: {label: 'Survey area'}}}));
  await button('Apply data').click();
  await paper.getByText('North reach', {exact: true}).click();
  await button('Use shared text for Site label').click();
  await paper.getByText('Survey area', {exact: true}).waitFor();
  await button('Undo').click();
  await paper.getByText('North reach', {exact: true}).waitFor();

  const saved = await download('Save project');
  const project = JSON.parse(saved);
  const inspection = inspectDesign(project);
  const key = inspection.graphics[0].layers.find(layer => layer.textSlotId).textSlotId;
  assert.equal(inspection.pages[0].layers[0].graphicText[key], 'North reach');
  assert.equal(inspection.pages[1].layers[0].graphicText[key], 'South reach');
  const pdf = await download('Export PDF');
  await open(saved);
  assert.deepEqual(await download('Export PDF'), pdf);
  const printed = await page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const task = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const report = await task.promise;
      const text = [];
      for (let index = 1; index <= report.numPages; index++) {
        const {items} = await (await report.getPage(index)).getTextContent();
        text.push(items.map(item => item.str).join(' '));
      }
      return text;
    } finally { await task.destroy(); }
  }, pdf.toString('base64'));
  assert.deepEqual(printed, ['North reach', 'South reach']);
  await go('2 · Reach B');
  await paper.getByText('South reach', {exact: true}).click();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-graphic-text-slots.png')});
  await writeFile(join(output, 'folio-graphic-text-slots.folio.json'), saved);
  await writeFile(join(output, 'folio-graphic-text-slots.pdf'), pdf);
  await button('Detach from graphic').click();
  await paper.getByText('South reach', {exact: true}).waitFor();
  assert.deepEqual(await download('Export PDF'), pdf);
  assert.deepEqual(errors, []);
  console.log('Graphic text overrides verified independent placement copy, shared defaults, overset preflight, reopen, detach, and native text.');
} finally {
  await browser.close();
}
