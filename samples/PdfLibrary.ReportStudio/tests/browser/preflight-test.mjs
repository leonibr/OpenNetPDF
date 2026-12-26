import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {draftTemplate} from '../../template-design.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';

const pageSize = {width: 432, height: 338};
const note = (name, parts) => ({name, kind: 'text', x: 48, y: 74, width: 150, height: 125, parts});
const conditional = {input: 'edition', field: 'appendix', operator: 'equals', value: 'include'};
const draft = draftTemplate({
  title: 'Editorial preflight',
  inputs: [{mode: 'values', key: 'edition', name: 'Edition',
    fields: [{key: 'appendix', label: 'Appendix', sample: 'omit'}]}],
  masters: [{key: 'shared', name: 'Editorial', ...pageSize, over: [note('Running notice', ['Editorial office'])]}],
  pages: [
    {name: 'Appendix', ...pageSize, showWhen: conditional, layers: [note('Excluded note', ['Appendix'])]},
    {name: 'Lead', ...pageSize, master: 'shared', layers: [note('Wrapped copy', ['First row\nSecond row\nThird row'])]},
    {name: 'Closing', ...pageSize, master: 'shared', layers: [note('Closing note', ['Closing note'])]}
  ]
});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  const pdfRequests = [];
  page.on('pageerror', error => faults.push(error.message));
  page.on('request', request => { if (new URL(request.url()).pathname === '/api/export') pdfRequests.push(request); });
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = name => page.getByRole('dialog', {name, exact: true});

  async function open(project) {
    await page.locator('#open-file').setInputFiles({
      name: 'editorial.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(project))
    });
    await page.getByText('Project opened', {exact: true}).waitFor();
  }

  async function download(control) {
    const pending = page.waitForEvent('download');
    await control.click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  const {clean, issues, excluded, trims} = await page.evaluate(async template => {
    const {prepareAuthoredTemplate} = await import('/studio.js');
    const {newItem} = await import('/scene.js');
    const {paintParagraph} = await import('/text-layout.js');
    const clean = await prepareAuthoredTemplate(template);
    const issues = structuredClone(clean);
    const [appendix, lead, closing] = issues.pages;
    const [copy] = lead.items;
    copy.textBlock.height = 16;
    paintParagraph(copy, lead.height);
    lead.items = [{...newItem('group', 'Editorial copy', []), children: [copy]}];
    const [notice] = issues.masters[0].items;
    notice.visibilityRule = {...appendix.visibilityRule, columnId: crypto.randomUUID()};
    const link = {...newItem('link', 'Jump to source', []), link: {x: 0, y: 0, width: 70, height: 20, target: null}};
    const graphic = {id: crypto.randomUUID(), name: 'Research stamp', width: 90, height: 72, items: [link]};
    issues.graphics.push(graphic);
    for (const owner of [lead, closing]) {
      owner.items.push({...newItem('graphic', 'Placed stamp', []), graphicId: graphic.id, x: 58, y: 195});
    }
    const excluded = structuredClone(clean);
    for (const owner of excluded.pages) owner.visibilityRule = excluded.pages[0].visibilityRule;
    const trims = structuredClone(clean);
    const [, trimLead, trimClosing] = trims.pages;
    const [trimCopy] = trimLead.items;
    trimLead.layout = {cropMarks: false, bleed: {left: 48, right: 40, top: 0, bottom: 0}};
    trimLead.items = [{...newItem('group', 'Moved editorial copy', []), x: 365, children: [trimCopy]}];
    const masterNotice = trims.masters[0].items[0];
    masterNotice.y = -110;
    const stampCopy = {...structuredClone(trimCopy), id: crypto.randomUUID(), name: 'Stamp copy'};
    paintParagraph(stampCopy, 72);
    const stamp = {id: crypto.randomUUID(), name: 'Editorial stamp', width: 90, height: 72, items: [stampCopy]};
    trims.graphics.push(stamp);
    trimLead.items.push({...newItem('graphic', 'Placed stamp', []), graphicId: stamp.id, x: -62, y: 65});
    trimClosing.items.push({...structuredClone(trimClosing.items[0]), id: crypto.randomUUID(), hidden: true, x: -200});
    trimClosing.items[0].textBlock.width = 500;
    paintParagraph(trimClosing.items[0], trimClosing.height);
    return {clean, issues, excluded, trims};
  }, draft);

  await open(issues);
  await button('Preflight').click();
  const check = dialog('Preflight');
  await check.getByText('3 issues in the printed report.', {exact: true}).waitFor();
  assert.equal(pdfRequests.length, 0);
  await check.getByRole('button', {name: 'Links 1', exact: true}).click();
  await check.getByRole('button', {name: 'Links 1', exact: true, pressed: true}).waitFor();
  assert.equal(await check.getByRole('listitem').count(), 1);
  await check.getByRole('button', {name: /Graphic Research stamp.*Jump to source.*Choose a link destination/}).click();
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'Jump to source');

  await button('Preflight').click();
  await check.getByRole('button', {name: 'Data 1', exact: true}).click();
  await check.getByRole('button', {name: /Master Editorial.*Running notice.*source is unavailable/}).click();
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'Running notice');

  await button('Preflight').click();
  await check.getByRole('button', {name: 'Layout 1', exact: true}).click();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-preflight.png')});
  await check.getByRole('button', {name: /Page 1.*Lead.*Wrapped copy.*characters/}).click();
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'Wrapped copy');
  await button('Exit group').waitFor();
  assert.equal(await page.locator('#paper').evaluate(element => element === document.activeElement), true);

  await button('Print proof').click();
  const proof = dialog('Print proof');
  await proof.locator('canvas').waitFor();
  const proofPdf = await download(proof.getByRole('button', {name: 'Download PDF'}));
  await proof.getByRole('button', {name: 'Review export issues'}).click();
  const review = dialog('Review export');
  await review.getByText('3 issues in the printed report.', {exact: true}).waitFor();
  assert.deepEqual(await download(review.getByRole('button', {name: 'Export PDF', exact: true})), proofPdf);

  await open(excluded);
  await button('Preflight').click();
  await check.getByText('Current data excludes every page. Keep at least one page in the report.', {exact: true}).waitFor();
  await check.getByRole('button', {name: 'Back to editing'}).click();

  await open(trims);
  await button('Preflight').click();
  const warningRows = check.locator('.preflight-issue').filter({hasText: 'Warning'});
  await check.getByText('3 issues in the printed report.', {exact: true}).waitFor();
  assert.deepEqual(await warningRows.evaluateAll(rows => rows.map(row => row.innerText.replace(/\s+/g, ' ').trim())), [
    'Page 1 · Lead · Wrapped copy Warning · Text runs past the page trim (right).',
    'Page 1 · Lead · Stamp copy Warning · Text runs past the page trim (left).',
    'Master Editorial · Running notice Warning · Text runs past the master edge (top).'
  ]);
  await page.screenshot({path: join(output, 'folio-trim-preflight.png')});
  await warningRows.nth(1).click();
  assert.equal(await page.getByLabel('Layer name', {exact: true}).inputValue(), 'Placed stamp');
  await button('Export PDF').click();
  const trimPdf = await download(review.getByRole('button', {name: 'Export PDF', exact: true}));
  assert.equal(trimPdf.toString('ascii', 0, 5), '%PDF-');

  await open(clean);
  const before = await download(button('Export PDF'));
  await button('Preflight').click();
  await check.getByText('Layout, data, and link checks passed for the printed report.', {exact: true}).waitFor();
  await check.getByRole('button', {name: 'Back to editing'}).click();
  assert.deepEqual(await download(button('Export PDF')), before);
  assert.deepEqual(faults, []);
  console.log('Preflight verified printed page numbering, filters, nested and shared targets, empty output feedback, and native proof parity.');
} finally {
  await browser.close();
}
