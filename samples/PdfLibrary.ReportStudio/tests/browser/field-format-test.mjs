import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-field-formats-'));
const field = (field, format) => ({input: 'briefing', field, format});
const design = {
  title: 'Quarterly operating brief',
  inputs: [{mode: 'values', key: 'briefing', name: 'Operating results', fields: [
    {key: 'amount', label: 'Gross revenue', sample: '1276845.025'},
    {key: 'rate', label: 'Growth fraction', sample: '0.0735'},
    {key: 'end', label: 'Closing date', sample: '2024-02-29'},
    {key: 'orders', label: 'Orders', sample: '8040'}
  ]}],
  pages: [{name: 'Highlights', layers: [
    {kind: 'text', name: 'Heading', x: 48, y: 39, width: 516, height: 62, font: 'serif', size: 30,
      parts: ['Quarterly operating brief']},
    {kind: 'rectangle', name: 'Divider', x: 48, y: 101, width: 516, height: 1, color: '#257564'},
    {kind: 'text', name: 'Closing date', x: 48, y: 124, width: 516, height: 50, size: 14,
      parts: ['Period ended ', field('end', {kind: 'date', locale: 'en-GB', style: 'long'})]},
    {kind: 'text', name: 'Revenue', x: 48, y: 200, width: 516, height: 115, size: 22, font: 'serif',
      parts: ['Gross revenue\n', field('amount', {kind: 'currency', currency: 'USD'})]},
    {kind: 'text', name: 'Growth', x: 48, y: 332, width: 516, height: 85, size: 18,
      parts: ['Year-on-year growth   ', field('rate', {kind: 'percent', decimals: 1})]},
    {kind: 'text', name: 'Orders', x: 48, y: 423, width: 516, height: 80, size: 18,
      parts: ['Completed orders   ', field('orders', {kind: 'decimal', decimals: 0})]}
  ]}]
};
const changed = {values: {briefing: {amount: '9007199254740993.25', rate: '0.1265', end: '2025-03-06', orders: 10901}}};

try {
  const {template, sample} = await authorTemplate(design);
  assert.equal(sample.values.briefing.amount, '1276845.025');
  const page = await browser.newPage({viewport: {width: 1440, height: 960}, timezoneId: 'America/Los_Angeles'});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper');
  const editor = page.getByRole('dialog', {name: 'Edit data field'});
  const templateData = page.getByRole('dialog', {name: 'Template data'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function bind(values) {
    await button('Template data').click();
    await templateData.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(values));
    await button('Apply data').click();
    await templateData.waitFor({state: 'hidden'});
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'briefing.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await canvas.getByText('USD 1,276,845.03', {exact: true}).waitFor();
  await canvas.getByText('Period ended 29 February 2024', {exact: true}).waitFor();
  await canvas.getByText(/Completed orders\s+8,040/).waitFor();
  await canvas.getByText(/Year-on-year growth\s+7.4%/).waitFor();

  await canvas.getByText('USD 1,276,845.03', {exact: true}).click();
  await button('Edit field 1').click();
  assert.equal(await editor.getByRole('combobox', {name: 'Display format'}).inputValue(), 'currency');
  await editor.getByRole('combobox', {name: 'Locale'}).selectOption('de-DE');
  await editor.getByRole('combobox', {name: 'Currency'}).selectOption('EUR');
  await editor.getByRole('status').filter({hasText: '1.276.845,03 EUR'}).waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-live-field-format.png')});
  await button('Apply field').click();
  await canvas.getByText('1.276.845,03 EUR', {exact: true}).waitFor();
  const modified = await download('Save project');
  const portable = JSON.parse(modified.toString());
  const {amount} = changed.values.briefing;

  await bind(changed);
  await canvas.getByText('9.007.199.254.740.993,25 EUR', {exact: true}).waitFor();
  await canvas.getByText('Period ended 6 March 2025', {exact: true}).waitFor();
  await canvas.getByText(/Year-on-year growth\s+12.7%/).waitFor();
  const sheet = JSON.parse((await download('Save project')).toString());
  assert.equal(Object.values(sheet.tables)[0].rows[0][1], amount);
  assert.equal(Object.values(sheet.tables)[0].rows[0][3], '2025-03-06');

  const pdf = await download('Export PDF');
  const extracted = await page.evaluate(async bytes => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: new Uint8Array(bytes), wasmUrl: runtime + 'wasm/',
      isEvalSupported: false, enableXfa: false});
    try {
      const report = await loader.promise;
      const first = await report.getPage(1);
      const {items} = await first.getTextContent();
      return items.map(item => item.str).join(' ');
    } finally { await loader.destroy(); }
  }, [...pdf]);
  assert.match(extracted, /9\.007\.199\.254\.740\.993,25 EUR/);
  assert.match(extracted, /Period ended 6 March 2025/);

  const automated = join(folder, 'automated.pdf');
  await renderPdf(portable, changed, automated);
  assert.deepEqual(await readFile(automated), pdf);
  await writeFile(join(output, 'folio-live-field-format.pdf'), pdf);
  await writeFile(join(output, 'folio-live-field-format.folio.json'), modified);
  await writeFile(join(output, 'folio-live-field-format.data.json'), JSON.stringify(changed, null, 2));

  const invalid = structuredClone(changed);
  invalid.values.briefing.end = '2025-02-29';
  await bind(invalid);
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /calendar date in YYYY-MM-DD/}).waitFor();
  await assert.rejects(renderPdf(portable, invalid, join(folder, 'invalid.pdf')), /calendar date in YYYY-MM-DD/);
  assert.deepEqual(errors, []);
  console.log('Live value formats verified: visual editing, locale, precise decimals, calendar validation, raw data, and identical native PDFs.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
