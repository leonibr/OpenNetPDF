import assert from 'node:assert/strict';
import {access, mkdtemp, readFile, readdir, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';
import {newItem} from '../../wwwroot/scene.js';
import {strFromU8, unzipSync} from 'fflate';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const folder = await mkdtemp(join(tmpdir(), 'folio-template-check-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const client = new Client({name: 'folio-template-check-test', version: '1.0.0'});
const size = {width: 396, height: 216};
const condition = {input: 'edition', field: 'appendix', operator: 'equals', value: 'include'};
const design = {
  title: 'Weekly register', firstPageNumber: 7,
  inputs: [
    {mode: 'values', key: 'edition', name: 'Edition', fields: [
      {key: 'appendix', label: 'Appendix', sample: 'omit'},
      {key: 'summary', label: 'Summary', sample: 'Ready'},
      {key: 'date', label: 'Date', sample: '2026-10-01'}
    ]},
    {mode: 'dataset', key: 'goods', name: 'Goods register', paginate: true,
      fields: [{key: 'name', label: 'Name'}], sample: [{name: 'Copper'}]}
  ],
  pages: [
    {name: 'Optional appendix', ...size, showWhen: condition, layers: []},
    {name: 'Register', ...size, layers: [
      {kind: 'table', name: 'Goods', x: 40, y: 46, width: 280, height: 58, input: 'goods'}
    ]},
    {name: 'Publication notes', ...size, layers: [
      {kind: 'text', name: 'Summary', x: 40, y: 45, width: 75, height: 18, size: 10,
        parts: [{input: 'edition', field: 'summary'}]},
      {kind: 'text', name: 'Release date', x: 40, y: 92, width: 240, height: 40,
        parts: [{input: 'edition', field: 'date', format: {kind: 'date', locale: 'en-GB', style: 'short'}}]}
    ]}
  ]
};
const goodData = {values: {edition: {appendix: 'omit', summary: 'Approved', date: '2026-10-02'}},
  datasets: {goods: Array.from({length: 14}, (_, index) => ({name: 'Crate ' + (index + 1)}))}};
const badData = structuredClone(goodData);
badData.values.edition.summary = 'Long replacement text. '.repeat(8) + 'Last safety check: <confirm>.\nSecond line.  ';
badData.values.edition.date = 'next week';

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder, STUDIO_URL: url}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }
  const {tools} = await client.listTools();
  const tool = tools.find(candidate => candidate.name === 'folio_preflight_report');
  assert.equal(tool.annotations.readOnlyHint, true);
  assert.deepEqual(tool.outputSchema.required, ['ready', 'pageCount', 'issues']);
  const {template} = await call('folio_author_template', {design, output: 'register.folio.json'});
  const original = await readFile(join(folder, template));
  const project = JSON.parse(original);
  const [appendix, , notes] = project.pages;
  const [summary, date] = notes.items;
  const group = {...newItem('group', 'Publication fields', []), children: [summary, date]};
  notes.items = [group];
  await writeFile(join(folder, template), JSON.stringify(project));
  await writeFile(join(folder, 'accepted.json'), JSON.stringify(goodData));
  await writeFile(join(folder, 'rejected.json'), JSON.stringify(badData));
  await writeFile(join(folder, 'missing.json'), '{}');
  await writeFile(join(folder, 'broken.json'), '{');
  const noOutput = structuredClone(project);
  noOutput.pages.forEach(owner => { owner.visibilityRule = appendix.visibilityRule; });
  await writeFile(join(folder, 'excluded.folio.json'), JSON.stringify(noOutput));

  const withTrim = structuredClone(project);
  withTrim.pages[2].items[0].x = 350;
  await writeFile(join(folder, 'trim.folio.json'), JSON.stringify(withTrim));

  const before = (await readdir(folder)).sort();
  const clean = await call(tool.name, {template, data: 'accepted.json'});
  assert.ok(clean.pageCount > 2, 'The replacement dataset should add continuation pages.');
  assert.deepEqual(clean, {ready: true, pageCount: clean.pageCount, issues: []});
  const trim = await call(tool.name, {template: 'trim.folio.json', data: 'accepted.json'});
  assert.equal(trim.ready, true);
  assert.equal(trim.issues.length, 2);
  assert.ok(trim.issues.every(issue => issue.warning && issue.kind === 'layout' && issue.detail.includes('page trim (right)')));
  const check = await call(tool.name, {template, data: 'rejected.json'});
  assert.equal(check.ready, false);
  assert.equal(check.pageCount, clean.pageCount);
  assert.deepEqual(check.issues.map(issue => [issue.layer, issue.kind]), [['Summary', 'layout'], ['Release date', 'data']]);
  const omittedText = check.issues[0].omittedText;
  const omittedLength = Number(check.issues[0].detail.match(/^([0-9]+) characters overset$/)[1]);
  const renderedSummary = 'Long replacement text. '.repeat(8) + 'Last safety check: <confirm>. Second line.';
  assert.equal(omittedText, renderedSummary.slice(-omittedLength));
  assert.ok(omittedText.endsWith('Last safety check: <confirm>. Second line.'));
  assert.equal(check.issues[1].omittedText, undefined);
  const printedPage = {number: clean.pageCount, folio: clean.pageCount + 6, name: 'Publication notes'};
  assert.deepEqual(check.issues[0].page, printedPage);
  assert.deepEqual(check.issues[1].page, printedPage);
  const inspected = await call('folio_inspect_design', {design: template});
  for (const issue of check.issues) {
    const owner = inspected.pages.find(page => page.id === issue.target.ownerId);
    assert.equal(owner.name, printedPage.name);
    assert.equal(issue.target.scope, 'page');
    assert.deepEqual(issue.target.groupPath, [group.id]);
    assert.equal(owner.layers[0].children.find(layer => layer.id === issue.target.layerId).name, issue.layer);
  }

  const missing = await call(tool.name, {template, data: 'missing.json'});
  assert.equal(missing.ready, false);
  assert.equal(missing.pageCount, 0);
  assert.equal(missing.issues[0].kind, 'data');
  assert.match(missing.issues[0].detail, /Template data.*missing/);
  const fileCases = ['accepted.json', 'broken.json', 'rejected.json'];
  const batchTool = tools.find(candidate => candidate.name === 'folio_preflight_batch');
  assert.equal(batchTool.annotations.readOnlyHint, true);
  const batch = await call(batchTool.name, {template, files: fileCases});
  assert.deepEqual(batch.checks.map(entry => entry.data), fileCases);
  assert.deepEqual(batch.checks[0].result, clean);
  assert.match(batch.checks[1].error, /JSON/);
  assert.deepEqual(batch.checks[2].result, check);

  const excluded = await call(tool.name, {template: 'excluded.folio.json', data: 'accepted.json'});
  assert.equal(excluded.ready, false);
  assert.equal(excluded.pageCount, 0);
  assert.equal(excluded.issues[0].kind, 'report');
  assert.match(excluded.issues[0].detail, /excludes every page/);
  assert.deepEqual((await readdir(folder)).sort(), before);
  assert.deepEqual(JSON.parse(await readFile(join(folder, template))), project);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  let attemptedRender = false;
  const guard = async route => {
    attemptedRender = true;
    await route.abort();
  };
  await page.route('**/api/export*', guard);
  assert.deepEqual(await page.evaluate(async ({project, input}) => {
    const {preflightTemplate} = await import('/studio.js');
    return preflightTemplate(project, input);
  }, {project, input: badData}), check);
  assert.equal(attemptedRender, false);
  await page.unroute('**/api/export*', guard);

  await page.locator('#open-file').setInputFiles(join(folder, template));
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Template data').click();
  const inputs = page.getByRole('dialog', {name: 'Template data', exact: true});
  const json = inputs.getByRole('textbox', {name: 'Data JSON', exact: true});
  const trialReview = page.getByRole('dialog', {name: 'Trial preflight', exact: true});
  await page.route('**/api/export*', guard);
  await json.fill(JSON.stringify(goodData));
  await button('Check trial data').click();
  await trialReview.getByText(clean.pageCount + ' pages with trial data.', {exact: true}).waitFor();
  await trialReview.getByText(/Layout, data, and link checks passed/).waitFor();
  await trialReview.getByRole('button', {name: 'Back to trial data', exact: true}).click();
  assert.deepEqual(JSON.parse(await json.inputValue()), goodData);

  const draft = JSON.stringify(badData, null, 2);
  await json.fill(draft);
  await button('Check trial data').click();
  await trialReview.getByText(check.pageCount + ' pages with trial data.', {exact: true}).waitFor();
  for (const issue of check.issues) {
    const row = trialReview.getByRole('button').filter({hasText: issue.detail});
    await row.waitFor();
    assert.match(await row.textContent(), new RegExp('Page ' + issue.page.number + '.*' + issue.layer));
  }
  await trialReview.getByText('Omitted text', {exact: true}).click();
  assert.equal(await trialReview.locator('.omitted-text pre').textContent(), omittedText);
  await trialReview.getByRole('button').filter({hasText: check.issues[0].detail}).click();
  await inputs.waitFor({state: 'hidden'});
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'Summary');
  assert.equal(await button('Undo').isEnabled(), false);
  await button('Template data').click();
  assert.equal(await json.inputValue(), draft);
  await inputs.getByLabel('Check JSON files', {exact: true}).setInputFiles(fileCases.map(file => join(folder, file)));
  const fileResults = inputs.getByRole('list', {name: 'Trial file results'});
  await inputs.getByRole('status').filter({hasText: 'Checked 3 of 3 files.'}).waitFor();
  await fileResults.getByRole('listitem').filter({hasText: 'accepted.json'}).getByText(/pages.*Passed/).waitFor();
  await fileResults.getByRole('listitem').filter({hasText: 'broken.json'}).getByText(/JSON/).waitFor();
  await fileResults.getByRole('listitem').filter({hasText: 'rejected.json'}).getByText(/2 issues/).waitFor();
  assert.equal(await json.inputValue(), draft);
  await fileResults.getByRole('button', {name: 'Review rejected.json', exact: true}).click();
  await trialReview.getByText('rejected.json', {exact: true}).waitFor();
  await trialReview.getByText('Omitted text', {exact: true}).click();
  assert.equal(await trialReview.locator('.omitted-text pre').textContent(), omittedText);
  await trialReview.getByRole('button', {name: 'Back to trial data', exact: true}).click();
  assert.equal(attemptedRender, false);
  await page.unroute('**/api/export*', guard);
  const archiveDownload = page.waitForEvent('download');
  await inputs.getByRole('button', {name: 'Download ready PDFs', exact: true}).click();
  const archive = unzipSync(await readFile(await (await archiveDownload).path()));
  assert.deepEqual(Object.keys(archive).sort(), ['accepted.pdf', 'results.json']);
  const manifest = JSON.parse(strFromU8(archive['results.json']));
  assert.deepEqual(manifest.files.map(file => [file.data, file.status]), [
    ['accepted.json', 'exported'], ['broken.json', 'not-ready'], ['rejected.json', 'not-ready']
  ]);
  assert.equal(await json.inputValue(), draft);
  await page.route('**/api/export*', guard);
  // Pause the first file read so the stop action runs before the next file begins.
  await page.evaluate(() => {
    const readText = File.prototype.text;
    File.prototype.text = async function () {
      if (this.name === 'accepted.json') await new Promise(resolve => {
        document.addEventListener('folio-test-resume-file-read', resolve, {once: true});
      });
      return readText.call(this);
    };
  });
  await inputs.getByLabel('Check JSON files', {exact: true}).setInputFiles(fileCases.map(file => join(folder, file)));
  await inputs.getByRole('status').getByText('Checking file 1 of 3…', {exact: true}).waitFor();
  await button('Stop after current file').click();
  await page.evaluate(() => document.dispatchEvent(new Event('folio-test-resume-file-read')));
  await inputs.getByRole('status').getByText('Checked 1 of 3 files.', {exact: true}).waitFor();
  assert.equal(await fileResults.getByRole('listitem').count(), 1);
  assert.equal(await json.inputValue(), draft);
  assert.equal(attemptedRender, false);
  await page.unroute('**/api/export*', guard);

  await button('Proof with data').click();
  const proof = page.getByRole('dialog', {name: 'Print proof', exact: true});
  await proof.getByText('Review trial data issues', {exact: true}).click();
  await proof.getByText('Omitted text', {exact: true}).click();
  assert.equal(await proof.locator('.omitted-text pre').textContent(), omittedText);
  await proof.getByRole('button', {name: 'Close print proof', exact: true}).click();
  await button('Apply data').click();
  await button('Preflight').click();
  const review = page.getByRole('dialog', {name: 'Preflight', exact: true});
  for (const issue of check.issues) {
    const row = review.getByRole('button').filter({hasText: issue.detail});
    await row.waitFor();
    assert.match(await row.textContent(), new RegExp('Page ' + issue.page.number + '.*' + issue.layer));
  }
  const copyToggle = review.getByText('Omitted text', {exact: true});
  await copyToggle.press('Enter');
  const copy = review.locator('.omitted-text pre');
  await copy.waitFor();
  assert.equal(await copy.textContent(), omittedText);
  await review.getByRole('button').filter({hasText: check.issues[0].detail}).click();
  const inspector = page.locator('folio-text-fit');
  await inspector.getByText('Omitted text', {exact: true}).click();
  assert.equal(await inspector.locator('.omitted-text pre').textContent(), omittedText);

  const blocked = await client.callTool({name: 'folio_render_report',
    arguments: {template, data: 'rejected.json', output: 'blocked.pdf'}});
  assert.equal(blocked.isError, true);
  assert.match(JSON.stringify(blocked.content), /Summary.*overset.*Release date/);
  await assert.rejects(access(join(folder, 'blocked.pdf')), {code: 'ENOENT'});
  await call('folio_render_report', {template: 'trim.folio.json', data: 'accepted.json', output: 'trim.pdf'});
  assert.equal((await readFile(join(folder, 'trim.pdf'))).toString('ascii', 0, 5), '%PDF-');
  await call('folio_render_report', {template, data: 'accepted.json', output: 'report.pdf'});
  const protectedFile = Buffer.from('Existing file contents');
  await writeFile(join(folder, 'protected.pdf'), protectedFile);
  const rendered = await call('folio_render_batch', {template, files: [
    {data: 'rejected.json', output: 'batch-rejected.pdf'},
    {data: 'accepted.json', output: 'protected.pdf'},
    {data: 'accepted.json', output: 'batch-accepted.pdf'}
  ]});
  assert.match(rendered.reports[0].error, /Summary.*overset/);
  assert.match(rendered.reports[1].error, /EEXIST/);
  assert.deepEqual(rendered.reports[2], {data: 'accepted.json', pdf: 'batch-accepted.pdf'});
  await assert.rejects(access(join(folder, 'batch-rejected.pdf')), {code: 'ENOENT'});
  assert.deepEqual(await readFile(join(folder, 'protected.pdf')), protectedFile);
  assert.deepEqual(await readFile(join(folder, 'batch-accepted.pdf')), Buffer.from(archive['accepted.pdf']));
  assert.ok(!(await readdir(folder)).some(name => name.startsWith('.folio-')));
  await button('Template data').click();
  await page.getByRole('textbox', {name: 'Data JSON', exact: true}).fill(JSON.stringify(goodData));
  await button('Apply data').click();
  const download = page.waitForEvent('download');
  await button('Export PDF').click();
  assert.deepEqual(await readFile(await (await download).path()), await readFile(join(folder, 'report.pdf')));
  assert.deepEqual(errors, []);
  console.log('MCP preflight verified conditional pagination, editable targets, rejected data, read-only checks, and matching editor and native output.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
