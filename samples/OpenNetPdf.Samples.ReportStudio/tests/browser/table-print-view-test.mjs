import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';
import {importReportPages} from '../../wwwroot/page-import.js';
import {printTableRows, tablePrintIssue} from '../../wwwroot/table-print-view.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-print-view-'));
const batches = Array.from({length: 14}, (_, i) => ({
  id: 'Batch-' + String(i + 1).padStart(2, '0'), lane: i % 2 ? 'Outbound' : 'Inbound',
  freight: i + 1, value: String(i * 10)
}));
batches[1].value = '9007199254740992.75';
batches[3].value = '9007199254740993.25';
batches[5].value = '9007199254740993.25';
batches[11].value = 'pending';
const sourceData = {datasets: {dispatch: batches}};
const desired = ['Batch-04', 'Batch-06', 'Batch-02', 'Batch-14', 'Batch-10', 'Batch-08', 'Batch-12'];
const heading = name => ({kind: 'text', name, x: 36, y: 36, width: 360, height: 48, font: 'serif', size: 27, parts: [name]});
const table = {kind: 'table', name: 'Dispatch batches', x: 36, y: 100, width: 360, height: 105, input: 'dispatch'};
const sheet = {width: 432, height: 396};
const design = {
  title: 'Dispatch review',
  inputs: [{mode: 'dataset', key: 'dispatch', name: 'Dispatch batches', paginate: true,
    fields: [{key: 'id', label: 'Batch'}, {key: 'lane', label: 'Lane'}, {key: 'freight', label: 'Loads'}, {key: 'value', label: 'Value'}],
    sample: batches.slice(0, 4), printView: {sort: {field: 'value', kind: 'number', direction: 'ascending'}}}],
  pages: [
    {...sheet, name: 'Dispatch', layers: [heading('Dispatch batches'), table]},
    {...sheet, name: 'Register', layers: [heading('Dispatch register'), {...table, name: 'Register table'}]},
    {...sheet, name: 'All lanes', layers: [heading('All lanes'),
      {kind: 'chart', name: 'Loads by batch', title: 'Loads by batch', x: 36, y: 103, width: 360, height: 242,
        style: 'bar', input: 'dispatch', category: 'id', series: [{field: 'freight'}], rowLimit: 5}]}
  ]
};

