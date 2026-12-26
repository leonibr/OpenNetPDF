import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {assemblyControls} from '../../scripts/reports/report-assembly.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  await mkdir(output, {recursive: true});
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const {button, set, caption, drawRectangle, watermark, download} = assemblyControls(page, output);
  const dialog = page.getByRole('dialog', {name: 'Reading order'});
  const faults = [];
  page.on('pageerror', fault => faults.push(fault.message));
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await button('New').click();
  await page.getByLabel('Report title').fill('Reading order proof');
  await button('Create report').click();
  await set('Page name', 'Proof page');
  await caption('Body in the original paint order', 36, 170, 430, 0, 14, 18, '#26384c');
  await caption('Heading before the body', 36, 120, 430, 2, 34, 36, '#26384c');
  await drawRectangle('#7497bd', 36, 215, 360, 290);
  await set('Layer name', 'Blue sample');
  await watermark('DRAFT', 390, 500, 35, 24, -15, '#26384c');
  await button('Pages').click();
  await button('+ Add page').click();
  await set('Page name', 'Untagged page');
  await button('1 · Proof page').click();
  const untagged = await download('Export PDF', 'folio-reading-order-untagged.pdf');
  await button('Pages').click();
  await button('1 · Proof page').click();
  await button('Reading order').click();
  const language = dialog.getByLabel('Document language');
  await language.fill('en-GB');
  async function add(name, role) {
    await dialog.getByLabel('Available layer').selectOption({label: name});
    await button('Add layer').click();
    await dialog.getByRole('combobox', {name: 'Reading role for ' + name}).selectOption(role);
  }
  await add('Body in the original paint order', 'P');
  await add('Heading before the body', 'H1');
  await add('Blue sample', 'Figure');
  await add('DRAFT', 'Artifact');
  const labels = dialog.getByRole('list', {name: 'Ordered layers'}).locator('li strong');
  const row = name => dialog.getByRole('listitem').filter({has: page.getByRole('combobox', {name: 'Reading role for ' + name})});
  const headingRow = row('Heading before the body');
  const {height: headingHeight} = await headingRow.boundingBox();
  await labels.filter({hasText: 'Body in the original paint order'}).dragTo(headingRow,
    {targetPosition: {x: 24, y: headingHeight - 4}});
  await dialog.getByRole('status').filter({hasText:'Body in the original paint order moved to position 2.'}).waitFor();
  assert.deepEqual((await labels.allTextContents()).slice(0,2), ['Heading before the body','Body in the original paint order']);
  await button('Move down Heading before the body').click();
  await labels.filter({hasText: 'Heading before the body'}).dragTo(row('Body in the original paint order'),
    {targetPosition: {x: 24, y: 3}});
  await dialog.getByRole('status').filter({hasText:'Heading before the body moved to position 1.'}).waitFor();
  await button('Apply reading order').click();
  await dialog.getByRole('status').filter({hasText: /Enter a figure description/}).waitFor();
  await dialog.getByRole('textbox', {name: 'Description for Blue sample'}).fill('A blue rectangle beneath the heading and body.');
  await button('Apply reading order').click();
  await dialog.waitFor({state: 'hidden'});
  const file = await download('Save project', 'folio-reading-order.folio.json');
  const saved = JSON.parse(await readFile(file, 'utf8'));
  assert.equal(saved.readingLanguage, 'en-GB');
  assert.equal(saved.pages[0].items.find(item => item.name === 'Heading before the body').reading.order, 1);
  const tagged = await download('Export PDF', 'folio-reading-order.pdf');
  const taggedBytes = await readFile(tagged);
  const observations = await page.evaluate(async files => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    async function inspect(bytes) {
      const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(bytes), wasmUrl: runtime + 'wasm/'});
      try {
        const document = await loader.promise;
        const sheet = await document.getPage(1);
        const view = sheet.getViewport({scale: 1});
        const canvas = window.document.createElement('canvas');
        canvas.width = view.width;
        canvas.height = view.height;
        await sheet.render({canvas, viewport: view}).promise;
        const text = (await sheet.getTextContent({includeMarkedContent: true})).items;
        return {pixels: canvas.toDataURL(), tree: await sheet.getStructTree(), text};
      } finally { await loader.destroy(); }
    }
    return Promise.all(files.map(inspect));
  }, await Promise.all([untagged, tagged].map(file => readFile(file, 'base64'))));
  assert.equal(observations[0].tree, null);
  assert.ok(observations[0].pixels === observations[1].pixels, 'Reading tags must preserve the painted page.');
  const tree = observations[1].tree;
  const document = tree.children.find(node => node.role === 'Document');
  const section = document.children.find(node => node.role === 'Sect');
  assert.deepEqual(section.children.map(node => node.role), ['H1', 'P', 'Figure']);
  assert.equal(section.children[2].alt, 'A blue rectangle beneath the heading and body.');
  const painted = observations[1].text.filter(item => item.str).map(item => item.str).join(' ');
  assert.match(painted, /Body in the original paint order.*Heading before the body/);
  for (const [index, text] of ['Heading before the body', 'Body in the original paint order'].entries()) {
    const id = section.children[index].children.find(node => node.type === 'content').id;
    const start = observations[1].text.findIndex(item => item.id === id);
    assert.ok(start >= 0, 'The structure element must point to a real marked-content span.');
    const end = observations[1].text.findIndex((item, at) => at > start && item.type === 'endMarkedContent');
    assert.match(observations[1].text.slice(start + 1, end).map(item => item.str).join(' '), new RegExp(text));
  }
  await button('Undo').click();
  const undo = await download('Export PDF', 'folio-reading-order-undo.pdf');
  assert.deepEqual(await readFile(undo), await readFile(untagged));
  await page.locator('#open-file').setInputFiles(file);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.deepEqual(await readFile(await download('Export PDF', 'folio-reading-order.pdf')), taggedBytes);

  await button('Print proof').click();
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  const orderToggle = proof.getByRole('button', {name: 'Reading order', exact: true});
  const orderPanel = proof.getByRole('complementary', {name: 'PDF reading order'});
  await orderToggle.click();
  const labelled = orderPanel.getByRole('list', {name: 'PDF tags in reading order'}).getByRole('listitem');
  await labelled.first().waitFor();
  const tags = await labelled.allTextContents();
  assert.match(tags[0], /Heading 1.*Heading before the body/s);
  assert.match(tags[1], /Paragraph.*Body in the original paint order/s);
  assert.match(tags[2], /Figure.*A blue rectangle/s);
  assert.equal(tags.length, 3);
  await orderPanel.getByRole('button', {name: /Heading 1 Heading before the body/}).click();
  const mark = proof.locator('.proof-reading-match').first();
  await mark.waitFor();
  const text = proof.locator('.proof-text span').getByText('Heading before the body', {exact: true});
  assert.ok(Math.abs((await mark.boundingBox()).y - (await text.boundingBox()).y) < 5);
  await proof.getByRole('combobox', {name: 'Proof zoom'}).selectOption('150');
  await proof.locator('#proof-viewport[data-zoom="150"]').waitFor();
  await mark.waitFor();
  await proof.getByRole('button', {name: 'Next proof page'}).click();
  await orderPanel.getByRole('status').filter({hasText: 'No reading tags on this page.'}).waitFor();
  assert.equal(await mark.count(), 0);
  await proof.getByRole('button', {name: 'Previous proof page'}).click();
  await labelled.first().waitFor();
  await proof.getByRole('button', {name: 'Find in proof'}).click();
  await proof.getByRole('searchbox', {name: 'Find PDF text'}).fill('original paint order');
  await proof.locator('.proof-match').first().waitFor();
  await proof.getByRole('button', {name: 'Close proof find'}).click();
  await proof.press('Escape');
  await orderPanel.waitFor({state: 'hidden'});
  assert.equal(await orderToggle.evaluate(control => control === document.activeElement), true);
  assert.equal(await proof.isVisible(), true);
  assert.deepEqual(faults, []);
  console.log('Reading order verified with native structure references, figure descriptions, unchanged page pixels, undo, reopen, and selectable print-proof tags.');
} finally { await browser.close(); }
