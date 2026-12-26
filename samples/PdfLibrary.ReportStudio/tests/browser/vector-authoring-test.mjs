import assert from 'node:assert/strict';
import {copyFile, mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';
import {draftTemplate} from '../../template-design.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-vector-author-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const client = new Client({name: 'folio-vector-author-test', version: '1.0.0'});
const size = {width: 432, height: 390};
const note = (name, line, x, y, width, height, appearance) =>
  ({kind: 'text', name, x, y, width, height, parts: [line], ...appearance});
const design = {
  title: 'Field Notes from the Tidelands', subject: 'A fictional coastal survey',
  shapeStyles: [
    {key: 'water', name: 'Estuary wash',
      fill: {kind: 'linear', angle: 16, stops: [
        {offset: 0, color: '#146477'}, {offset: .54, color: '#439883'}, {offset: 1, color: '#9dc9a5', opacity: .65}
      ]}, stroke: {color: '#285d60', width: 1}, shadow: {x: 0, y: 3, blur: 5, opacity: .13}},
    {key: 'transect', name: 'Transect markers', closed: false, stroke: {color: '#e6d4ae', width: 2.5, pattern: 'dotted'}}
  ],
  masters: [{key: 'publication', name: 'Publication furniture', ...size, over: [
    {kind: 'rectangle', name: 'Color strip', x: 42, y: 353, width: 36, height: 4, shapeStyle: 'water'},
    note('Publisher', 'STATION FOUR  /  COASTAL OBSERVATIONS', 90, 347, 240, 26, {font: 'mono', size: 9, color: '#365961'})
  ]}],
  pages: [
    {name: 'Observation sheet', ...size, master: 'publication', layers: [
      note('Edition', 'FIELD RECORD   06 / EARLY TIDE', 42, 35, 320, 23, {font: 'mono', size: 10, color: '#277365'}),
      note('Title', 'The returning tide', 41, 62, 352, 49, {font: 'serif', size: 31, color: '#183844'}),
      note('Subhead', 'Three readings from the outer basin', 43, 112, 340, 24, {size: 12, color: '#45606c'}),
      {kind: 'rectangle', name: 'Sounding background', x: 43, y: 150, width: 344, height: 155, color: '#173842'},
      {kind: 'path', name: 'Estuary contour', shapeStyle: 'water', points: [
        {x: 43, y: 241, outgoing: {x: 116, y: 205}},
        {x: 235, y: 228, incoming: {x: 162, y: 218}, outgoing: {x: 294, y: 244}},
        {x: 387, y: 189, incoming: {x: 340, y: 204}}, {x: 387, y: 305}, {x: 43, y: 305}
      ]},
      {kind: 'path', name: 'Survey transect', shapeStyle: 'transect', closed: false, points: [
        {x: 66, y: 255, outgoing: {x: 156, y: 261}}, {x: 233, y: 206, incoming: {x: 169, y: 207}},
        {x: 360, y: 227, incoming: {x: 280, y: 213}}
      ]},
      note('Caption', 'FIGURE 1   DOTTED LINE SHOWS THE SURVEY TRANSECT', 44, 316, 330, 20,
        {font: 'mono', size: 8, color: '#46666b'})
    ]},
    {name: 'Reading log', ...size, master: 'publication', layers: [
      note('Log title', 'Reading log', 42, 50, 350, 48, {font: 'serif', size: 30, color: '#183844'}),
      {kind: 'rectangle', name: 'Local wash', x: 44, y: 140, width: 344, height: 94, shapeStyle: 'water',
        fill: {kind: 'solid', color: '#e2eee1'}},
      note('Reading', '0.82 m', 64, 151, 240, 48, {font: 'serif', size: 28, color: '#1d5755'}),
      note('Reading label', 'HIGH WATER AT THE OUTER MARKER', 66, 197, 280, 23, {font: 'mono', size: 9, color: '#365961'}),
      {kind: 'rectangle', name: 'Low water field', x: 44, y: 248, width: 165, height: 75, shapeStyle: 'water',
        fill: {kind: 'solid', color: '#f0eee0'}},
      {kind: 'rectangle', name: 'Tidal range field', x: 223, y: 248, width: 165, height: 75, shapeStyle: 'water',
        fill: {kind: 'solid', color: '#edf1ef'}},
      note('Low water', '0.29 m', 64, 257, 120, 37, {font: 'serif', size: 23, color: '#183844'}),
      note('Low water label', 'LOW WATER', 65, 296, 130, 18, {font: 'mono', size: 9, color: '#365961'}),
      note('Tidal range', '0.53 m', 243, 257, 120, 37, {font: 'serif', size: 23, color: '#183844'}),
      note('Tidal range label', 'CALCULATED RANGE', 244, 296, 130, 18, {font: 'mono', size: 9, color: '#365961'}),
      {kind: 'path', name: 'Tapered current', closed: false,
        points: [{x: 44, y: 126, outgoing: {x: 100, y: 109}}, {x: 387, y: 126, incoming: {x: 303, y: 136}}],
        stroke: {color: '#296b5f', width: 5, endWidth: 0, opacity: .7}}
    ]}
  ]
};

try {
  const invalid = change => {
    const copy = structuredClone(design);
    change(copy);
    return draftTemplate(copy);
  };
  assert.throws(() => invalid(copy => { copy.pages[0].layers[4].shapeStyle = 'absent'; }), /Unknown shape style/);
  assert.throws(() => invalid(copy => { copy.pages[0].layers[5].shapeStyle = 'water'; }), /match its open or closed path/);
  assert.throws(() => invalid(copy => { copy.pages[0].layers[4].points = copy.pages[0].layers[4].points.slice(0, 2); }), /three anchors/);
  assert.throws(() => invalid(copy => { copy.pages[0].layers[4].points[0].x = 433; }), /extends beyond/);
  assert.throws(() => invalid(copy => { copy.shapeStyles[0].fill.stops[1].offset = 1; }), /increase from 0 to 1/);
  assert.throws(() => invalid(copy => { copy.shapeStyles[1].stroke = null; }), /needs a stroke/);
  assert.throws(() => invalid(copy => { copy.shapeStyles[0].stroke.endWidth = 0; }), /needs an open path/);
  assert.throws(() => invalid(copy => { copy.shapeStyles[1].name = ' estuary wash '; }), /Duplicate shape style name/);

  const draft = draftTemplate(design);
  const fill = draft.shapeStyles[0].appearance.fill;
  const curve = draft.pages[0].items[4];
  curve.vector.gradient.stops[0].color = '#ffffff';
  curve.vector.stroke.width = 2;
  assert.equal(fill.gradient.stops[0].color, '#146477');
  assert.equal(draft.masters[0].items[0].vector.stroke.width, 1);

  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder, STUDIO_URL: url}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  const created = await call('folio_author_template', {design, output: 'tidelands.folio.json'});
  await writeFile(join(folder, 'data.json'), '{}');
  const inspected = await call('folio_inspect_design', {design: created.template});
  const [water, transect] = inspected.shapeStyles;
  const path = inspected.pages[0].layers.find(layer => layer.name === 'Estuary contour');
  assert.equal(path.shapeStyleId, water.id);
  assert.deepEqual(path.vector.points, design.pages[0].layers[4].points);
  assert.equal(path.vector.gradient.stops[2].opacity, .65);
  assert.equal(path.shadow.blur, 5);
  assert.equal(inspected.masters[0].layers[0].shapeStyleId, water.id);
  assert.deepEqual(inspected.masters[0].layers[0].shadow, water.appearance.shadow);
  const line = inspected.pages[0].layers.find(layer => layer.name === 'Survey transect');
  assert.equal(line.shapeStyleId, transect.id);
  assert.equal(line.vector.stroke.cap, 'round');
  const taper = inspected.pages[1].layers.find(layer => layer.name === 'Tapered current');
  assert.equal(taper.vector.stroke.endWidth, 0);
  const ribbon = draft.pages[1].items.find(item => item.name === 'Tapered current').commands;
  assert.ok(ribbon.some(command => command.op === 'fill'));
  assert.ok(ribbon.filter(command => command.op === 'line').length > 4);
  assert.ok(!ribbon.some(command => command.op === 'stroke'));
  assert.deepEqual(await call('folio_preflight_report', {template: created.template, data: 'data.json'}),
    {ready: true, pageCount: 2, issues: []});
  await call('folio_render_report', {template: created.template, data: 'data.json', output: 'tidelands.pdf'});
  const rendered = await readFile(join(folder, 'tidelands.pdf'));
  assert.match(rendered.toString('latin1'), /\/ShadingType 2/);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(join(folder, created.template));
  await paper.getByText('The returning tide', {exact: true}).waitFor();
  assert.deepEqual(await download('Export PDF'), rendered);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-authored-tidelands.png')});
  await writeFile(join(output, 'folio-authored-tidelands.pdf'), rendered);
  await copyFile(join(folder, created.template), join(output, 'folio-authored-tidelands.folio.json'));

  await button('Layers').click();
  await button('Estuary contour').click();
  assert.equal(await page.getByRole('combobox', {name: 'Shape style', exact: true}).inputValue(), water.id);
  await button('Edit nodes').click();
  assert.equal(await paper.locator('[data-part="anchor"]').count(), 5);
  const pointChoice = page.getByRole('combobox', {name: 'Path point', exact: true});
  await pointChoice.selectOption({label: 'Point 2'});
  const pointX = page.getByRole('spinbutton', {name: 'Point X (pt)', exact: true});
  assert.equal(await pointX.inputValue(), '235');
  await pointX.fill('247.5');
  await pointX.press('Tab');
  assert.equal(await paper.locator('[data-node="1"][data-part="anchor"]').getAttribute('cx'), '247.5');
  await button('Make corner').press('Enter');
  assert.equal(await paper.locator('[data-node="1"][data-part="outgoing"]').count(), 0);
  await button('Undo').click();
  await pointChoice.selectOption({label: 'Point 2'});
  await button('Finish node editing').click();
  const stroke = page.getByLabel('Stroke width (pt)', {exact: true});
  await stroke.fill('3');
  await stroke.press('Tab');
  await button('Update style from selection').click();
  const edited = JSON.parse(await download('Save project'));
  const moved = edited.pages[0].items.find(item => item.name === 'Estuary contour').vector.points[1];
  assert.deepEqual(moved, {x: 247.5, y: 228, incoming: {x: 174.5, y: 218}, outgoing: {x: 306.5, y: 244}});
  assert.equal(edited.masters[0].items[0].vector.stroke.width, 3);
  assert.equal(edited.pages[1].items[1].vector.stroke.width, 3);
  assert.equal(edited.pages[1].items[1].vector.color, '#e2eee1');
  assert.notDeepEqual(await download('Export PDF'), rendered);
  assert.deepEqual(faults, []);
  console.log('MCP styled vectors verified numeric Bézier anchor edits and undo, gradient and stroke inheritance, master links, local overrides, and native proof parity.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
