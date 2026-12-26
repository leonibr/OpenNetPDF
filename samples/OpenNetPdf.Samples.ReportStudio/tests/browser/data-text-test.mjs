import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {assemblyControls} from '../../scripts/reports/report-assembly.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(8000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const {paper, button, glyph, dataField, download} = assemblyControls(page, output);
  const id = randomUUID;
  const tableId = id(), label = id(), value = id();
  const story = 'The first run measured {{1}} °C. The gap was 3 °C.';
  const fixture = {
    title: 'Live reading note',
    pages: [{id: id(), name: 'Readings', width: 612, height: 792, items: [{
      id: id(), kind: 'paragraph', name: 'Readout', x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: [],
      textBlock: {text: '', x: 40, baseline: 124, width: 528, height: 90, size: 18, leading: 24, font: 0,
        color: 0x192940, dataText: {source: story, fields: [{
          id: 1, tableId, labelColumn: label, valueColumn: value, rowLabel: 'First', kind: 'cell'
        }]}}
    }]}],
    tables: {[tableId]: {name: 'Thermal readings', fontSize: 10, padding: 7, rowHeight: 24, stripe: true,
      headerFill: '#294735', headerText: '#ffffff',
      columns: [{id: label, label: 'Run', weight: 1, align: 'left'}, {id: value, label: 'Reading', weight: 1, align: 'left'}],
      rows: [['First', '8'], ['Second', '11']]}}
  };
  const match = async (expression) => assert.match((await paper.locator('text').allTextContents()).join(''), expression);
  async function updateReading(number) {
    await button('Edit Thermal readings').click();
    const sheet = page.getByRole('dialog', {name: 'Edit table data'});
    await sheet.getByRole('textbox', {name: 'Row 1, column 2', exact: true}).fill(number);
    await sheet.evaluate(dialog => {
      dialog.dataset.testClosed = 'false';
      dialog.addEventListener('close', () => {dialog.dataset.testClosed = 'true';}, {once: true});
    });
    await button('Apply').click();
    await page.locator('#table-cells[data-test-closed="true"]').waitFor({state: 'attached'});
  }

  await page.goto(url);
  await glyph('The Grid').waitFor();
  await page.locator('#open-file').setInputFiles({
    name: 'readings.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(fixture))
  });
  await page.getByText('Project opened', {exact: true}).waitFor();
  await paper.locator('text').first().click();
  await dataField('3', {table: 'Thermal readings', label: 'Run', column: 'Reading', row: 'First', other: 'Second', kind: 'gap'});
  await match(/The first run measured 8 °C\. The gap was 3 °C\./);

  await button('Edit on page').click();
  const source = page.getByRole('textbox', {name: 'Page text', exact: true});
  assert.match(await source.inputValue(), /first run measured \{\{1\}\}.*gap was \{\{2\}\}/);
  await source.evaluate(input => {
    const position = input.value.indexOf('{{1}}') + 2;
    input.focus();
    input.setSelectionRange(position, position + 1);
  });
  await page.getByRole('button', {name: 'Bold', exact: true}).click();
  await button('Apply').click();
  const reading = paper.locator('text').filter({hasText: /^8$/});
  await reading.waitFor();
  assert.equal(await reading.getAttribute('font-family'), 'ReportBold');

  await updateReading('13');
  await match(/measured 13 °C\. The gap was 2 °C/);
  assert.equal(await paper.locator('text').filter({hasText: /^13$/}).getAttribute('font-family'), 'ReportBold');

  await updateReading('');
  await match(/measured — °C\. The gap was — °C/);
  await button('Export PDF').click();
  await page.getByRole('dialog', {name: 'Review export'}).getByRole('button', {name: /unique source row/}).click();
  await button('Undo').click();
  await match(/measured 13 °C\. The gap was 2 °C/);

  await button('Edit field 2').click();
  const dialog = page.getByRole('dialog', {name: 'Edit data field'});
  await dialog.getByRole('combobox', {name: 'Calculation', exact: true}).selectOption('difference');
  await dialog.getByRole('button', {name: 'Apply field'}).click();
  await match(/The gap was 2 °C/);

  const file = await download('Save project', 'studio-live-data-text.folio.json');
  const saved = JSON.parse(await readFile(file, 'utf8'));
  const paragraph = saved.pages[0].items[0].textBlock;
  assert.equal(paragraph.dataText.fields[1].kind, 'difference');
  assert.equal(paragraph.dataText.styles[0].start, paragraph.dataText.source.indexOf('{{1}}'));

  await paper.locator('text').first().click();
  await page.keyboard.press('Control+c');
  await button('New').click();
  await page.getByLabel('Report title').fill('Copied data text');
  await button('Create report').click();
  await page.keyboard.press('Control+v');
  await paper.getByText('The first run measured', {exact: false}).waitFor();
  await match(/measured 13 °C/);
  const copied = JSON.parse(await readFile(await download('Save project', 'studio-live-data-text-copy.folio.json'), 'utf8'));
  const copiedId = copied.pages[0].items[0].textBlock.dataText.fields[0].tableId;
  assert.notEqual(copiedId, tableId);
  assert.ok(copied.tables[copiedId]);

  await button('New').click();
  await page.getByLabel('Report title').fill('Imported data text');
  await button('Create report').click();
  await page.locator('#import-pages-file').setInputFiles(file);
  await page.getByRole('dialog', {name: 'Import report pages'}).getByRole('button', {name: 'Import selected pages'}).click();
  await page.getByText('Page imported', {exact: true}).waitFor();
  await match(/measured 13 °C\. The gap was 2 °C/);
  await download('Export PDF', 'studio-live-data-text.pdf');

  await paper.locator('text').first().click();
  const sourceBox = page.getByRole('textbox', {name: 'Text', exact: true});
  await sourceBox.fill('Thermal readings\n{{1}} degrees\nThe gap was {{2}}');
  await sourceBox.press('Tab');
  const height = page.getByRole('spinbutton', {name: 'Frame height (pt)', exact: true});
  await height.fill('26');
  await height.press('Tab');
  await button('Continue on next page').click();
  await match(/13 degreesThe gap was 2/);
  await updateReading('15');
  await match(/15 degreesThe gap was 4/);
  await dataField('degrees', {table: 'Thermal readings', label: 'Run', column: 'Reading', row: 'Second'});
  await match(/15 11The gap was 4/);
  await button('Undo').click();
  await button('Find').click();
  const query = page.getByRole('searchbox', {name: 'Find text', exact: true});
  await query.fill('15');
  await query.press('Enter');
  assert.equal(await button('Replace').isDisabled(), true, 'A resolved story field is read-only in search');
  await query.fill('degrees');
  await query.press('Enter');
  await page.getByRole('textbox', {name: 'Replace with'}).fill('units');
  await button('Replace').click();
  await match(/15 unitsThe gap was 4/);
  await button('Undo').click();
  await button('Close find panel').click();
  const linkedPath = await download('Save project', 'studio-linked-data-text.folio.json');
  const linked = JSON.parse(await readFile(linkedPath, 'utf8'));
  const thread = linked.pages[1].items[0].textBlock.thread;
  const sourceId = linked.storyFields[thread][0].tableId;
  assert.equal(linked.stories[thread], 'Thermal readings\n{{1}} degrees\nThe gap was {{2}}');
  assert.equal(linked.storyFields[thread].length, 2);
  await button('Go to previous frame').click();
  await button('Split story after frame').click();
  await match(/Thermal readings/);
  await button('Edit Thermal readings').waitFor({state: 'hidden'});
  await button('Undo').click();
  await button('Go to next frame').click();
  await match(/15 degreesThe gap was 4/);

  await button('New').click();
  await page.getByLabel('Report title').fill('Imported linked data story');
  await button('Create report').click();
  await page.locator('#import-pages-file').setInputFiles(linkedPath);
  const importDialog = page.getByRole('dialog', {name: 'Import report pages'});
  await importDialog.getByRole('checkbox', {name: '1 · Page 1', exact: true}).uncheck();
  await importDialog.getByRole('button', {name: 'Import selected pages'}).click();
  await page.getByText('2 pages imported', {exact: true}).waitFor();
  const imported = JSON.parse(await readFile(await download('Save project', 'studio-linked-data-text-import.folio.json'), 'utf8'));
  const importedThread = imported.pages[1].items[0].textBlock.thread;
  const importedSource = imported.storyFields[importedThread][0].tableId;
  assert.notEqual(importedThread, thread);
  assert.notEqual(importedSource, sourceId);
  assert.ok(imported.tables[importedSource]);
  await button('Pages').click();
  await button('3 · Continued').click();
  await paper.locator('text').first().click();
  await button('Detach data fields').click();
  await match(/15 degreesThe gap was 4/);
  await button('Edit Thermal readings').waitFor({state: 'hidden'});
  assert.deepEqual(errors, []);
  console.log('Inline data fields verified with styled runs, live linked stories, split and undo, portable sources, and PDF export.');
} finally {
  await browser.close();
}
