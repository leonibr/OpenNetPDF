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
const folder = await mkdtemp(join(tmpdir(), 'folio-mcp-lease-'));
const client = new Client({name: 'folio-lease-test', version: '1.0.0'});
const request = JSON.parse(await readFile(new URL('../../examples/grid-battery-lease.mcp.json', import.meta.url), 'utf8'));
const dataFile = 'grid-battery-lease.data.json';
const pdf = 'grid-battery-lease.pdf';
let browser;

async function call(name, args) {
  const reply = await client.callTool({name, arguments: args});
  assert.ok(!reply.isError, JSON.stringify(reply.content));
  return reply.structuredContent;
}

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  const {template, sample} = await call('folio_author_template', request);
  const projectPath = join(folder, template);
  const portable = JSON.parse(await readFile(projectPath, 'utf8'));
  const comparison = portable.pages[0].items.find(entry => entry.reserveStudy);
  assert.deepEqual(comparison.reserveStudy.shortfalls, [2, 6, 11, 16, 18, 15, 10, 5, 2]);
  assert.ok(comparison.commands.some(command => command.text === '81 of 85 MWh'));
  const summary = portable.pages[0].items.find(entry => entry.textBlock?.binding === 'reserve-summary');
  assert.equal(summary.textBlock.reserveSource, comparison.reserveStudy.id);
  assert.match(summary.textBlock.text, /81 of the 85 MWh/);
  const inspection = await call('folio_inspect_design', {design: template});
  assert.equal(inspection.pages[0].layers[3].tableId, comparison.reserveStudy.tableBinding.tableId);
  assert.deepEqual(inspection.pages[0].layers[3].reserveStudy, comparison.reserveStudy);

  const invalid = structuredClone(sample);
  invalid.datasets.dispatch[1].time = '18:30';
  await writeFile(join(folder, 'invalid.data.json'), JSON.stringify(invalid));
  const blocked = await call('folio_preflight_report', {template, data: 'invalid.data.json'});
  assert.equal(blocked.ready, false);
  assert.ok(blocked.issues.some(issue => /consecutive half-hour readings/.test(issue.detail)));

  sample.datasets.dispatch[0].scheduled = Number(sample.datasets.dispatch[0].scheduled) + 4;
  await writeFile(join(folder, dataFile), JSON.stringify(sample, null, 2));
  const ready = await call('folio_preflight_report', {template, data: dataFile});
  assert.equal(ready.ready, true, JSON.stringify(ready.issues));
  assert.equal(ready.pageCount, 1);
  await call('folio_render_report', {template, data: dataFile, output: pdf});

  browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  const button = name => page.getByRole('button', {name, exact: true});
  await button('Place lease comparison').waitFor();
  await page.locator('#open-file').setInputFiles(projectPath);
  const paper = page.locator('#paper');
  await paper.getByText('81 of 85 MWh', {exact: true}).last().waitFor();
  await button('Template data').click();
  await page.getByLabel('Open JSON file', {exact: true}).setInputFiles(join(folder, dataFile));
  await page.getByRole('dialog', {name: 'Template data'}).getByRole('status').filter({hasText: 'Data file loaded.'}).waitFor();
  await button('Apply data').click();
  await paper.getByText('83 of 87 MWh', {exact: true}).last().waitFor();
  const pending = page.waitForEvent('download');
  await button('Export PDF').click();
  const visual = await readFile(await (await pending).path());
  assert.deepEqual(visual, await readFile(join(folder, pdf)));
  await mkdir(output, {recursive: true});
  for (const artifact of [template, dataFile, pdf]) await copyFile(join(folder, artifact), join(output, artifact));
  console.log('MCP reproduced the Grid battery comparison with linked narratives, validated replacement data, and matched the editor PDF.');
} finally {
  await browser?.close();
  await client.close();
  await rm(folder, {recursive: true, force: true});
}
