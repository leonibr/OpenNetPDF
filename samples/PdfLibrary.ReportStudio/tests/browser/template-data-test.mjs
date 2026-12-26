import assert from 'node:assert/strict';
import {execFile} from 'node:child_process';
import {randomUUID as id} from 'node:crypto';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {promisify} from 'node:util';
import {strFromU8, unzipSync} from 'fflate';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';
import {renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-template-'));
const details = id(), data = id(), label = id(), heading = id(), period = id(), amount = id();
const column = (id, label) => ({id, label, weight: 1, align: 'left'});
const table = (name, columns, rows) => ({name, columns, rows, fontSize: 11, padding: 7, rowHeight: 25,
  stripe: true, headerFill: '#294735', headerText: '#ffffff'});
const item = (kind, name, fields) => ({id: id(), kind, name, x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1,
  commands: [], ...fields});
const project = {
  title: 'Quarterly energy review', author: '', subject: '', images: {}, masters: [], graphics: [], stories: {},
  pages: [{id: id(), name: 'Production', width: 612, height: 792, items: [
    item('paragraph', 'Review heading', {textBlock: {text: '', x: 44, baseline: 78, width: 520, height: 90,
      size: 26, leading: 30, font: 1, color: 0x192940, dataText: {source: '{{1}}', fields: [
        {id: 1, tableId: details, labelColumn: label, valueColumn: heading, rowLabel: 'Report', kind: 'cell'}
      ]}}}),
    item('chart', 'Delivered power chart', {chart: {title: 'Delivered power', style: 'column', x: 44, y: 155,
      width: 500, height: 240, accent: '#2457d6', rows: [],
      binding: {tableId: data, category: period, series: [{column: amount, color: '#25806f'}], first: 1, limit: 12}}}),
    item('table', 'Delivered power table', {tableFrame: {tableId: data, x: 44, y: 435, width: 500, height: 250, order: 0}})
  ]}],
  tables: {
    [details]: table('Report details', [column(label, 'Row key'), column(heading, 'Heading')], [['Report', 'Sample reporting period']]),
    [data]: table('Production readings', [column(period, 'Period'), column(amount, 'Amount')], [['January', '15'], ['February', '21']])
  }
};
const values = {values: {report: {heading: 'Quarter Four Energy Review'}},
  datasets: {results: [{period: 'October', amount: 63}, {period: 'November', amount: 72}, {period: 'December', amount: 49}]}};

let client;
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(20000);
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const text = name => page.locator('#paper').getByText(name, {exact: true}).first();
  const dialog = page.getByRole('dialog', {name: 'Template data'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function addInput(tableId, name, key, mode) {
    await dialog.getByRole('combobox', {name: 'Source table'}).selectOption(tableId);
    await button('Add input').click();
    const section = dialog.locator('.template-input').filter({has: page.getByRole('heading', {name, exact: true})});
    await section.getByRole('combobox', {name: 'Data shape'}).selectOption(mode);
    await section.getByRole('textbox', {name: 'Input key'}).fill(key);
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  assert.match(await page.locator('folio-app').getAttribute('ng-version'), /^22\.3\.4$/);
  assert.equal(await button('Rectangle').locator('svg use').getAttribute('href'), '/icons/folio.svg#square');
  await page.locator('#open-file').setInputFiles({name: 'energy.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(project))});
  await text('Sample reporting period').waitFor();
  await button('Template data').click();
  await addInput(details, 'Report details', 'report', 'values');
  await addInput(data, 'Production readings', 'results', 'dataset');
  const schema = JSON.parse((await download('Download data schema')).toString());
  assert.deepEqual(schema.properties.datasets.required, ['results']);
  assert.deepEqual(schema.properties.values.properties.report.required, ['heading']);
  const stagedBundle = await download('Download template bundle');
  const staged = unzipSync(stagedBundle);
  assert.deepEqual(Object.keys(staged).sort(), ['data.schema.json', 'sample.data.json', 'template.folio.json']);
  assert.deepEqual(JSON.parse(strFromU8(staged['data.schema.json'])), schema);
  await button('Save inputs').click();
  await dialog.waitFor({state: 'hidden'});
  const portable = await download('Save project');
  await writeFile(join(folder, 'visual.folio.json'), portable);
  await button('Template data').click();
  const draft = dialog.getByRole('textbox', {name: 'Data JSON'});
  const file = dialog.getByLabel('Open JSON file');
  const sample = JSON.parse(await draft.inputValue());
  assert.deepEqual(JSON.parse((await download('Download data JSON')).toString()), sample);
  const load = data => file.setInputFiles({name: 'input.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(data))});
  await load({datasets: values.datasets});
  await dialog.getByRole('status').filter({hasText: /missing “values”/}).waitFor();
  assert.deepEqual(JSON.parse(await draft.inputValue()), sample);
  await load(values);
  await dialog.getByRole('status').filter({hasText: 'Data file loaded.'}).waitFor();
  assert.deepEqual(JSON.parse((await download('Download data JSON')).toString()), values);
  const inputUses = dialog.getByText('Used by 2 placements', {exact: true});
  await inputUses.click();
  const usages = dialog.getByRole('list', {name: 'Uses of Production readings'});
  assert.equal(await usages.getByRole('button').count(), 2);
  assert.deepEqual(await usages.locator('small').allTextContents(), ['1 · Production · Chart', '1 · Production · Table']);
  const results = dialog.locator('.template-input').filter({has: page.getByRole('heading', {name:'Production readings', exact:true})});
  await results.getByLabel('Input key', {exact:true}).fill('proposedResults');
  await usages.getByRole('button', {name:/Locate Delivered power chart/}).click();
  await dialog.waitFor({state:'hidden'});
  assert.equal(await page.locator('#properties').getByLabel('Chart title', {exact:true}).inputValue(), 'Delivered power');
  await button('Template data').click();
  assert.equal(await results.getByLabel('Input key', {exact:true}).inputValue(), 'proposedResults');
  assert.deepEqual(JSON.parse(await draft.inputValue()), values);
  await results.getByLabel('Input key', {exact:true}).fill('results');

  const trialBundle = await download('Download template bundle');
  const files = unzipSync(trialBundle);
  assert.deepEqual(JSON.parse(strFromU8(files['sample.data.json'])), sample);
  assert.deepEqual(JSON.parse(strFromU8(files['template.folio.json'])), JSON.parse(portable));
  assert.deepEqual(JSON.parse(await draft.inputValue()), values);
  await writeFile(join(folder, 'visual.folio.zip'), trialBundle);
  await text('Sample reporting period').waitFor();
  await button('Apply data').click();
  await dialog.waitFor({state: 'hidden'});
  await text('Quarter Four Energy Review').waitFor();
  await text('December').waitFor();
  const rendered = JSON.parse((await download('Save project')).toString());
  const [paragraph, chart, grid] = rendered.pages[0].items;
  assert.match(paragraph.textBlock.text, /Quarter Four Energy Review/);
  assert.ok(chart.commands.some(command => command.text === 'December'));
  assert.ok(grid.commands.some(command => command.text === 'December'));
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-angular-template-data.png')});
  const visualPdf = await download('Export PDF');

  await writeFile(join(folder, 'design.folio.json'), JSON.stringify(project));
  await writeFile(join(folder, 'data.json'), JSON.stringify(values));
  client = new Client({name: 'folio-test', version: '1.0.0'});
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  const {tools} = await client.listTools();
  assert.deepEqual(tools.map(tool => tool.name).sort(),
    ['folio_author_template', 'folio_create_template', 'folio_inspect_design', 'folio_preflight_batch', 'folio_preflight_report', 'folio_render_batch', 'folio_render_report', 'folio_template_schema']);
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  const inspected = await call('folio_inspect_design', {design: 'design.folio.json'});
  assert.equal(inspected.pages[0].layers[1].tableId, data);
  await call('folio_create_template', {design: 'design.folio.json', output: 'agent.folio.json', sources: [
    {id: details, key: 'report', mode: 'values', columns: ['heading']},
    {id: data, key: 'results', mode: 'dataset', columns: ['period', 'amount']}
  ]});
  const agentSchema = await call('folio_template_schema', {template: 'agent.folio.json'});
  assert.deepEqual(agentSchema.schema, schema);
  assert.deepEqual(await call('folio_template_schema', {template: 'visual.folio.zip'}), {schema, sample});
  assert.deepEqual(await call('folio_preflight_report', {template: 'visual.folio.zip', data: 'data.json'}),
    {ready: true, pageCount: 1, issues: []});
  await call('folio_render_report', {template: 'visual.folio.zip', data: 'data.json', output: 'bundle-mcp.pdf'});
  assert.deepEqual(await readFile(join(folder, 'bundle-mcp.pdf')), visualPdf);
  await promisify(execFile)(process.execPath, [
    fileURLToPath(new URL('../../render-template.mjs', import.meta.url)), join(folder, 'visual.folio.zip'),
    join(folder, 'data.json'), join(folder, 'bundle-cli.pdf')
  ], {env: {...process.env, STUDIO_URL: url}});
  assert.deepEqual(await readFile(join(folder, 'bundle-cli.pdf')), visualPdf);
  await call('folio_render_report', {template: 'agent.folio.json', data: 'data.json', output: 'agent.pdf'});
  assert.deepEqual(await readFile(join(folder, 'agent.pdf')), visualPdf);
  await renderPdf(JSON.parse(portable), values, join(folder, 'cli.pdf'));
  assert.deepEqual(await readFile(join(folder, 'cli.pdf')), visualPdf);
  assert.deepEqual(await readFile(join(folder, 'visual.folio.json')), portable);
  const outside = await client.callTool({name: 'folio_inspect_design', arguments: {design: '../design.folio.json'}});
  assert.equal(outside.isError, true);

  const open = page.locator('#open-file');
  await open.setInputFiles({name: 'broken.folio.zip', mimeType: 'application/zip', buffer: Buffer.from('Invalid ZIP')});
  await page.getByRole('status').filter({hasText: 'Expected a Folio bundle'}).waitFor();
  await text('Quarter Four Energy Review').waitFor();
  assert.deepEqual(JSON.parse(await download('Save project')), rendered);

  await open.setInputFiles(join(folder, 'visual.folio.zip'));
  await page.getByRole('status').filter({hasText:'Project opened'}).waitFor();
  await text('Sample reporting period').waitFor();
  assert.deepEqual(JSON.parse(await download('Save project')), JSON.parse(portable));
  await button('Template data').click();
  assert.deepEqual(JSON.parse(await draft.inputValue()), sample);
  await button('Close template data').click();

  await page.evaluate(() => {
    document.addEventListener('folio-project-file', ({detail}) => {
      if (detail.file.name !== 'delayed.folio.zip') return;
      const read = detail.readBundle;
      detail.readBundle = async () => {
        await new Promise(resolve => { window.releaseFolioBundle = resolve; });
        try { return await read(); }
        finally {
          requestAnimationFrame(() => { document.documentElement.dataset.delayedFolioBundleRead = 'true'; });
        }
      };
    }, {capture: true});
  });
  await open.setInputFiles({name: 'delayed.folio.zip', mimeType: 'application/zip', buffer: trialBundle});
  await page.waitForFunction(() => typeof window.releaseFolioBundle === 'function');
  const newest = {...rendered, title: 'Latest selected report'};
  await open.setInputFiles({name: 'latest.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(newest))});
  await text('Quarter Four Energy Review').waitFor();
  await page.evaluate(() => window.releaseFolioBundle());
  await page.locator('html[data-delayed-folio-bundle-read="true"]').waitFor({state:'attached'});
  assert.equal(JSON.parse(await download('Save project')).title, newest.title);
  assert.deepEqual(faults, []);
  console.log('Angular and MCP template design verified: named values, shared chart/table rows, validation, input placement navigation with draft recovery, bundle handoff and reopen, latest file selection, and byte-identical native PDF across editor, CLI, and MCP.');
} finally {
  await client?.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
