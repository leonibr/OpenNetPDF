import assert from 'node:assert/strict';
import {access, mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-stacked-chart-'));
const client = new Client({name: 'folio-signed-stacks-test', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const colors = ['#008a68', '#275be8', '#db6930'];
const rows = [
  {period: 'Monday', solar: 30, calm: 50, battery: -15},
  {period: 'Tuesday', solar: -10, calm: -30, battery: 25},
  {period: 'Wednesday', solar: null, calm: null, battery: 15},
  {period: 'Thursday', solar: .1, calm: .3, battery: -.1}
];
const fixed = {minimum: -40, maximum: 60, intervals: 5};
const chart = {kind: 'chart', input: 'power', category: 'period', x: 36, width: 540, height: 285,
  unit: 'MW', valueAxis: fixed, referenceLine: {value: 40, label: 'Capacity target'},
  series: [{field: 'solar', color: colors[0]}, {field: 'calm', subtractField: 'solar', label: 'Wind', color: colors[1]},
    {field: 'battery', color: colors[2]}]};
const design = {
  title: 'Signed power contributions',
  inputs: [{mode: 'dataset', key: 'power', name: 'Power readings', sample: rows, fields: [
    {key: 'period', label: 'Period'}, {key: 'solar', label: 'Solar'},
    {key: 'calm', label: 'Combined output'}, {key: 'battery', label: 'Storage'}
  ]}],
  pages: [{name: 'Power contribution', layers: [
    {...chart, name: 'Generation and storage', title: 'Generation and storage', style: 'stacked-column', legendPlacement: 'above', y: 55},
    {...chart, name: 'Four-day comparison', title: 'Four-day comparison', style: 'bar', y: 430}
  ]}]
};

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  await call('folio_author_template', {design, output: 'power.folio.json'});
  const projectPath = join(folder, 'power.folio.json');
  const portable = JSON.parse(await readFile(projectPath, 'utf8'));
  const [vertical, horizontal] = portable.pages[0].items;
  assert.equal(vertical.chart.binding.series[1].subtractColumn, vertical.chart.binding.series[0].column);
  assert.equal(vertical.chart.legendPlacement, 'above');

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  const data = page.getByRole('dialog', {name: 'Template data'});
  const paper = page.locator('#paper');
  const approx = (actual, expected) => assert.ok(Math.abs(actual - expected) < .001, `${actual} ≠ ${expected}`);
  async function segments(id, color, axis) {
    return paper.locator(`[data-item="${id}"] path[fill="${color}"]`).evaluateAll((paths, axis) =>
      paths.map(path => {
        const {x,y,width,height} = path.getBBox();
        return {x,y,width,height};
      }).filter(rect => rect[axis === 'bar' ? 'height' : 'width'] > 20), axis);
  }
  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const solar = await segments(vertical.id, colors[0], 'column');
  const wind = await segments(vertical.id, colors[1], 'column');
  const battery = await segments(vertical.id, colors[2], 'column');
  assert.deepEqual([solar.length, wind.length, battery.length], [3,3,4]);
  approx(solar[0].x, wind[0].x);
  approx(solar[0].y + solar[0].height, wind[0].y);
  approx(solar[0].y, battery[0].y + battery[0].height);
  approx(solar[1].y, wind[1].y + wind[1].height);
  approx(solar[1].y + solar[1].height, battery[1].y);
  assert.ok(battery[2].x < solar[2].x);
  await button('Layers').click();
  await button('Generation and storage').click();
  await button('Move series 2 toward zero').click();
  const movedWind = await segments(vertical.id, colors[1], 'column');
  const movedSolar = await segments(vertical.id, colors[0], 'column');
  approx(movedWind[0].y + movedWind[0].height, movedSolar[0].y);
  await button('Undo').click();
  assert.deepEqual(await segments(vertical.id, colors[0], 'column'), solar);
  await button('Four-day comparison').click();
  await page.getByRole('combobox', {name: 'Style', exact: true}).selectOption('stacked-bar');
  const legend = page.getByRole('combobox', {name: 'Legend placement', exact: true});
  const secondChart = paper.locator('[data-item="' + horizontal.id + '"]');
  await legend.selectOption('hidden');
  await secondChart.getByText('Wind', {exact: true}).waitFor({state: 'detached'});
  await button('Undo').click();
  await secondChart.getByText('Wind', {exact: true}).waitFor();
  await legend.selectOption('below');
  const legendY = await secondChart.getByText('Wind', {exact: true}).evaluate(node =>
    node.transform.baseVal.getItem(0).matrix.f);
  approx(legendY, 792 - 430 - 285 + 10);
  const barSolar = await segments(horizontal.id, colors[0], 'bar');
  const barWind = await segments(horizontal.id, colors[1], 'bar');
  const barBattery = await segments(horizontal.id, colors[2], 'bar');
  approx(barSolar[0].y, barWind[0].y);
  approx(barSolar[0].x + barSolar[0].width, barWind[0].x);
  approx(barSolar[0].x, barBattery[0].x + barBattery[0].width);
  approx(barSolar[1].x, barWind[1].x + barWind[1].width);

  const saved = await download('Save project');
  const edited = JSON.parse(saved);
  assert.equal(edited.pages[0].items[1].chart.style, 'stacked-bar');
  assert.equal(edited.pages[0].items[1].chart.legendPlacement, 'below');
  const narrow = {...edited.pages[0].items[1].chart, width: 175};
  const longLabels = {series: [{name: 'North basin wind generation'}, {name: 'South basin solar generation'},
    {name: 'Stored energy delivered'}]};
  const {plot, issue} = await page.evaluate(async ({narrow, longLabels}) => {
    const {chartLegendIssue, chartPlotBounds} = await import('/authoring.js');
    return {plot: chartPlotBounds(narrow, longLabels), issue: chartLegendIssue({...narrow, height: 100}, longLabels)};
  }, {narrow, longLabels});
  assert.equal(new Set(plot.legend.entries.map(entry => entry.baseline)).size, 3);
  assert.ok(plot.legend.entries.every(entry => entry.left + 11 + entry.labelWidth <= narrow.x + narrow.width - 14));
  assert.ok(plot.legend.entries[0].baseline > plot.bottom);
  assert.match(issue, /Make the chart taller/);
  const target = edited.pages[0].items[1].commands.find(command => command.text === 'Capacity target');
  assert.ok(target.values[2] > barSolar[0].y + barSolar[0].height, 'The target label stays above the data bars');

  const visual = await download('Export PDF');
  const probes = [solar[0], wind[0], battery[0], barSolar[1], barWind[1], barBattery[1]].map(({x,y,width,height}) =>
    [Math.floor(x + width / 3), Math.floor(792 - y - height / 3)]);
  const pdf = await page.evaluate(async ({encoded, probes}) => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const doc = await loader.promise;
      const sheet = await doc.getPage(1);
      const viewport = sheet.getViewport({scale: 1});
      const canvas = document.createElement('canvas');
      canvas.width = viewport.width;
      canvas.height = viewport.height;
      const context = canvas.getContext('2d');
      await sheet.render({canvas, viewport}).promise;
      const samples = probes.map(([x,y]) => '#' + Array.from(context.getImageData(x, y, 1, 1).data.slice(0, 3))
        .map(channel => channel.toString(16).padStart(2, '0')).join(''));
      return {samples, text: (await sheet.getTextContent()).items.map(item => item.str)};
    } finally { await loader.destroy(); }
  }, {encoded: visual.toString('base64'), probes});
  assert.deepEqual(pdf.samples, [...colors, ...colors]);
  assert.ok(pdf.text.includes('Wind') && pdf.text.includes('Capacity target') && pdf.text.includes('-40 MW'));
  await writeFile(join(folder, 'edited.folio.json'), saved);
  const observed = {datasets: {power: rows}};
  await writeFile(join(folder, 'data.json'), JSON.stringify(observed));
  await call('folio_render_report', {template: 'edited.folio.json', data: 'data.json', output: 'observed.pdf'});
  assert.deepEqual(await readFile(join(folder, 'observed.pdf')), visual);

  const exceeds = structuredClone(observed);
  exceeds.datasets.power[0].calm = 65;
  await button('Template data').click();
  await data.getByLabel('Data JSON').fill(JSON.stringify(exceeds));
  await button('Proof with data').click();
  await proof.locator('canvas').waitFor();
  assert.equal(await proof.locator('#proof-preflight').textContent(), '2 export issues');
  await proof.getByText('Review trial data issues', {exact: true}).click();
  assert.equal(await proof.locator('#proof-trial-issue-list').getByText(/fixed scale excludes one or more stack totals/).count(), 2);
  await writeFile(join(folder, 'outside-axis.json'), JSON.stringify(exceeds));
  const rejected = await client.callTool({name: 'folio_render_report',
    arguments: {template: 'edited.folio.json', data: 'outside-axis.json', output: 'outside-axis.pdf'}});
  assert.equal(rejected.isError, true);
  assert.match(JSON.stringify(rejected.content), /fixed scale excludes one or more stack totals/);
  await assert.rejects(access(join(folder, 'outside-axis.pdf')), {code: 'ENOENT'});
  await mkdir(output, {recursive: true});
  await writeFile(join(output, 'folio-signed-stacks.pdf'), visual);
  assert.deepEqual(faults, []);
  console.log('Signed stacks verified with source subtraction, visual reordering, native colors and positions, fixed-scale preflight, and MCP.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
