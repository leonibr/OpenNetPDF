import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-table-format-'));
const large = '9007199254740993.25';
const rows = [
  {account: 'Commercial', amount: large, margin: '0.1265', date: '2025-03-06'},
  {account: 'Residential', amount: '9007199254740992.75', margin: '0.0735', date: '2024-02-29'},
  {account: 'Write-off', amount: null, margin: null, date: null},
  {account: 'Excluded', amount: 'unknown', margin: '-1', date: 'invalid'},
  ...Array.from({length: 9}, (_, index) => ({
    account: 'District ' + (index + 1), amount: String(8040 + 50 * index), margin: '0.125', date: '2026-11-30'
  }))
];
const trial = {datasets: {ledger: rows}};
const design = {
  title: 'Recognized revenue',
  inputs: [{mode: 'dataset', key: 'ledger', name: 'Revenue by account', paginate: true,
    fields: [
      {key: 'account', label: 'Account'}, {key: 'amount', label: 'Revenue'},
      {key: 'margin', label: 'Margin', format: {kind: 'percent', locale: 'en-US', decimals: 1}},
      {key: 'date', label: 'Recognized', format: {kind: 'date', locale: 'en-GB', style: 'long'}}
    ],
    sample: rows.slice(0, 2),
    printView: {sort: {field: 'amount', kind: 'number', direction: 'descending'}}}],
  pages: [{name: 'Revenue review', layers: [
    {kind: 'text', name: 'Heading', x: 36, y: 36, width: 540, height: 48, font: 'serif', size: 30,
      parts: ['Recognized revenue']},
    {kind: 'table', name: 'Revenue by account', x: 36, y: 103, width: 540, height: 145, input: 'ledger'}
  ]}]
};

try {
  const {template} = await authorTemplate(design);
  const tableId = template.templateInputs[0].tableId;
  const source = template.tables[tableId];
  assert.equal(source.columns[2].format.kind, 'percent');
  assert.equal(source.columns[3].format.kind, 'date');
  source.columns[1].weight = 2.6;
  source.columns[3].weight = 1.5;
  source.printView.filter = {columnId: source.columns[0].id, operator: 'contains', value: 'i'};
  const page = await browser.newPage({viewport: {width: 1440, height: 960}, timezoneId: 'America/Los_Angeles'});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const format = page.getByRole('region', {name: 'Column formats'});
  const data = page.getByRole('dialog', {name: 'Template data'});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  const paper = page.locator('#paper');
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const pdfText = bytes => page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const doc = await loader.promise;
      const pages = [];
      for (let number = 1; number <= doc.numPages; number++) {
        const sheet = await doc.getPage(number);
        pages.push((await sheet.getTextContent()).items.map(item => item.str).join(' '));
      }
      return pages;
    } finally { await loader.destroy(); }
  }, bytes.toString('base64'));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'revenue.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Layers').click();
  await button('Revenue by account').click();
  await format.getByLabel('Format column').selectOption({label: 'Revenue'});
  await format.getByLabel('Display format').selectOption('currency');
  await format.getByLabel('Locale').selectOption('de-DE');
  await format.getByRole('combobox', {name: 'Currency', exact: true}).selectOption('EUR');
  const display = '9.007.199.254.740.993,25 EUR';
  await format.getByRole('status').filter({hasText: display}).waitFor();
  await format.getByRole('button', {name: 'Apply column format'}).click();
  await paper.getByText(display, {exact: true}).waitFor();
  await paper.getByText('6 March 2025', {exact: true}).waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-table-column-formats.png')});

  const saved = await download('Save project');
  const portable = JSON.parse(saved.toString());
  assert.deepEqual(portable.tables[tableId].rows, source.rows);
  assert.deepEqual(portable.tables[tableId].columns[1].format, {kind: 'currency', locale: 'de-DE', decimals: 2, currency: 'EUR'});
  await button('Template data').click();
  await data.getByLabel('Data JSON').fill(JSON.stringify(trial));
  await button('Proof with data').click();
  await proof.locator('canvas').waitFor();
  const native = await download('Download PDF');
  const printed = await pdfText(native);
  assert.ok(printed.length > 1);
  assert.equal(await proof.locator('#proof-preflight').textContent(), 'Layout and data checks passed');
  assert.match(printed[0], /Commercial.*9\.007\.199\.254\.740\.993,25 EUR.*12\.7%.*6 March 2025/);
  assert.match(printed[0], /Residential.*9\.007\.199\.254\.740\.992,75 EUR.*7\.4%.*29 February 2024/);
  assert.ok(printed.some(sheet => sheet.includes('30 November 2026')));
  assert.doesNotMatch(printed.join(' '), /Excluded|unknown/);
  assert.match(printed.at(-1), /Write-off/);
  const automatic = join(folder, 'automated.pdf');
  await renderPdf(portable, trial, automatic);
  assert.deepEqual(await readFile(automatic), native);

  const invalid = structuredClone(trial);
  invalid.datasets.ledger[1].date = '2025-02-29';
  await assert.rejects(renderPdf(portable, invalid, join(folder, 'invalid.pdf')),
    /Source row 2, “Recognized”. Use a calendar date/);
  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  await data.getByLabel('Data JSON').fill(JSON.stringify(invalid));
  await button('Proof with data').click();
  await proof.getByText('Review trial data issues', {exact: true}).click();
  await proof.getByText(/Source row 2, “Recognized”/).waitFor();
  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  await button('Close template data').click();
  assert.deepEqual(await download('Save project'), saved);

  await button('Template data').click();
  await data.getByLabel('Data JSON').fill(JSON.stringify(trial));
  await button('Apply data').click();
  await data.waitFor({state: 'hidden'});
  assert.deepEqual(await download('Export PDF'), native);
  assert.deepEqual(errors, []);
  console.log('Table column formats verified: exact currency, percentages and UTC dates, source order, continuation, blank cells, scoped preflight, and byte-identical automated PDF.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
