import assert from 'node:assert/strict';
import {randomUUID as id} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const thread = id(), table = id();
const story = 'Dispatch opening copy.\nTrial continuation copy.\nAppendix closing copy.\nOne more line remains.';
const block = (name, text, x, baseline, height, extra = {}) => ({
  id: id(), kind: 'paragraph', name, x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0,
  commands: text ? [{op: 'text', values: [0, x, 792 - baseline, 15, 0], text}] : [],
  textBlock: {text, x, baseline, width: 243, height, size: 15, leading: 20, font: 0, color: 0x182e54, ...extra}
});
const linked = (name, order, x, baseline, height) => block(name, '', x, baseline, height, {thread, order});
const rows = (order, x, y, height) => ({
  id: id(), kind: 'table', name: 'Measurements', x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [],
  tableFrame: {tableId: table, order, x, y, width: 225, height}
});
const group = children => ({
  id: id(), kind: 'group', name: 'Detail group', x: 20, y: 12, rotation: 0, scaleX: 1, scaleY: 1, commands: [], children
});
const makePage = (name, items = []) => ({id: id(), name, width: 612, height: 792, items});
const independent = block('Source note', 'Origin note.', 50, 435, 32,
  {styles: [{start: 0, end: 6, color: 0x873a54}]});
const destination = block('Destination note', 'Destination note.', 125, 485, 105);
const fixture = {
  title: 'Linked frames proof', stories: {[thread]: story},
  pages: [
    makePage('Cover'),
    makePage('Dispatch', [linked('Opening', 0, 42, 142, 30), rows(0, 42, 235, 55), independent]),
    makePage('Trial', [linked('Continuation', 1, 115, 215, 30), rows(1, 110, 335, 115), group([destination])]),
    makePage('Appendix', [linked('Closing', 2, 45, 160, 30)])
  ],
  tables: {[table]: {name: 'Measurements', fontSize: 10, padding: 6, rowHeight: 21, stripe: true,
    headerFill: '#1a3650', headerText: '#ffffff',
    columns: [{id: id(), label: 'Site', weight: 1, align: 'left'}, {id: id(), label: 'Reading', weight: 1, align: 'right'}],
    rows: [['Alpha', '15'], ['Beta', '20'], ['Gamma', '31']]}}
};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(30000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: typeof name === 'string'});
  const active = page.locator('#paper');
  const peer = page.locator('#facing-paper');
  const overlay = page.locator('#flow-overlay');
  const line = kind => overlay.locator('[data-flow-connection="' + kind + '"]');
  const port = name => overlay.getByRole('button', {name, exact: typeof name === 'string'});
  const meta = () => page.locator('#page-meta').textContent();

  await page.goto(url);
  await active.getByText('The Grid', {exact: true}).waitFor();
  await page.locator('#open-file').setInputFiles({
    name: 'linked-frames.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(fixture))
  });
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  await button('2 · Dispatch').click();
  await button('Facing pages').click();
  const name = page.getByRole('textbox', {name: 'Page name'});
  await name.fill('Dispatch draft');
  await name.press('Tab');
  await name.fill('Dispatch');
  await name.press('Tab');
  await active.getByText('Alpha', {exact: true}).waitFor();
  await peer.getByText('Beta', {exact: true}).waitFor();
  assert.ok(await overlay.isHidden());

  await button('Show frame flow').click();
  await line('text').waitFor();
  await line('table').waitFor();
  assert.equal(await line('text').count(), 1);
  assert.equal(await line('table').count(), 1);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-linked-frames-spread.png')});

  await port('Go to next text frame on page 3, Trial').click();
  assert.match(await meta(), /3 of 4/);
  await active.getByText('Trial continuation copy.', {exact: true}).waitFor();
  await port('Go to next text frame on page 4, Appendix').click();
  assert.match(await meta(), /4 of 4/);
  await active.getByText('Appendix closing copy.', {exact: true}).waitFor();
  const overset = port(/^Link from text frame on page 4, Appendix, \d+ overset characters$/);
  await overset.waitFor();
  assert.match(await overset.getAttribute('class'), /flow-overset/);
  await active.getByText('Appendix closing copy.', {exact: true}).click();
  const inspector = page.locator('folio-text-fit');
  await inspector.getByText('Omitted text', {exact: true}).click();
  assert.equal(await inspector.locator('.omitted-text pre').textContent(), 'One more line remains.');
  await port('Go to previous text frame on page 3, Trial').click();
  await port('Go to previous table frame on page 2, Dispatch').click();
  assert.match(await meta(), /2 of 4/);
  await active.getByText('Alpha', {exact: true}).waitFor();

  await active.getByText('Origin note.', {exact: true}).click();
  await port('Link from text frame on page 2, Dispatch').click();
  const input = port('Link to text frame on page 3, Trial');
  await input.hover();
  assert.ok(await overlay.locator('path.flow-pending').getAttribute('d'));
  await page.keyboard.press('Escape');
  await input.waitFor({state: 'hidden'});
  await port('Link from text frame on page 2, Dispatch').click();
  await port('Link to text frame on page 3, Trial').click();
  assert.match(await meta(), /3 of 4/);
  assert.match(await page.locator('#page-label').textContent(), /Detail group/);
  await active.getByText('Destination note.', {exact: true}).waitFor();
  await line('text').nth(1).waitFor();

  await button('Undo').click();
  await line('text').first().waitFor();
  assert.equal(await line('text').count(), 1);
  await button('Redo').click();
  await line('text').nth(1).waitFor();
  await button('Show frame flow').click();
  await overlay.waitFor({state: 'hidden'});

  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const stored = JSON.parse(await readFile(await (await saved).path(), 'utf8'));
  const from = stored.pages[1].items.find(item => item.id === independent.id);
  const to = stored.pages[2].items.find(item => item.kind === 'group').children.find(item => item.id === destination.id);
  assert.equal(from.textBlock.thread, to.textBlock.thread);
  assert.equal(to.textBlock.order, 1);
  assert.equal(stored.stories[from.textBlock.thread], 'Origin note.\nDestination note.');

  await button('Show frame flow').click();
  await overlay.locator('[data-flow-frame="' + destination.id + '"][aria-label^="Go to previous"]').click();
  await button('Split story after frame').click();
  await line('text').first().waitFor();
  assert.equal(await line('text').count(), 1);
  const separated = page.waitForEvent('download');
  await button('Save project').click();
  const split = JSON.parse(await readFile(await (await separated).path(), 'utf8'));
  const leftBlock = split.pages[1].items.find(item => item.id === independent.id).textBlock;
  const rightBlock = split.pages[2].items.find(item => item.kind === 'group').children[0].textBlock;
  assert.equal(leftBlock.thread, undefined);
  assert.equal(rightBlock.thread, undefined);
  assert.equal(leftBlock.text + rightBlock.text, stored.stories[from.textBlock.thread]);
  assert.equal(leftBlock.styles[0].color, 0x873a54);
  assert.equal(leftBlock.text.slice(leftBlock.styles[0].start, leftBlock.styles[0].end), 'Origin');
  await button('Undo').click();
  await line('text').nth(1).waitFor();

  await peer.getByText('Trial continuation copy.', {exact: true}).click();
  await button('Split story after frame').click();
  const secondSave = page.waitForEvent('download');
  await button('Save project').click();
  const secondSplit = JSON.parse(await readFile(await (await secondSave).path(), 'utf8'));
  const ending = secondSplit.pages[3].items[0].textBlock;
  assert.equal(ending.thread, undefined);
  assert.equal(secondSplit.pages[2].items[0].textBlock.thread, thread);
  assert.equal(secondSplit.stories[thread] + ending.text, story);

  async function exportVisible() {
    const pending = page.waitForEvent('download');
    await button('Export PDF').click();
    await button('Export visible text').click();
    return readFile(await (await pending).path());
  }
  const withFlow = await exportVisible();
  await button('Show frame flow').click();
  await overlay.waitFor({state: 'hidden'});
  const noFlow = await exportVisible();
  assert.deepEqual(withFlow, noFlow);

  await button('Show frame flow').click();
  await active.getByText('Beta', {exact: true}).click();
  await port('Continue table on next page').click();
  assert.match(await meta(), /4 of 4/);
  await port('Go to previous table frame on page 3, Trial').waitFor();
  await button('Undo').click();
  assert.match(await meta(), /3 of 4/);
  assert.deepEqual(errors, []);
  console.log('Canvas flow verified: spread connectors, off-screen jumps, previous table frames, overset ports, visual linking into groups, style-preserving splits, undo/redo and identical PDF bytes.');
} finally {
  await browser.close();
}
