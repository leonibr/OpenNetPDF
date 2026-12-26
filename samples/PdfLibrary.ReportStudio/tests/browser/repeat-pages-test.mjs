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
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio/repeat-pages';
const folder = await mkdtemp(join(tmpdir(), 'folio-repeat-pages-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const client = new Client({name: 'folio-repeat-pages-test', version: '1.0.0'});

const fields = [{key: 'code', label: 'Station code'}, {key: 'station', label: 'Station'},
  {key: 'capacity', label: 'Reserve MW'}, {key: 'note', label: 'Engineering note'}, {key: 'status', label: 'Status'}];
const rows = [
  {code: 'NR-14', station: 'North Relay', capacity: '4.5', status: 'Clear',
    note: 'Confirm the revised relay curve with controls before enabling automatic dispatch.'},
  {code: 'WB-08', station: 'West Basin', capacity: '9.0', status: 'Review',
    note: 'Complete one monitored dispatch at the start of the next peak window.'}
];
const data = records => ({datasets: {stations: records}});
const reviewRequired = {recordField: 'status', operator: 'equals', value: 'Review'};
const frame = (name, x, y, width, height) => ({name, x, y, width, height});
const text = (name, parts, x, y, width, height, size, font = 'sans', color = '#16333b') =>
  ({kind: 'text', ...frame(name, x, y, width, height), parts, size, font, color});
const box = (name, x, y, width, height, color) => ({kind: 'rectangle', ...frame(name, x, y, width, height), color});
const design = {
  title: 'Station readiness · Field register', author: 'Tideglass Energy Lab',
  inputs: [{key: 'stations', mode: 'dataset', name: 'Station register', sample: rows, fields}],
  masters: [{key: 'field', name: 'Field register', under: [
    text('Masthead', ['TIDEGLASS   /   FIELD OPERATIONS'], 46, 34, 440, 20, 10, 'mono', '#286653'),
    box('Masthead line', 46, 59, 520, 1, '#b1c6bd')
  ], over: [
    box('Footer line', 46, 730, 520, 1, '#b1c6bd'),
    text('Footer', ['READINESS REGISTER   /   SIMULATED DATA'], 46, 748, 385, 20, 9, 'mono', '#286653'),
    {kind: 'page-field', name: 'Folio', x: 566, y: 761, field: 'folio', size: 10,
      align: 'right', color: '#286653'}
  ]}],
  pages: [
    {name: 'Field register', master: 'field', backgroundColor: '#f5f6ee', layers: [
      box('Cover slab', 46, 115, 520, 390, '#11343b'),
      text('Department', ['01   /   RESERVE SYSTEMS'], 77, 155, 413, 27, 11, 'mono', '#9dd3b5'),
      text('Cover title', ['Station\nreadiness'], 77, 210, 433, 164, 58, 'serif', '#f5efdb'),
      box('Cover accent', 77, 385, 100, 3, '#9dd3b5'),
      text('Cover summary', ['Field register for the evening reserve trial'], 77, 415, 410, 50, 17, 'sans', '#f5efdb'),
      text('Cover brief', ['Each station has a dedicated record with its enrolled reserve and the latest engineering action.'],
        46, 558, 390, 100, 18, 'serif')
    ]},
    {name: 'Station detail', master: 'field', backgroundColor: '#f5f6ee', bookmark: 1,
      repeatFor: {input: 'stations', keyField: 'code'}, layers: [
        text('Record code', ['STATION   /   ', {recordField: 'code'}], 46, 109, 440, 30, 11, 'mono', '#286653'),
        {...box('Review badge background', 425, 100, 141, 32, '#f1ddac'), showWhen: reviewRequired},
        {...text('Review badge', ['REVIEW REQUIRED'], 441, 110, 109, 21, 9, 'mono', '#693e11'), showWhen: reviewRequired},
        text('Station heading', [{recordField: 'station'}], 46, 153, 520, 82, 46, 'serif'),
        box('Capacity panel', 46, 263, 520, 203, '#11343b'),
        text('Capacity label', ['ENROLLED RESERVE'], 72, 288, 430, 22, 11, 'mono', '#9dd3b5'),
        text('Capacity', [{recordField: 'capacity', format: {kind: 'decimal', locale: 'en-US', decimals: 1}}, ' MW'],
          72, 337, 423, 96, 48, 'serif', '#f5efdb'),
        text('Engineering heading', ['Engineering action'], 46, 516, 480, 48, 27, 'serif'),
        text('Engineering detail', [{recordField: 'note'}], 46, 565, 483, 90, 18),
        text('Record footer', ['RECORD   '], 46, 684, 430, 22, 10, 'mono', '#286653')
      ]}
  ]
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
  const created = await call('folio_author_template', {design, output: 'station.folio.json'});
  const authored = JSON.parse(await readFile(join(folder, 'station.folio.json'), 'utf8'));
  const sourceId = authored.templateInputs[0].tableId;
  assert.equal(authored.pages[1].repeatFor.tableId, sourceId);
  assert.equal(authored.pages[1].items.find(item => item.name === 'Review badge').visibilityRule.record, true);
  assert.equal(created.sample.datasets.stations[1].capacity, '9.0');

  const starter = structuredClone(authored);
  delete starter.pages[1].repeatFor;
  const page = await browser.newPage({viewport: {width: 1440, height: 1080}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready=true]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'starter.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(starter))});
  await button('2 · Station detail').click();
  const repeat = page.getByRole('region', {name: 'Repeat page'});
  await repeat.getByText('Repeat page for records').click();
  await repeat.getByLabel('Page dataset').selectOption({label: 'Station register'});
  await repeat.getByLabel('Page key column').selectOption({label: 'Station code'});
  await button('Apply page repeat').click();
  await repeat.getByText(/2 records with current data/).waitFor();
  await paper.getByText('North Relay', {exact: true}).waitFor();
  const record = page.getByRole('combobox', {name: 'Preview record', exact: true});
  assert.ok(await page.locator('#viewport').evaluate(view => view.clientHeight > 450));
  const badge = paper.getByText('REVIEW REQUIRED', {exact: true});
  assert.equal(await badge.count(), 0);
  const sampleProject = await download('Save project');
  await record.selectOption({label: '2 · WB-08'});
  await paper.getByText('West Basin', {exact: true}).waitFor();
  await paper.getByText('3 of 3', {exact: true}).waitFor();
  await badge.waitFor();
  assert.deepEqual(await download('Save project'), sampleProject);
  await record.selectOption({label: '1 · NR-14'});
  await paper.getByText('North Relay', {exact: true}).waitFor();
  await paper.getByText('2 of 3', {exact: true}).waitFor();
  await record.selectOption({label: '2 · WB-08'});
  await button('Layers').click();
  await button('Review badge').click();
  const visibility = page.getByRole('region', {name: 'Conditional visibility', exact: true});
  await visibility.getByText('Shown for the previewed record.', {exact: true}).waitFor();
  await visibility.getByLabel('Show layer when').selectOption({label: 'Current record · Status'});
  await visibility.getByLabel('Condition').selectOption('equals');
  await visibility.getByLabel('Compare with').fill('Clear');
  await visibility.getByRole('button', {name: 'Apply rule', exact: true}).click();
  await visibility.getByText('Hidden for the previewed record.', {exact: true}).waitFor();
  await badge.waitFor({state: 'detached'});
  await button('Undo').click();
  await badge.waitFor();
  await button('Record footer').click();
  await button('Insert data field').click();
  const field = page.getByRole('dialog', {name: 'Insert data field'});
  await field.getByLabel('Source table').selectOption({label: 'Station register'});
  await field.getByLabel('Calculation').selectOption({label: 'Current page record'});
  await field.getByLabel('Value column').selectOption({label: 'Station code'});
  await field.getByRole('status').getByText('WB-08', {exact: true}).waitFor();
  await button('Insert field').click();
  await paper.getByText('RECORD   WB-08', {exact: true}).waitFor();
  await button('Print proof').click();
  const proof = page.getByRole('dialog', {name: 'Print proof', exact: true});
  await proof.getByRole('img', {name: 'PDF proof, page 3, Station detail · WB-08'}).waitFor();
  await button('Close print proof').click();

  const portable = await download('Save project');
  const edited = JSON.parse(portable);
  assert.equal(edited.pages.length, 2);
  assert.equal(edited.pages[1].repeatFor.tableId, sourceId);
  assert.equal(edited.pages[1].items.at(-1).textBlock.dataText.fields[0].kind, 'record');
  const imported = importReportPages(edited, edited, new Set([1]), 2);
  const importedSource = imported.pages[2].repeatFor.tableId;
  assert.notEqual(importedSource, sourceId);
  assert.equal(imported.pages[2].items.at(-1).textBlock.dataText.fields[0].tableId, importedSource);
  assert.equal(imported.templateInputs.find(input => input.tableId === importedSource).key, 'stations2');

  await writeFile(join(folder, 'edited.folio.json'), portable);
  await writeFile(join(folder, 'sample.json'), JSON.stringify(data(rows)));
  const visual = await download('Export PDF');
  await call('folio_render_report', {template: 'edited.folio.json', data: 'sample.json', output: 'stations.pdf'});
  assert.deepEqual(await readFile(join(folder, 'stations.pdf')), visual);
  const inspectPdf = bytes => page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const pdf = await loader.promise;
      const pages = [];
      for (let i = 1; i <= pdf.numPages; i++) {
        const sheet = await pdf.getPage(i);
        pages.push((await sheet.getTextContent()).items.map(item => item.str).join(' '));
      }
      return pages;
    } finally { await loader.destroy(); }
  }, bytes.toString('base64'));
  const sheets = await inspectPdf(visual);
  assert.equal(sheets.length, 3);
  assert.match(sheets[1], /North Relay.*4\.5 MW.*RECORD\s+NR-14/);
  assert.match(sheets[2], /REVIEW REQUIRED.*West Basin.*9\.0 MW.*RECORD\s+WB-08/);
  assert.doesNotMatch(sheets[1], /REVIEW REQUIRED/);
  assert.doesNotMatch(sheets[2], /North Relay/);

  async function check(records, template = 'edited.folio.json') {
    await writeFile(join(folder, 'trial.json'), JSON.stringify(data(records)));
    return call('folio_preflight_report', {template, data: 'trial.json'});
  }
  assert.equal((await check([])).pageCount, 1);
  const duplicate = await check([rows[0], {...rows[1], code: rows[0].code}]);
  assert.equal(duplicate.ready, false);
  assert.match(duplicate.issues[0].detail, /unique, nonblank page key/);
  const overLimit = await check(Array.from({length: 30}, (_, index) => ({...rows[0], code: 'Record ' + index})));
  assert.match(overLimit.issues[0].detail, /30-page limit/);

  await button('Template data').click();
  const template = page.getByRole('dialog', {name: 'Template data'});
  await template.getByLabel('Data JSON').fill(JSON.stringify(data(rows.toReversed())));
  await button('Proof with data').click();
  await proof.getByRole('img', {name: 'PDF proof, page 2, Station detail · WB-08'}).waitFor();
  await button('Compare with project data').click();
  const compare = page.getByRole('dialog', {name: 'Compare PDFs'});
  await compare.getByRole('img', {name: 'Project data PDF page 3'}).waitFor();
  assert.equal(await compare.getByRole('spinbutton', {name: /Trial data page/}).inputValue(), '2');
  await compare.getByRole('combobox', {name: 'Comparison view'}).selectOption('text');
  const changes = compare.getByRole('region', {name: 'Text changes'});
  await changes.getByText('1 changed passage', {exact: true}).waitFor();
  assert.equal((await changes.locator('.text-change-before mark').textContent()).trim(), '3');
  assert.equal((await changes.locator('.text-change-after mark').textContent()).trim(), '2');

  await mkdir(output, {recursive: true});
  await writeFile(join(output, 'station-readiness.folio.json'), portable);
  await writeFile(join(output, 'station-readiness.pdf'), visual);
  await writeFile(join(output, 'station-readiness.data.json'), JSON.stringify(data(rows), null, 2));
  await compare.press('Escape');
  await button('Close print proof').click();
  await button('Apply data').click();
  await template.waitFor({state: 'hidden'});
  assert.equal(await record.inputValue(), '0');
  await paper.getByText('West Basin', {exact: true}).waitFor();
  await paper.getByText('2 of 3', {exact: true}).waitFor();

  const longNote = 'Review telemetry and dispatch decisions. '.repeat(7).trim();
  await button('Template data').click();
  await template.getByLabel('Data JSON').fill(JSON.stringify(data([rows[0], {...rows[1], note: longNote}])));
  await button('Apply data').click();
  await template.waitFor({state: 'hidden'});
  await record.selectOption({label: '1 · NR-14'});
  await button('Preflight').click();
  const preflight = page.getByRole('dialog', {name: 'Preflight', exact: true});
  await preflight.getByRole('button', {name: /WB-08.*Engineering detail.*overset/}).click();
  assert.equal(await record.inputValue(), '1');
  await paper.getByText('West Basin', {exact: true}).waitFor();
  await page.locator('folio-text-fit summary').getByText('Omitted text', {exact: true}).click();
  await button('Grow frame to fit').click();
  await button('Preflight').click();
  await preflight.getByText('Layout, data, and link checks passed for the printed report.', {exact: true}).waitFor();
  await preflight.getByRole('button', {name: 'Back to editing'}).click();

  const received = [...rows, {code: 'SQ-23', station: 'South Quay', capacity: '12', status: 'Review',
    note: 'Confirm the reserve dispatch plan with the field operations lead.'}];
  await button('Template data').click();
  await template.getByLabel('Data JSON').fill(JSON.stringify(data(received)));
  await button('Apply data').click();
  await template.waitFor({state: 'hidden'});
  await button('Pages').click();
  await button('2 · Station detail').click();
  await repeat.getByText('Filter and sort records', {exact: true}).click();
  await repeat.getByLabel('Filter records by').selectOption({label: 'Status'});
  await repeat.getByLabel('Record filter value').fill('Review');
  await repeat.getByLabel('Sort records by').selectOption({label: 'Reserve MW'});
  await repeat.getByLabel('Record sort type').selectOption('number');
  await repeat.getByLabel('Record sort direction').selectOption('descending');
  await button('Apply page repeat').click();
  await repeat.getByText('2 of 3 records match the saved filter.').waitFor();
  assert.deepEqual((await record.locator('option').allTextContents()).map(option => option.trim()),
    ['3 · SQ-23', '2 · WB-08']);
  await record.selectOption({label: '3 · SQ-23'});
  await paper.getByText('South Quay', {exact: true}).waitFor();
  await paper.getByText('2 of 3', {exact: true}).waitFor();
  await record.selectOption({label: '2 · WB-08'});
  await paper.getByText('3 of 3', {exact: true}).waitFor();
  const exceptions = await download('Save project');
  const savedExceptions = JSON.parse(exceptions);
  assert.equal(savedExceptions.tables[sourceId].rows.length, 3);
  assert.equal(savedExceptions.pages[1].items.find(item => item.name === 'Station heading').textBlock.text, 'South Quay');

  const exceptionPdf = await download('Export PDF');
  const exceptionPages = await inspectPdf(exceptionPdf);
  assert.equal(exceptionPages.length, 3);
  assert.match(exceptionPages[1], /South Quay.*12\.0 MW/);
  assert.match(exceptionPages[2], /West Basin.*9\.0 MW/);
  assert.ok(exceptionPages.every(sheet => !sheet.includes('North Relay')));
  await writeFile(join(folder, 'exceptions.folio.json'), exceptions);
  await writeFile(join(folder, 'exceptions.json'), JSON.stringify(data(received)));
  await call('folio_render_report', {template: 'exceptions.folio.json', data: 'exceptions.json', output: 'exceptions.pdf'});
  assert.deepEqual(await readFile(join(folder, 'exceptions.pdf')), exceptionPdf);
  const onlyOne = await check([...Array(30).fill(rows[0]), rows[1]], 'exceptions.folio.json');
  assert.equal(onlyOne.ready, true);
  assert.equal(onlyOne.pageCount, 2);
  assert.equal((await check([rows[0]], 'exceptions.folio.json')).pageCount, 1);

  const automated = structuredClone(design);
  automated.inputs[0].sample = received;
  Object.assign(automated.pages[1].repeatFor, {
    filter: {field: 'status', operator: 'equals', value: 'Review'},
    sort: {field: 'capacity', kind: 'number', direction: 'descending'}
  });
  await call('folio_author_template', {design: automated, output: 'authored-exceptions.folio.json'});
  const authoredExceptions = JSON.parse(await readFile(join(folder, 'authored-exceptions.folio.json'), 'utf8'));
  assert.equal(authoredExceptions.pages[1].repeatFor.view.sort.direction, 'descending');
  assert.equal((await check(received, 'authored-exceptions.folio.json')).pageCount, 3);
  await writeFile(join(output, 'station-exceptions.folio.json'), exceptions);
  await writeFile(join(output, 'station-exceptions.pdf'), exceptionPdf);
  await writeFile(join(output, 'station-exceptions.data.json'), JSON.stringify(data(received), null, 2));
  assert.deepEqual(errors, []);
  console.log('Repeated pages verified through visual authoring and MCP, including independent record filtering, numeric order, native PDF parity and keyed proofs.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
