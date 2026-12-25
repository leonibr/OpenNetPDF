import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Edit text on page'});
  const source = dialog.getByRole('textbox', {name: 'Page text'});
  const height = page.getByRole('spinbutton', {name: 'Frame height (pt)', exact: true});

  async function select(word) {
    await source.evaluate((input, word) => {
      const start = input.value.indexOf(word);
      if (start < 0) throw Error('Selection text missing');
      input.focus();
      input.setSelectionRange(start, start + word.length);
    }, word);
  }

  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 10000});
    await button(name).click();
    const target = join(output, filename);
    await (await pending).saveAs(target);
    return target;
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  await button('New').click();
  await page.getByLabel('Report title').fill('Styled text proof');
  await button('Create report').click();
  await button('Text').click();
  const box = await paper.boundingBox();
  await page.mouse.click(box.x + 80, box.y + 92);
  await text('New text').dblclick();
  await dialog.waitFor();
  const frameLeft = await paper.locator('polygon.selection-rect').evaluate(outline => {
    const {x, y} = outline.getBBox();
    return new DOMPoint(x, y).matrixTransform(outline.getScreenCTM()).x;
  });
  const left = await dialog.evaluate(element => parseFloat(element.style.left));
  const viewportWidth = await page.evaluate(() => window.innerWidth);
  assert.ok(Math.abs(left - Math.max(12, Math.min(viewportWidth - 360, frameLeft))) < 1);
  await source.fill('Energy review\nReserve remained stable\nCapacity increased');
  await select('Energy');
  await source.press('Control+b');
  assert.equal(await text('Energy').getAttribute('font-family'), 'ReportBold');
  await dialog.getByRole('combobox', {name: 'Selection size'}).selectOption('1.5');
  assert.equal(await text('Energy').getAttribute('font-size'), '36');
  await dialog.getByLabel('Selection color').fill('#12684f');
  assert.equal(await text('Energy').getAttribute('fill'), '#12684f');
  await select('Capacity');
  await dialog.getByRole('combobox', {name: 'Selection font'}).selectOption('2');
  await button('Apply').click();

  await height.fill('69');
  await height.press('Tab');
  assert.equal(await text('Capacity').count(), 0);
  await button('Continue on next page').click();
  await text('Capacity').waitFor();
  assert.equal(await text('Capacity').getAttribute('font-family'), 'ReportSerif');

  await text('Capacity').dblclick();
  await select('Reserve');
  await source.press('Home');
  await source.press('Q');
  await text('Capacity').waitFor();
  assert.equal(await text('Capacity').getAttribute('font-family'), 'ReportSerif');
  await button('Apply').click();

  await text('Capacity').dblclick();
  await select('Capacity');
  await button('Clear style').click();
  await text('Capacity increased').waitFor();
  await source.press('Escape');
  await dialog.waitFor({state: 'hidden'});
  await text('Capacity').waitFor();
  assert.equal(await text('Capacity').getAttribute('font-family'), 'ReportSerif');

  await download('Export PDF', 'studio-text-style.pdf');
  const file = await download('Save project', 'studio-text-style.folio.json');
  const project = JSON.parse(await readFile(file, 'utf8'));
  const [thread] = Object.keys(project.stories);
  assert.equal(project.storyStyles[thread].length, 2);
  assert.equal(project.stories[thread].slice(project.storyStyles[thread][1].start,
    project.storyStyles[thread][1].end), 'Capacity');
  await page.locator('#open-file').setInputFiles(file);
  await text('Energy').waitFor();
  assert.equal(await text('Energy').getAttribute('fill'), '#12684f');
  assert.equal(await text('Energy').getAttribute('font-size'), '36');
  await button('2 · Continued').click();
  assert.equal(await text('Capacity').getAttribute('font-family'), 'ReportSerif');

  for (const cover of [
    {id: 'the-grid-at-dusk', title: 'The Grid at Dusk', paragraph: 'The quarter beat its energy plan, yet 28 calm evenings still fell short of schedule.',
      phrase: '28 calm evenings', color: '#f5bf77', bold: true},
    {id: 'how-a-leaf-learns-summer', title: 'How a leaf learns summer', paragraph: 'Three bays of spinach, two weights of shade cloth and one hot spell.',
      phrase: 'one hot spell', color: '#286542'}
  ]) {
    await page.locator('#template').selectOption(cover.id);
    await page.waitForFunction(title => document.getElementById('feedback').textContent === title, cover.title);
    await button('Layers').click();
    await button(cover.paragraph).click();
    await button('Edit on page').click();
    await select(cover.phrase);
    if (cover.bold) await button('Bold').click();
    await dialog.getByLabel('Selection color').fill(cover.color);
    await button('Apply').click();
    const painted = paper.locator('text[fill="' + cover.color + '"]');
    assert.ok((await painted.allTextContents()).join(' ').includes(cover.phrase));
    await download('Export PDF', cover.id + '-styled-cover.pdf');
    await download('Save project', cover.id + '-styled-cover.folio.json');
  }
  assert.deepEqual(errors, []);
  console.log('Inline typography verified: live formatting, mixed size and color, linked-page reflow, edit tracking, cancel, portable project, and PDF.');
} finally {
  await browser.close();
}
