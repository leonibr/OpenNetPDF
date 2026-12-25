import assert from 'node:assert/strict';
import {randomUUID as id} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const opening = id(), continued = id(), thread = id(), table = id(), master = id();
const pageNames = ['Opening', 'Bridge', 'Continuation', 'Appendix', 'Credits'];
const story = 'Opening copy.\nContinuation copy.';
const base = (kind, name, extra) => ({id: id(), kind, name, x: 0, y: 0, rotation: 0,
  scaleX: 1, scaleY: 1, commands: [], ...extra});
const folio = () => base('text', 'Folio', {
  pageField: {kind: 'number', alignment: 'left', prefix: 'Folio ', suffix: ''},
  commands: [{op: 'text', values: [0, 38, 42, 13, 0], text: ''}]
});
const paragraph = (order, height) => base('paragraph', 'Editorial thread', {textBlock: {text: '', thread, order,
  x: 40, baseline: 110, width: 400, height, size: 18, leading: 24, font: 0, color: 0x192940}});
const tableFrame = (order, height) => base('table', 'Rankings', {
  tableFrame: {tableId: table, order, x: 40, y: 230, width: 320, height}
});
const makePage = (index, extra = {}) => ({
  id: id(), name: pageNames[index], width: 612, height: 792, items: [], masterId: master, ...extra
});
const fixture = {
  title: 'Page arrangement proof',
  pages: [makePage(0, {id: opening, bookmark: 1, items: [
    paragraph(0, 34), tableFrame(0, 60),
    base('link', 'Continue reading', {link: {x: 44, y: 155, width: 110, height: 25, target: continued}}),
    base('link', 'Back to opening', {link: {x: 170, y: 155, width: 110, height: 25, target: opening}})
  ]}), makePage(1), makePage(2, {id: continued, bookmark: 1, items: [paragraph(1, 115), tableFrame(1, 150)]}),
  makePage(3), makePage(4)],
  masters: [{id: master, name: 'Report folio', width: 612, height: 792, items: [folio()]}],
  stories: {[thread]: story},
  tables: {[table]: {name: 'Rankings', fontSize: 10, padding: 7, rowHeight: 24, stripe: true,
    headerFill: '#294735', headerText: '#ffffff',
    columns: [{id: id(), label: 'Name', weight: 1, align: 'left'}, {id: id(), label: 'Value', weight: 1, align: 'right'}],
    rows: [['Alpha', '10'], ['Beta', '24'], ['Gamma', '31'], ['Delta', '42']]}}
};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(20000);
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = text => page.locator('#paper').getByText(text, {exact: true});
  const dialog = page.getByRole('dialog', {name: 'Organize pages'});
  const card = name => dialog.locator('.organizer-card').filter({has: page.getByText(name, {exact: true})});
  const arrangement = () => dialog.locator('.organizer-label strong').allTextContents();
  const proveOrder = async expected => {
    await page.waitForFunction(names => Array.from(document.querySelectorAll('#organizer-pages .organizer-label strong'),
      label => label.textContent).join('\n') === names.join('\n'), expected);
    assert.deepEqual(await arrangement(), expected);
  };
  const apply = button('Apply page order');

  await page.goto(url);
  await canvas('The Grid').waitFor();
  await button('Organize pages').click();
  await dialog.locator('.organizer-card svg text').filter({hasText: /^The Grid$/}).waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-page-organizer.png')});
  await button('Cancel').click();

  await page.locator('#open-file').setInputFiles({name: 'arrangement.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(fixture))});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  await canvas('Opening copy.').waitFor();
  const pageName = page.getByRole('textbox', {name: 'Page name'});
  await pageName.fill('Opening draft');
  await pageName.press('Tab');
  await pageName.fill('Opening');
  await pageName.press('Tab');
  await canvas('Alpha').waitFor();
  await button('3 · Continuation').click();
  await canvas('Continuation copy.').waitFor();
  await canvas('Beta').waitFor();
  await button('Organize pages').click();
  await proveOrder(pageNames);
  await card('Continuation').and(dialog.locator('button:focus')).waitFor();
  await page.keyboard.press('ArrowLeft');
  await card('Bridge').and(dialog.locator('button:focus')).waitFor();
  await card('Bridge').and(dialog.locator('button[tabindex="0"]')).waitFor();

  await card('Bridge').click();
  await card('Credits').click({modifiers: ['Control']});
  await dialog.locator('#organizer-count').filter({hasText: '2 selected · 5 pages'}).waitFor();
  assert.equal(await dialog.locator('button[aria-pressed=true]').count(), 2);
  const {width, height} = await card('Appendix').boundingBox();
  await card('Bridge').dragTo(card('Appendix'), {targetPosition: {x: width - 8, y: height / 2}});
  await proveOrder(['Opening', 'Continuation', 'Appendix', 'Bridge', 'Credits']);
  await button('Undo move').click();
  await proveOrder(pageNames);
  await card('Continuation').click();
  await card('Credits').click({modifiers: ['Shift']});
  await dialog.locator('#organizer-count').filter({hasText: '3 selected · 5 pages'}).waitFor();
  assert.equal(await dialog.locator('button[aria-pressed=true]').count(), 3);
  await button('← Move earlier').click();
  await proveOrder(['Opening', 'Continuation', 'Appendix', 'Credits', 'Bridge']);
  await page.keyboard.press('Escape');
  await dialog.waitFor({state: 'hidden'});
  assert.match(await page.locator('#page-meta').textContent(), /3 of 5/);
  await button('2 · Bridge').waitFor();

  async function moveContinuationFirst() {
    await button('Organize pages').click();
    await card('Continuation').click();
    await card('Continuation').press('Alt+ArrowLeft');
    await card('Continuation').press('Alt+ArrowLeft');
    await proveOrder(['Continuation', 'Opening', 'Bridge', 'Appendix', 'Credits']);
    assert.match(await page.locator('#organizer-flow-note').textContent(), /1 text story and 1 table/);
    assert.equal(await card('Continuation').getByText('Folio 1', {exact: true}).count(), 1);
    assert.match(await page.locator('#page-meta').textContent(), /3 of 5/);
  }

  await moveContinuationFirst();
  assert.equal(await page.getByRole('checkbox', {name: 'Reflow linked frames in page order'}).isChecked(), false);
  await apply.click();
  await canvas('Continuation copy.').waitFor();
  await canvas('Folio 1').waitFor();
  assert.equal(await canvas('Alpha').count(), 0);
  assert.match(await page.locator('#page-meta').textContent(), /1 of 5/);

  await button('2 · Opening').click();
  await button('Preview links').click();
  await page.getByRole('link', {name: 'Go to Continuation'}).click();
  assert.match(await page.locator('#page-meta').textContent(), /1 of 5/);
  await button('Preview links').click();
  await button('Undo').click();
  await button('3 · Continuation').waitFor();
  assert.match(await page.locator('#page-meta').textContent(), /3 of 5/);

  await moveContinuationFirst();
  await page.getByRole('checkbox', {name: 'Reflow linked frames in page order'}).check();
  await card('Continuation').getByText('Opening copy.', {exact: true}).waitFor();
  await card('Continuation').getByText('Alpha', {exact: true}).waitFor();
  assert.equal(await canvas('Opening copy.').count(), 0);
  await apply.click();
  await canvas('Opening copy.').waitFor();
  await canvas('Alpha').waitFor();

  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const edited = JSON.parse(await readFile(await (await saved).path(), 'utf8'));
  assert.equal(edited.pages[0].id, continued);
  assert.equal(edited.pages[0].items[0].textBlock.order, 0);
  assert.equal(edited.pages[1].items[0].textBlock.order, 1);
  assert.equal(edited.pages[0].items[1].tableFrame.order, 0);
  assert.equal(edited.pages[1].items[1].tableFrame.order, 1);
  assert.equal(edited.pages[1].items[2].link.target, continued);
  assert.equal(edited.pages[0].masterId, master);
  assert.equal(edited.pages[0].bookmark, 1);
  assert.equal(edited.stories[thread], story);

  const exported = page.waitForEvent('download');
  await button('Export PDF').click();
  assert.ok((await exported).suggestedFilename().endsWith('.pdf'));
  await button('2 · Opening').click();
  await button('Duplicate').click();
  await button('3 · Opening copy').waitFor();
  const copySaved = page.waitForEvent('download');
  await button('Save project').click();
  const duplicated = JSON.parse(await readFile(await (await copySaved).path(), 'utf8'));
  const original = duplicated.pages[1], copy = duplicated.pages[2];
  assert.notEqual(copy.id, original.id);
  assert.equal(copy.items[0].textBlock.thread, null);
  assert.notEqual(copy.items[1].tableFrame.tableId, original.items[1].tableFrame.tableId);
  assert.equal(copy.items[2].link.target, continued);
  assert.equal(copy.items[3].link.target, copy.id);
  assert.equal(original.items[3].link.target, original.id);
  await button('Undo').click();
  await button('3 · Bridge').waitFor();

  assert.deepEqual(faults, []);
  console.log('Visual page organization verified: multi-page drag, range selection, keyboard moves, draft undo/cancel, atomic apply, linked-frame reflow, folios, links, PDF export, and page duplication with independent content.');
} finally {
  await browser.close();
}
