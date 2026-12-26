import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {packTemplateBundle} from '../../wwwroot/template-bundle.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const assets = process.env.STUDIO_ASSETS || 'artifacts/report-studio/assets';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(8000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Import report pages'});
  const paper = page.locator('#paper');
  const properties = page.locator('#properties');
  const text = value => paper.getByText(value, {exact: true});
  const id = randomUUID;
  const pageA = id(), pageB = id(), masterId = id(), graphicId = id(), storyId = id(), tableId = id();
  const styleId = id();
  const columns = ['Day', 'Harvest'].map(label => ({id: id(), label, weight: 1, align: 'left'}));
  const sourceRows = Array.from({length: 5}, (_, index) => ['Day ' + (index + 1), String(7 + index)]);
  const story = 'First entry\nSecond entry\nThird entry\nFourth entry\nFifth entry\nSixth entry';
  const entry = (kind, name, details = {}) => ({
    id: id(), kind, name, x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0, commands: [], ...details
  });
  const glyph = (value, x, y) => entry('text', value, {commands: [
    {op: 'rgb', values: [.12, .22, .32]},
    {op: 'text', values: [0, x, y, 12, value.length * 6], text: value}
  ]});
  const frame = order => entry('paragraph', 'Story frame', {textBlock: {
    text: '', thread: storyId, order, x: 36, baseline: 115, width: 250, height: 51, size: 12, leading: 18,
    font: 0, color: 0x192940, paragraphStyleId: styleId
  }});
  const table = order => entry('table', 'Reading table', {tableFrame: {tableId, x: 36, y: 200, width: 220, height: order ? 185 : 85, order}});
  const chart = entry('chart', 'Harvest series', {chart: {
    style: 'line', title: 'Harvest series', x: 280, y: 187, width: 258, height: 200, accent: '#2457d6', rows: [],
    binding: {tableId, category: columns[0].id, series: [{column: columns[1].id, color: '#2457d6'}], first: 1, limit: 10}
  }});

  async function fixtureFont(file) {
    return {id: id(), name: file.replace('.ttf', ''), data: (await readFile(join(assets, 'fonts', file))).toString('base64')};
  }
  async function download(name, file) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    const path = join(output, file);
    await (await pending).saveAs(path);
    return path;
  }
  async function openModel(model) {
    await page.locator('#open-file').setInputFiles({name: 'fixture.folio.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify(model))});
    await page.getByText('Project opened', {exact: true}).waitFor();
  }
  async function chooseSource(path, omitted = []) {
    await page.locator('#import-pages-file').setInputFiles(path);
    await dialog.waitFor();
    await dialog.locator('#import-page-choices input:focus').waitFor();
    for (const label of omitted) {
      const choice = dialog.getByRole('checkbox', {name: label, exact: true});
      await choice.press('Space');
      assert.equal(await choice.isChecked(), false);
    }
    await dialog.getByRole('button', {name: 'Import selected pages'}).press('Enter');
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  const fixture = {
    title: 'Portable pages', pages: [
      {id: pageA, name: 'Opening page', width: 612, height: 792, masterId, bookmark: 1,
        items: [frame(0), table(0), entry('graphic', 'Shared emblem', {graphicId})]},
      {id: pageB, name: 'Continuation', width: 612, height: 720, masterId, bookmark: 2,
        items: [frame(1), table(1), chart, entry('link', 'Return to opening', {
          link: {x: 35, y: 427, width: 120, height: 22, target: pageA}
        })]}
    ],
    fonts: [await fixtureFont('Lato-Bold.ttf')],
    paragraphStyles: [{id: styleId, name: 'Reading body', font: 0, size: 12, leading: 18, alignment: 'left', color: 0x192940}],
    tables: {[tableId]: {name: 'Five measurements', columns, rows: sourceRows, fontSize: 10, padding: 7,
      rowHeight: 24, stripe: true, headerFill: '#192b55', headerText: '#ffffff'}},
    stories: {[storyId]: story},
    storyStyles: {[storyId]: [{start: story.indexOf('Fourth'), end: story.indexOf('Fourth') + 6, font: 4, color: 0x25634d}]},
    masters: [{id: masterId, name: 'Report header', width: 612, height: 792, items: [glyph('PROJECT MASTER', 36, 750)]}],
    graphics: [{id: graphicId, name: 'Emblem', width: 150, height: 72, items: [glyph('SHARED EMBLEM', 0, 20)]}]
  };
  await openModel(fixture);
  const name = properties.getByRole('textbox', {name: 'Page name', exact: true});
  await name.fill('Opening page revised');
  await name.press('Tab'); // Render the table and keep the source's authoritative frame partitions.
  const sourcePath = await download('Save project', 'studio-import-source.folio.json');
  const source = JSON.parse(await readFile(sourcePath, 'utf8'));
  const sourceTail = source.pages[1].items.find(item => item.tableFrame).tableFrame;
  const tailStory = source.pages[1].items.find(item => item.textBlock).textBlock.text;
  assert.ok(sourceTail.first > 0 && tailStory.startsWith('Fourth'));

  const destination = {
    title: 'Destination report', fonts: [await fixtureFont('Spectral-Regular.ttf')],
    pages: [{id: id(), name: 'Cover', width: 612, height: 792, items: [glyph('Destination cover', 36, 750)]}]
  };
  await openModel(destination);
  const sourceBundle = await packTemplateBundle({project: source, schema: {}, sample: {}});
  await chooseSource({name: 'portable.folio.zip', mimeType: 'application/zip', buffer: Buffer.from(sourceBundle)},
    ['1 · Opening page revised']);
  await page.getByText('Page imported', {exact: true}).waitFor();
  await text('PROJECT MASTER').waitFor();
  await text('Harvest series').waitFor();
  const partialPath = await download('Save project', 'studio-import-partial.folio.json');
  const partial = JSON.parse(await readFile(partialPath, 'utf8'));
  const partialStory = partial.pages[1].items.find(item => item.textBlock).textBlock;
  const partialTable = partial.pages[1].items.find(item => item.tableFrame).tableFrame;
  const partialChart = partial.pages[1].items.find(item => item.chart).chart;
  assert.equal(partialStory.thread ?? null, null);
  assert.equal(partialStory.text, tailStory);
  assert.equal(partialStory.styles[0].font, 5);
  assert.deepEqual(partial.tables[partialTable.tableId].rows, sourceRows.slice(sourceTail.first, sourceTail.end));
  assert.deepEqual(partial.tables[partialChart.binding.tableId].rows, sourceRows);
  assert.equal(partial.pages[1].items.find(item => item.link).link.target, null);
  await button('Undo').click();
  await text('Destination cover').waitFor();

  await chooseSource(sourcePath);
  await page.getByText('2 pages imported', {exact: true}).waitFor();
  await text('PROJECT MASTER').waitFor();
  await text('SHARED EMBLEM').waitFor();
  const completePath = await download('Save project', 'studio-import-complete.folio.json');
  const saved = JSON.parse(await readFile(completePath, 'utf8'));
  const [cover, opening, continued] = saved.pages;
  assert.equal(cover.name, 'Cover');
  assert.equal(continued.height, 720);
  assert.notEqual(opening.masterId, masterId);
  assert.equal(opening.masterId, continued.masterId);
  assert.equal(continued.items.find(item => item.link).link.target, opening.id);
  const importedStory = continued.items.find(item => item.textBlock).textBlock.thread;
  assert.equal(saved.stories[importedStory], story);
  assert.notEqual(importedStory, storyId);
  assert.equal(saved.storyStyles[importedStory][0].font, 5);
  const importedTable = continued.items.find(item => item.tableFrame).tableFrame.tableId;
  assert.equal(continued.items.find(item => item.chart).chart.binding.tableId, importedTable);
  assert.notEqual(importedTable, tableId);
  assert.deepEqual(saved.tables[importedTable].rows, sourceRows);
  await page.locator('#open-file').setInputFiles(completePath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('3 · Continuation').click();
  await text('Harvest series').waitFor();
  const chartPosition = async () => text('Harvest series').evaluate(node =>
    new DOMPoint(0, 0).matrixTransform(node.ownerSVGElement.getScreenCTM().inverse().multiply(node.getScreenCTM())).y);
  const originalY = await chartPosition();
  const height = properties.getByRole('spinbutton', {name: 'Page height (pt)', exact: true});
  await height.fill('792');
  await height.press('Tab');
  assert.ok(Math.abs(await chartPosition() - originalY) < .001);
  await download('Export PDF', 'studio-import-complete.pdf');
  assert.deepEqual(errors, []);
  console.log('Page import verified with partial and full flow, editable shared data, remapped font and styles, masters, graphics, navigation, undo and native export.');
} finally {
  await browser.close();
}
