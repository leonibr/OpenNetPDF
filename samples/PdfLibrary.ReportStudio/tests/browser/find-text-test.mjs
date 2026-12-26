import assert from 'node:assert/strict';
import {randomUUID as id} from 'node:crypto';
import {readFile} from 'node:fs/promises';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const thread = id(), table = id(), labelColumn = id(), valueColumn = id();
const story = 'Reserve ready.\nreserve grows.\nEnd of Reserve.';
const linked = 'Reserve measured {{1}} °C and reservoir warmed.';
const layer = (kind, name, commands = [], values = {}) => ({
  id: id(), kind, name, x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands, ...values
});
const block = (baseline, height, extra) => ({
  text: '', x: 55, baseline, width: 500, height, size: 18, leading: 24, font: 0, color: 0x192940, ...extra
});
const line = (text, name, y, locked = false) => layer('text', name, [
  {op: 'text', text, values: [0, 55, 792 - y, 18, 178]}
], {locked});
const projectPage = (name, items) => ({id: id(), name, width: 612, height: 792, items});
const fixture = {
  title: 'Editorial search proof',
  pages: [
    projectPage('Opening', [
      layer('paragraph', 'Opening copy', [], {textBlock: block(100, 34, {thread, order: 0})}),
      line('Reserve deck', 'Named deck layer', 195),
      line('Reserve archived', 'Archived label', 233, true)
    ]),
    projectPage('Continuation', [
      layer('paragraph', 'Story continuation', [], {textBlock: block(100, 120, {thread, order: 1})}),
      layer('paragraph', 'Live note', [], {textBlock: block(268, 82, {dataText: {source: linked, fields: [{
        id: 1, tableId: table, labelColumn, valueColumn, rowLabel: 'April', kind: 'cell'
      }]}})})
    ])
  ],
  masters: [projectPage('Print furniture', [line('Editorial imprint', 'Imprint layer', 115)])],
  graphics: [projectPage('Reusable seal', [line('Proof stamp', 'Proof label', 115)])],
  stories: {[thread]: story},
  storyStyles: {[thread]: [
    {start: 0, end: 7, font: 1, color: 0x12684f},
    {start: story.lastIndexOf('Reserve'), end: story.lastIndexOf('Reserve') + 7, font: 2}
  ]},
  tables: {[table]: {name: 'Monthly readings', fontSize: 10, padding: 7, rowHeight: 24, stripe: true,
    headerFill: '#294735', headerText: '#ffffff',
    columns: [{id: labelColumn, label: 'Month', weight: 1, align: 'left'},
      {id: valueColumn, label: 'Reading', weight: 1, align: 'left'}],
    rows: [['April', '12']]}}
};
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(12000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const paper = page.locator('#paper');
  const button = name => page.getByRole('button', {name, exact: true});
  const result = pattern => page.locator('#find-results button').filter({hasText: pattern});
  const count = page.locator('#find-count');
  const waitForCount = expected => page.waitForFunction(text => document.getElementById('find-count')?.textContent === text, expected);
  const canvasText = value => paper.getByText(value, {exact: true});
  const query = page.getByRole('searchbox', {name: 'Find text'});
  const replacement = page.getByRole('textbox', {name: 'Replace with'});

  await page.goto(url);
  await canvasText('The Grid').waitFor();
  await button('Find').click();
  await query.fill('The Grid');
  await query.press('Enter');
  assert.equal(await paper.locator('[data-grip]').count(), 8);
  assert.equal(await paper.locator('.find-highlight').count(), 1);
  await query.press('Escape');

  await page.locator('#open-file').setInputFiles({
    name: 'find-proof.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(fixture))
  });
  await page.getByText('Project opened', {exact: true}).waitFor();
  await page.keyboard.press('Control+f');
  await query.fill('reserve grows');
  await query.press('Enter');
  assert.match(await page.locator('#page-meta').textContent(), /2 of 2/);
  await canvasText('reserve grows.').waitFor();
  assert.equal(await paper.locator('.find-highlight').count(), 1);
  await waitForCount('1 of 1 match');
  await query.fill('Editorial imprint');
  await query.press('Enter');
  await canvasText('Editorial imprint').waitFor();
  assert.match(await page.locator('#page-label').textContent(), /Master \/ Print furniture/);
  await query.fill('Proof stamp');
  await query.press('Enter');
  await canvasText('Proof stamp').waitFor();
  assert.match(await page.locator('#page-label').textContent(), /Graphic \/ Reusable seal/);
  await query.fill('');
  assert.equal(await paper.locator('.find-highlight').count(), 0);

  await query.fill('Reserve');
  await page.getByRole('checkbox', {name: 'Whole words'}).check();
  await waitForCount('6 matches');
  await page.getByRole('checkbox', {name: 'Match case'}).check();
  await waitForCount('5 matches');
  await query.press('Shift+Enter');
  await waitForCount('5 of 5 matches');
  await button('Next match').click();
  await waitForCount('1 of 5 matches');
  assert.match(await page.locator('#page-meta').textContent(), /1 of 2/);

  await replacement.fill('😀');
  await button('Replace all').click();
  await page.locator('#find-error').filter({hasText: 'characters unavailable'}).waitFor();
  await waitForCount('1 of 5 matches');
  await canvasText('Reserve deck').waitFor();

  await replacement.fill('Buffer');
  await button('Replace all').click();
  await page.getByRole('status').filter({hasText: '4 matches replaced'}).waitFor();
  await count.filter({hasText: '1 match'}).waitFor();
  await canvasText('Buffer deck').waitFor();
  await canvasText('Reserve archived').waitFor();
  assert.equal(await canvasText('Buffer').getAttribute('fill'), '#12684f');

  await button('Undo').click();
  await count.filter({hasText: '5 matches'}).waitFor();
  await canvasText('Reserve deck').waitFor();
  await button('Redo').click();
  await canvasText('Buffer deck').waitFor();

  await query.fill('12 °C');
  const sourceValue = result(/Read only/);
  await sourceValue.click();
  assert.equal(await paper.locator('.find-highlight').count(), 1);
  assert.equal(await button('Replace').isDisabled(), true);
  assert.equal(await button('Replace all').isDisabled(), true);
  assert.match(await page.locator('#page-meta').textContent(), /2 of 2/);
  await query.fill('warmed');
  await query.press('Enter');
  await replacement.fill('cooled');
  await button('Replace').click();
  assert.match((await paper.locator('text').allTextContents()).join(' '), /Buffer measured 12 °C and reservoir cooled/);
  assert.equal(await canvasText('Buffer').getAttribute('font-family'), 'ReportSerif');

  const pending = page.waitForEvent('download');
  await button('Save project').click();
  const path = await (await pending).path();
  const saved = JSON.parse(await readFile(path, 'utf8'));
  assert.equal(saved.stories[thread], 'Buffer ready.\nreserve grows.\nEnd of Buffer.');
  assert.deepEqual(saved.storyStyles[thread].map(({start, end}) => saved.stories[thread].slice(start, end)), ['Buffer', 'Buffer']);
  assert.equal(saved.pages[0].items[1].name, 'Named deck layer');
  assert.equal(saved.pages[1].items[1].textBlock.dataText.source, 'Buffer measured {{1}} °C and reservoir cooled.');
  assert.equal(saved.pages[1].items[1].textBlock.dataText.fields[0].tableId, table);

  await page.locator('#open-file').setInputFiles({name: 'edited.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(saved))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  await query.fill('cooled');
  await query.press('Enter');
  await waitForCount('1 of 1 match');
  const exported = page.waitForEvent('download');
  await button('Export PDF').click();
  assert.ok((await exported).suggestedFilename().endsWith('.pdf'));
  assert.deepEqual(errors, []);
  console.log('Find and replace verified across real report copy, styled linked stories, locked labels, and inline data with undo, reopen, and native PDF export.');
} finally {
  await browser.close();
}
