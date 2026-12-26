import assert from 'node:assert/strict';
import {copyFile, mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';
import {draftTemplate} from '../../template-design.mjs';
import {importReportPages} from '../../wwwroot/page-import.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-linked-graphics-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const client = new Client({name: 'folio-linked-graphics-test', version: '1.0.0'});
const size = {width: 468, height: 338};
const copy = (name, text, x, y, width, height, look = {}) =>
  ({kind: 'text', name, x, y, width, height, parts: [text], ...look});
const metric = field => [{input: 'stations', field, format: {kind: 'decimal', decimals: 1}}, ' m³/s'];
const card = (name, x, y, label, field) => ({
  kind: 'graphic', name, x, y, graphic: 'station',
  text: {caption: label, reading: metric(field)}
});
const design = {
  title: 'River Watch',
  subject: 'Fictional low-water field observations',
  inputs: [{mode: 'values', key: 'stations', name: 'Station flow',
    fields: [{key: 'north', label: 'North flow', sample: '22.3'},
      {key: 'south', label: 'South flow', sample: '19.8'}, {key: 'gate', label: 'Gate flow', sample: '14.4'}]}],
  graphics: [
    {key: 'station', name: 'Station reading', width: 182, height: 78, layers: [
      {kind: 'rectangle', name: 'Card field', x: 0, y: 0, width: 182, height: 78, color: '#163d49'},
      {kind: 'graphic', name: 'Green edge', x: 0, y: 0, width: 182, graphic: 'edge'},
      copy('Station label', 'Reference station', 13, 11, 148, 18,
        {font: 'mono', slot: 'caption', size: 8, color: '#d4eee3'}),
      copy('Flow reading', 'Awaiting reading', 13, 29, 148, 30,
        {slot: 'reading', font: 'serif', size: 18, color: '#ffffff'})
    ]},
    {key: 'edge', name: 'Station accent', width: 182, height: 72, layers: [
      {kind: 'rectangle', name: 'Accent rule', x: 0, y: 0, width: 182, height: 3, color: '#79b994'}
    ]}
  ],
  masters: [{key: 'edition', name: 'Edition furniture', ...size, under: [
    {kind: 'graphic', name: 'Footer rule', x: 35, y: 273, graphic: 'edge', width: 105},
    copy('Edition mark', 'RIVER WATCH  /  FIELD BULLETIN  07', 35, 287, 360, 21, {font: 'mono', size: 9, color: '#42736d'})
  ]}],
  pages: [
    {name: 'Main channel', ...size, master: 'edition', layers: [
      copy('Kicker', 'FLOW OBSERVATIONS  /  LATE SUMMER', 35, 34, 380, 22, {font: 'mono', size: 9, color: '#42736d'}),
      copy('Report headline', 'The river at low water', 34, 59, 405, 49, {font: 'serif', size: 30, color: '#163d49'}),
      copy('Standfirst', 'Two stations in the main channel', 36, 112, 380, 26, {size: 12, color: '#405e65'}),
      card('North station', 36, 159, 'NORTH BANK', 'north'),
      card('South station', 240, 159, 'SOUTH BANK', 'south')
    ]},
    {name: 'Control gate', ...size, master: 'edition', layers: [
      copy('Gate headline', 'Control gate', 34, 58, 410, 54, {font: 'serif', size: 30, color: '#163d49'}),
      copy('Gate context', 'Comparison reading downstream of the main channel', 36, 112, 410, 29, {size: 12, color: '#405e65'}),
      card('Gate station', 36, 159, 'CONTROL GATE', 'gate')
    ]}
  ]
};
const live = {values: {stations: {north: '27.4', south: '20.5', gate: '16.6'}}};

try {
  function rejected(change, expected) {
    const bad = structuredClone(design);
    change(bad);
    assert.throws(() => draftTemplate(bad), expected);
  }
  rejected(bad => { bad.graphics[0].layers[3].slot = 'caption'; }, /Duplicate text slot/);
  rejected(bad => { bad.graphics[1].layers = [{kind: 'graphic', graphic: 'station', name: 'Cycle', x: 0, y: 0, height: 72}]; }, /cyclic/);
  rejected(bad => { bad.pages[0].layers[3].graphic = 'unknown'; }, /Unknown reusable graphic/);
  rejected(bad => { bad.pages[0].layers[3].text.unknown = 'Other'; }, /Unknown text slot/);
  rejected(bad => { bad.pages[0].layers[3].x = 440; }, /extends beyond/);
  rejected(bad => { bad.pages[0].layers[0].slot = 'outsideGraphic'; }, /needs a reusable graphic/);
  rejected(bad => { bad.pages[0].layers[3].text.reading = metric('unknown'); }, /Unknown input field/);

  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder, STUDIO_URL: url}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }

  const {template} = await call('folio_author_template', {design, output: 'river-watch.folio.json'});
  const project = JSON.parse(await readFile(join(folder, template), 'utf8'));
  const inspected = await call('folio_inspect_design', {design: template});
  const [station, edge] = inspected.graphics;
  const reading = station.layers.find(layer => layer.textSlotKey === 'reading');
  const sourceId = inspected.inputs[0].tableId;
  assert.equal(station.layers[1].graphicId, edge.id);
  assert.equal(inspected.masters[0].layers[0].graphicId, edge.id);
  assert.equal(inspected.pages[0].layers[3].graphicId, station.id);
  assert.equal(inspected.pages[0].layers[3].graphicText[reading.textSlotId].fields[0].tableId, sourceId);
  const imported = importReportPages({...project, paragraphStyles: []}, project, new Set([1]), project.pages.length);
  const binding = imported.pages[2].items[2].graphicText[reading.textSlotId].fields[0];
  assert.notEqual(binding.tableId, sourceId);
  assert.deepEqual(imported.tables[binding.tableId].rows, project.tables[sourceId].rows);

  await writeFile(join(folder, 'live.json'), JSON.stringify(live));
  await writeFile(join(folder, 'invalid.json'), JSON.stringify({values: {stations: {...live.values.stations, north: 'invalid'}}}));
  const invalid = await call('folio_preflight_report', {template, data: 'invalid.json'});
  assert.equal(invalid.ready, false);
  assert.equal(invalid.issues[0].kind, 'data');
  assert.equal(invalid.issues[0].target.layerId, inspected.pages[0].layers[3].id);
  assert.match(invalid.issues[0].detail, /Flow reading.*finite decimal number/);
  assert.deepEqual(await call('folio_preflight_report', {template, data: 'live.json'}),
    {ready: true, pageCount: 2, issues: []});
  await call('folio_render_report', {template, data: 'live.json', output: 'river-watch.pdf'});
  const pdf = await readFile(join(folder, 'river-watch.pdf'));

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const text = label => page.locator('#paper').getByText(label, {exact: true});
  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }
  async function apply(data) {
    await button('Template data').click();
    await page.getByRole('textbox', {name: 'Data JSON', exact: true}).fill(JSON.stringify(data));
    await button('Apply data').click();
  }
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(join(folder, template));
  await text('22.3 m³/s').waitFor();
  await apply(live);
  await text('27.4 m³/s').waitFor();
  await text('20.5 m³/s').waitFor();
  assert.deepEqual(await download('Export PDF'), pdf);
  await text('27.4 m³/s').click();
  const placement = page.getByRole('region', {name: 'Placement text', exact: true});
  await placement.getByText(/Linked to template data/).waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-river-watch.png')});
  await writeFile(join(output, 'folio-river-watch.pdf'), pdf);
  await copyFile(join(folder, template), join(output, 'folio-river-watch.folio.json'));
  await copyFile(join(folder, 'live.json'), join(output, 'folio-river-watch.data.json'));

  const value = placement.getByRole('textbox', {name: 'Flow reading', exact: true});
  await value.fill('Manual check');
  await value.press('Tab');
  await text('Manual check').waitFor();
  await apply({values: {stations: {north: '34.1', south: '23.6', gate: '18.8'}}});
  await text('Manual check').waitFor();
  await text('23.6 m³/s').waitFor();
  await button('Pages').click();
  await button('2 · Control gate').click();
  await text('18.8 m³/s').waitFor();
  assert.deepEqual(errors, []);
  console.log('MCP reusable graphics verified nested definitions, editable slots, per-placement formatting, preflight, import remapping, and native PDF parity.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
