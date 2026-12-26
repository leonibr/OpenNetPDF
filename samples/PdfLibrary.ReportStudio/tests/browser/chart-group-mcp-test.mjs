import assert from 'node:assert/strict';
import {copyFile, mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-mcp-chart-group-'));
const client = new Client({name: 'folio-chart-group-test', version: '1.0.0'});
const request = JSON.parse(await readFile(new URL('../../examples/grid-dispatch-panel.mcp.json', import.meta.url), 'utf8'));
const dataFile = 'grid-dispatch-panel.data.json';
const pdf = 'grid-dispatch-panel.pdf';
let browser;

async function call(name, args) {
  const reply = await client.callTool({name, arguments: args});
  assert.ok(!reply.isError, JSON.stringify(reply.content));
  return reply.structuredContent;
}

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder, STUDIO_URL: url}
  }));
  const {template, sample} = await call('folio_author_template', request);
  const projectPath = join(folder, template);
  const inspection = await call('folio_inspect_design', {design: template});
  const [panel] = inspection.graphics;
  const charts = panel.layers.filter(layer => layer.chart);
  assert.deepEqual(charts.map(layer => layer.chart.style), ['stacked-marks', 'total']);
  assert.equal(charts[0].tableId, charts[1].tableId);
  assert.equal(inspection.pages[0].layers.at(-1).graphicId, panel.id);

  sample.datasets.dispatch[0].scheduled = Number(sample.datasets.dispatch[0].scheduled) + 4;
  await writeFile(join(folder, dataFile), JSON.stringify(sample, null, 2));
  const ready = await call('folio_preflight_report', {template, data: dataFile});
  assert.equal(ready.ready, true, JSON.stringify(ready.issues));
  await call('folio_render_report', {template, data: dataFile, output: pdf});

  browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(projectPath);
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  await paper.getByText('85 MWh', {exact: true}).waitFor();
  await button('Template data').click();
  await page.getByLabel('Open JSON file', {exact: true}).setInputFiles(join(folder, dataFile));
  await page.getByRole('dialog', {name: 'Template data'}).getByRole('status').filter({hasText: 'Data file loaded.'}).waitFor();
  await button('Apply data').click();
  await paper.getByText('87 MWh', {exact: true}).waitFor();
  const pending = page.waitForEvent('download');
  await button('Export PDF').click();
  assert.deepEqual(await readFile(await (await pending).path()), await readFile(join(folder, pdf)));

  await button('+ Add page').click();
  await button('Graphic library').click();
  await button('Place Evening dispatch panel').click();
  await paper.getByText('Scheduled power and calm output', {exact: true}).waitFor();
  await paper.getByText('87 MWh', {exact: true}).waitFor();
  await button('Edit shared graphic').click();
  await paper.getByText('Scheduled power and calm output', {exact: true}).waitFor();
  await button('Dispatch stack').click();
  const title = page.getByRole('textbox', {name: 'Chart title', exact: true});
  await title.fill('Updated evening dispatch');
  await title.press('Tab');
  await paper.getByText('Updated evening dispatch', {exact: true}).waitFor();
  await button('Return to layout').click();
  await paper.getByText('Updated evening dispatch', {exact: true}).waitFor();
  await button('1 · Dispatch dashboard').click();
  await paper.getByText('Updated evening dispatch', {exact: true}).waitFor();
  await paper.getByText('87 MWh', {exact: true}).waitFor();

  await mkdir(output, {recursive: true});
  for (const artifact of [template, dataFile, pdf]) await copyFile(join(folder, artifact), join(output, artifact));
  console.log('MCP authored a shared graphic with two live charts, matched the editor PDF, and verified toolbar placement and shared editing.');
} finally {
  await browser?.close();
  await client.close();
  await rm(folder, {recursive: true, force: true});
}