try {
  const {template, sample} = await authorTemplate(design);
  const sourceId = template.templateInputs[0].tableId;
  const original = template.tables[sourceId];
  original.columns.at(-1).weight = 1.8;
  assert.deepEqual(sample.datasets.dispatch.map(row => row.id), ['Batch-01', 'Batch-02', 'Batch-03', 'Batch-04']);
  assert.deepEqual(printTableRows(original).map(row => row[0]), ['Batch-01', 'Batch-03', 'Batch-02', 'Batch-04']);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const view = page.getByRole('region', {name: 'Table print view'});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  const data = page.getByRole('dialog', {name: 'Template data'});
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
      return pages;
    } finally { await loader.destroy(); }
  }, bytes.toString('base64'));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'dispatch.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Layers').click();
  await page.locator('.layer-name').filter({hasText: 'Dispatch batches'}).first().click();
  await view.getByLabel('Filter column').selectOption({label: 'Lane'});
  await view.getByLabel('Filter value').fill('Outbound');
  await view.getByLabel('Sort order').selectOption('descending');
  await view.getByLabel('Group rows by').selectOption({label: 'Lane'});
  await view.getByLabel('Hide grouping column in print').check();
  await view.getByRole('group', {name: 'Subtotal columns'}).getByLabel('Loads').check();
  await button('Apply print view').click();
  const dividers = page.locator('#paper .table-column-grip');
  assert.deepEqual(await dividers.evaluateAll(items => items.map(item => item.dataset.tableDivider)), ['2', '3']);
  const edge = await dividers.first().evaluate(line => {
    const transform = line.getScreenCTM();
    const number = attribute => Number(line.getAttribute(attribute));
    const start = new DOMPoint(number('x1'), number('y1') + 14).matrixTransform(transform);
    const end = new DOMPoint(number('x1') + 15, number('y1') + 14).matrixTransform(transform);
    return [start.x, start.y, end.x, end.y];
  });
  await page.mouse.move(edge[0], edge[1]);
  await page.mouse.down();
  await page.mouse.move(edge[2], edge[3], {steps: 5});
  await page.mouse.up();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-table-print-controls.png')});
  const saved = await download('Save project');
  const portable = JSON.parse(saved.toString());
  assert.deepEqual(portable.tables[sourceId].rows, original.rows);
  const [batch, lane, loads, value] = portable.tables[sourceId].columns;
  assert.ok(batch.weight > 1 && loads.weight < 1);
  assert.equal(lane.weight, original.columns[1].weight);
  assert.equal(value.weight, original.columns[3].weight);
  const laneColumn = original.columns.find(column => column.label === 'Lane').id;
  const loadsColumn = original.columns.find(column => column.label === 'Loads').id;
  assert.deepEqual(portable.tables[sourceId].printView.group, {columnId: laneColumn, hideColumn: true, subtotals: [loadsColumn]});
  assert.deepEqual(printTableRows(portable.tables[sourceId]).map(row => row[0]), ['Batch-04', 'Batch-02']);

  await button('Template data').click();
  await data.getByLabel('Data JSON').fill(JSON.stringify(sourceData));
  await button('Proof with data').click();
  await proof.locator('canvas').waitFor();
  assert.ok((await proof.getByRole('navigation').getByRole('button').allTextContents())
    .some(name => name.includes('Continued')));
  const visual = await download('Download PDF');
  const pages = await inspectPdf(visual);
  assert.deepEqual(pages.slice(0, -1).join(' ').match(/Batch-\d{2}/g), desired);
  assert.match(pages[0], /Outbound\s+Batch-04/);
  assert.match(pages[1], /Outbound \(continued\)\s+Batch-/);
  assert.match(pages[2], /Outbound \(continued\)\s+Batch-/);
  assert.doesNotMatch(pages[0], /\bLane\b/);
  assert.doesNotMatch(pages.slice(0, 2).join(' '), /Subtotal/);
  assert.match(pages[2], /Batch-12.*Subtotal\s+56/);
  assert.match(pages.at(-1), /Batch-01/);
  assert.match(pages.at(-1), /Batch-03/);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-table-print-view.png')});
  await proof.press('Escape');
  await button('Apply data').click();
  const applied = JSON.parse((await download('Save project')).toString());
  const configuredTable = applied.tables[sourceId];
  assert.deepEqual(applied.tables[sourceId].rows.map(row => row[0]), batches.map(row => row.id));
  assert.deepEqual(await download('Export PDF'), visual);
  const grouped = structuredClone(configuredTable);
  delete grouped.printView.filter;
  assert.deepEqual(printTableRows(grouped).map(row => row[0]),
    [...desired, 'Batch-13', 'Batch-11', 'Batch-09', 'Batch-07', 'Batch-05', 'Batch-03', 'Batch-01']);
  const short = await page.evaluate(async table => {
    const {layoutTable} = await import('/tables.js');
    const {printTableRows} = await import('/table-print-view.js');
    const width = 360;
    const {commands, next} = layoutTable({...table, rows: printTableRows(table)}, {x:36, y:100, width, height:60}, 396, 0);
    return {next, text: commands.filter(command => command.op === 'text').map(command => command.text)};
  }, grouped);
  assert.deepEqual(short, {next: 0, text: ['Batch', 'Loads', 'Value']});

  const part = applied.pages[0].items.find(item => item.tableFrame).tableFrame;
  const imported = importReportPages({...applied, pages: [...applied.pages]}, applied, new Set([0]), 3);
  const importedFrame = imported.pages[3].items.find(item => item.tableFrame).tableFrame;
  assert.deepEqual(imported.tables[importedFrame.tableId].rows.map(row => row[0]), desired.slice(part.first, part.end));
  assert.equal(imported.tables[importedFrame.tableId].printView.group.subtotals, undefined);
  assert.equal(tablePrintIssue(applied.tables[sourceId]), null);
  const valueColumn = applied.tables[sourceId].columns.find(column => column.label === 'Value').id;
  const boundary = '9007199254740993';
  for (const [operator, expected] of [
    ['at-least', ['Batch-04', 'Batch-06']],
    ['at-most', batches.filter(row => row.id !== 'Batch-04' && row.id !== 'Batch-06' && row.id !== 'Batch-12').map(row => row.id)]
  ]) {
    const printView = {filter: {columnId: valueColumn, operator, value: boundary}};
    const rows = printTableRows({...applied.tables[sourceId], printView});
    assert.deepEqual(rows.map(row => row[0]), expected);
  }

  const automated = join(folder, 'dispatch.pdf');
  await renderPdf(portable, sourceData, automated);
  assert.deepEqual(await readFile(automated), visual);
  const unavailable = structuredClone(portable);
  unavailable.tables[sourceId].printView.filter.columnId = crypto.randomUUID();
  await assert.rejects(renderPdf(unavailable, sourceData, join(folder, 'invalid.pdf')),
    /table print filter column is unavailable/);
  delete unavailable.tables[sourceId].printView.filter;
  unavailable.tables[sourceId].printView.group.columnId = crypto.randomUUID();
  await assert.rejects(renderPdf(unavailable, sourceData, join(folder, 'invalid-group.pdf')),
    /table print group column is unavailable/);
  const groupDesign = structuredClone(design);
  groupDesign.inputs[0].printView = {group: {field: 'lane', hideColumn: true, subtotals: ['freight', 'value']}};
  groupDesign.inputs[0].fields[3].format = {kind: 'currency', currency: 'GBP', locale: 'en-GB', decimals: 2};
  const authoredGroup = await authorTemplate(groupDesign);
  const authoredTable = authoredGroup.template.tables[authoredGroup.template.templateInputs[0].tableId];
  assert.deepEqual(authoredTable.printView.group, {columnId: authoredTable.columns[1].id, hideColumn: true,
    subtotals: [authoredTable.columns[2].id, authoredTable.columns[3].id]});
  assert.deepEqual(printTableRows(authoredTable).map(row => row[0]), ['Batch-01', 'Batch-03', 'Batch-02', 'Batch-04']);
  const exact = join(folder, 'exact-subtotals.pdf');
  const numericData = structuredClone(sourceData);
  numericData.datasets.dispatch[11].value = null;
  await renderPdf(authoredGroup.template, numericData, exact);
  const exactText = (await inspectPdf(await readFile(exact))).join(' ');
  assert.equal(exactText.match(/Subtotal/g)?.length, 2, 'Each group prints exactly one subtotal across all pages');
  assert.match(exactText, /Subtotal\s+49\s+GBP\s+420\.00/);
  const outboundAmount = /Subtotal\s+56\s+GBP\s+([\d,.\s]+)/.exec(exactText)?.[1];
  assert.equal(outboundAmount?.replace(/\s/g, ''), '27,021,597,764,223,269.25');
  await assert.rejects(renderPdf(authoredGroup.template, sourceData, join(folder, 'nonnumeric-subtotal.pdf')),
    /Source row 12.*Value.*decimal number/);
  await button('Reset print view').click();
  const reset = JSON.parse((await download('Save project')).toString());
  assert.equal(reset.tables[sourceId].printView, undefined);
  await button('Undo').click();
  assert.deepEqual(await download('Export PDF'), visual);
  assert.deepEqual(errors, []);
  console.log('Print views verified: grouped headings, hidden grouping columns, exact subtotals, continuation, trial and automated PDFs, and partial page import.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
