import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-named-values-'));

try {
  const page = await browser.newPage({viewport: {width: 1400, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Template data'});
  const canvas = page.locator('#paper');
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  await page.goto(baseUrl);
  await canvas.getByText('The Grid', {exact: true}).first().waitFor();
  await button('New').click();
  await page.getByRole('textbox', {name: 'Report title'}).fill('Renewal briefing');
  await button('Create report').click();
  await page.getByRole('status').filter({hasText: 'New report created'}).waitFor();
  await button('Template data').click();
  await button('New named values').click();
  const form = dialog.getByRole('form', {name: 'New named values'});
  const names = form.getByRole('textbox', {name: 'Value name'});
  const samples = form.getByRole('textbox', {name: 'Sample value'});
  const groupName = form.getByRole('textbox', {name: 'Group name'});
  assert.equal(await groupName.evaluate(control => control === document.activeElement), true);
  await groupName.fill('Report details');
  await names.first().fill('Heading');
  await samples.first().fill('Annual renewal');
  await button('Add value').click();
  await names.nth(1).fill('Heading');
  await samples.nth(1).fill('Winter');
  await button('Create group').click();
  await dialog.getByRole('status').filter({hasText: 'different name'}).waitFor();
  await names.nth(1).fill('Season');
  await button('Create group').click();
  const shape = dialog.getByRole('combobox', {name: 'Data shape'});
  await shape.selectOption('dataset');
  await dialog.getByRole('textbox', {name: 'Row key'}).waitFor();
  await shape.selectOption('values');
  await dialog.getByRole('textbox', {name: 'Row key'}).waitFor({state: 'detached'});
  await button('Use sample data').click();
  assert.deepEqual(JSON.parse(await dialog.getByRole('textbox', {name: 'Data JSON'}).inputValue()),
    {values: {reportDetails: {heading: 'Annual renewal', season: 'Winter'}}});
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-named-values.png')});

  await button('Place Heading from Report details as text').focus();
  await page.keyboard.press('Enter');
  await dialog.waitFor({state: 'hidden'});
  await canvas.getByText('Annual renewal', {exact: true}).waitFor();
  const template = JSON.parse((await download('Save project')).toString());
  assert.equal(template.pages[0].items.length, 1);
  assert.equal(template.pages[0].items[0].textBlock.dataText.source, '{{1}}');
  assert.equal(template.templateInputs[0].tableId, template.pages[0].items[0].textBlock.dataText.fields[0].tableId);

  await button('Undo').click();
  assert.equal(await canvas.getByText('Annual renewal', {exact: true}).count(), 0);
  const reverted = JSON.parse((await download('Save project')).toString());
  assert.deepEqual(reverted.tables, {});
  assert.equal(reverted.templateInputs, undefined);
  await button('Redo').click();
  await canvas.getByText('Annual renewal', {exact: true}).waitFor();

  const data = {values: {reportDetails: {heading: 'Partner renewal', season: 'Summer'}}};
  await button('Template data').click();
  await dialog.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(data));
  await button('Apply data').click();
  await canvas.getByText('Partner renewal', {exact: true}).waitFor();
  const pdf = await download('Export PDF');
  const pdfText = await page.evaluate(async data => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: new Uint8Array(data), wasmUrl: runtime + 'wasm/',
      isEvalSupported: false, enableXfa: false});
    try {
      const document = await loader.promise;
      const firstPage = await document.getPage(1);
      const {items} = await firstPage.getTextContent();
      return items.map(item => item.str).filter(Boolean).join(' ');
    } finally { await loader.destroy(); }
  }, [...pdf]);
  assert.equal(pdfText, 'Partner renewal');
  const automated = join(folder, 'automated.pdf');
  await renderPdf(template, data, automated);
  assert.deepEqual(await readFile(automated), pdf);
  assert.deepEqual(errors, []);
  console.log('Named values verified from a blank report through keyboard placement, undo/redo, data replacement, and byte-identical automated PDF export.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
