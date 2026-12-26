import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {draftTemplate} from '../../template-design.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const size = {width: 432, height: 338};
const draft = draftTemplate({
  title: 'Basin field review', inputs: [{mode: 'values', key: 'edition', name: 'Edition',
    fields: [{key: 'version', label: 'Version', sample: 'Draft'}]}],
  pages: [
    {name: 'Atlas cover', ...size, layers: [
      {kind: 'rectangle', name: 'Map artwork', x: 40, y: 55, width: 330, height: 208, color: '#248c81'}
    ]},
    {name: 'Reading log', ...size, layers: []}
  ]
});
draft.pages[0].layout = {cropMarks: true, bleed: {top: 12, left: 16, right: 8, bottom: 4}};
const noteText = 'Check the caption before publication.';

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [], exports = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('request', request => {
    if (new URL(request.url()).pathname === '/api/export') exports.push(request.postDataJSON());
  });
  const button = name => page.getByRole('button', {name, exact: true});
  const proof = page.getByRole('dialog', {name: 'Print proof', exact: true});
  const notes = proof.getByRole('complementary', {name: 'Review notes', exact: true});
  const pin = proof.getByRole('button', {name: 'Open review note 1', exact: true});
  const viewport = proof.locator('#proof-viewport');
  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }
  async function openFile(buffer) {
    await page.locator('#open-file').setInputFiles({
      name: 'proof-notes.folio.json', mimeType: 'application/json', buffer
    });
    await page.getByText('Project opened', {exact: true}).waitFor();
  }
  async function openNotes() {
    await proof.locator('canvas').waitFor();
    await proof.getByRole('button', {name: 'Review notes', exact: true}).click();
    await notes.waitFor();
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await openFile(Buffer.from(JSON.stringify(draft)));
  await button('Print proof').click();
  await openNotes();
  const before = await download('Download PDF');
  await notes.getByRole('button', {name: 'Add note'}).click();
  await notes.getByLabel('Note text').fill(noteText);
  await notes.getByLabel('Note text').press('ArrowRight');
  assert.equal(await viewport.getAttribute('data-page'), '1');
  await notes.getByRole('spinbutton', {name: 'Note X (pt)'}).fill('120');
  await notes.getByRole('spinbutton', {name: 'Note Y (pt)'}).fill('75');
  await button('Save note').click();
  await pin.waitFor();
  await pin.click();
  await notes.getByText('Open · 120 × 75 pt', {exact: true}).waitFor();

  const trimLeft = await pin.evaluate(node => parseFloat(node.style.left));
  assert.ok(Math.abs(trimLeft - 120 / 432 * 100) < .2);
  await proof.getByRole('combobox', {name: 'Proof page box'}).selectOption({label: 'Full sheet'});
  await viewport.locator('xpath=self::*[@data-box="Full sheet"]').waitFor();
  const sheetLeft = await pin.evaluate(node => parseFloat(node.style.left));
  assert.ok(sheetLeft > trimLeft, 'The page pin should include the sheet margin when crop marks are visible.');
  await proof.getByRole('combobox', {name: 'Proof zoom'}).selectOption('150');
  await viewport.locator('xpath=self::*[@data-zoom="150"]').waitFor();
  assert.ok(Math.abs(await pin.evaluate(node => parseFloat(node.style.left)) - sheetLeft) < .2);

  await proof.getByRole('combobox', {name: 'Proof page box'}).selectOption({label: 'Trim'});
  await viewport.locator('xpath=self::*[@data-box="Trim"]').waitFor();
  await button('Edit note').click();
  await button('Pick position').click();
  await button('Pick position').press('Escape');
  await notes.getByRole('button', {name: 'Pick position', pressed: false}).waitFor();
  await button('Pick position').click();
  const target = proof.locator('.proof-note-pick');
  const box = await target.boundingBox();
  await target.click({position: {x: box.width * 96 / size.width, y: box.height * 84 / size.height}});
  await notes.getByRole('button', {name: 'Pick position', exact: true, pressed: false}).waitFor();
  const newX = Number(await notes.getByRole('spinbutton', {name: 'Note X (pt)'}).inputValue());
  const newY = Number(await notes.getByRole('spinbutton', {name: 'Note Y (pt)'}).inputValue());
  assert.ok(Math.abs(newX - 96) < .8, `Expected X near 96 pt, got ${newX}`);
  assert.ok(Math.abs(newY - 84) < .8, `Expected Y near 84 pt, got ${newY}`);
  await button('Save note').click();
  await pin.click();
  await button('Resolve').click();
  await notes.getByText(/Resolved ·/).waitFor();
  assert.equal(await pin.getAttribute('data-resolved'), 'true');
  assert.deepEqual(await download('Download PDF'), before);

  await button('Next proof page').click();
  await notes.getByText('Reading log', {exact: true}).waitFor();
  assert.equal(await pin.count(), 0);
  await button('Previous proof page').click();
  await pin.waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-proof-review-notes.png')});

  await button('Close print proof').click();
  const saved = await download('Save project');
  const project = JSON.parse(saved);
  assert.deepEqual(project.pages[0].proofNotes.map(({text, resolved}) => ({text, resolved})),
    [{text: noteText, resolved: true}]);
  assert.deepEqual(await download('Export PDF'), before);
  assert.ok(exports.every(report => report.pages.every(owner => owner.proofNotes === undefined)));
  await writeFile(join(output, 'folio-proof-review-notes.folio.json'), saved);

  await openFile(saved);
  await button('Print proof').click();
  await openNotes();
  await pin.click();
  await notes.getByText(/Resolved ·/).waitFor();
  await button('Reopen').click();
  await notes.getByText(/Open ·/).waitFor();
  await button('Delete note').click();
  await pin.waitFor({state: 'detached'});
  await button('Close print proof').click();
  await button('Undo').click();

  await button('Template data').click();
  await page.getByRole('textbox', {name: 'Data JSON', exact: true}).fill(JSON.stringify({values: {edition: {version: 'Next'}}}));
  await button('Proof with data').click();
  await openNotes();
  await pin.click();
  await notes.getByText(noteText, {exact: true}).waitFor();
  assert.equal(await notes.getByRole('button', {name: 'Add note'}).count(), 0);
  assert.equal(await notes.getByRole('button', {name: 'Edit note'}).count(), 0);
  assert.deepEqual(errors, []);
  console.log('Review notes verified trim and sheet anchors, zoom, editing, resolving, undo, project persistence, read-only trials, and unchanged PDF bytes.');
} finally {
  await browser.close();
}
