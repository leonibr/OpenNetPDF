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
  const title = 'Résumé — São Paulo';
  const copy = '“Café” — Łódź at 23°C · €5';
  const trailing = 'Demain — à bientôt.';
  const findText = value => paper.locator('text').filter({hasText: value});

  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    await button(name).click();
    const target = join(output, filename);
    await (await pending).saveAs(target);
    return target;
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  await button('Layers').click();
  await button('The Grid').click();
  const line = page.getByRole('textbox', {name: 'Text', exact: true});
  await line.fill('“Cafe\u0301”');
  await line.press('Tab');
  await text('“Café”').waitFor();
  const lineFont = page.getByRole('combobox', {name: 'Font', exact: true});
  const supported = await lineFont.inputValue();
  assert.notEqual(supported, '2');
  await lineFont.selectOption('2');
  await page.getByRole('status').filter({hasText: 'This font is missing characters'}).waitFor();
  assert.equal(await lineFont.inputValue(), supported);
  assert.equal(await line.inputValue(), '“Café”');
  await button('Pages').click();

  await button('New').click();
  await page.getByLabel('Report title').fill(title);
  await button('Create report').click();
  await button('Text').click();
  const box = await paper.boundingBox();
  await page.mouse.click(box.x + 75, box.y + 104);
  await text('New text').dblclick();
  await source.fill('“Cafe\u0301” — Łódź at 23°C · €5\n' + trailing);
  assert.equal(await source.inputValue(), copy + '\n' + trailing);
  await findText('“Café”').waitFor();
  await source.fill(copy + ' 🙂');
  assert.equal(await button('Apply').isDisabled(), true);
  await source.fill(copy + '\n' + trailing);
  await button('Apply').click();

  await page.getByRole('combobox', {name: 'Font', exact: true}).selectOption('2');
  assert.equal(await text('“Café”').getAttribute('font-family'), 'ReportSans');
  assert.equal(await findText('at').first().getAttribute('font-family'), 'ReportSerif');
  const height = page.getByRole('spinbutton', {name: 'Frame height (pt)'});
  await height.fill('58');
  await height.press('Tab');
  await button('Continue on next page').click();
  await findText('bientôt.').waitFor();
  await button('Insert page field').click();
  await page.getByRole('combobox', {name: 'Font', exact: true}).selectOption('2');
  await page.getByRole('combobox', {name: 'Field content', exact: true}).selectOption('title');
  assert.equal(await text(title).getAttribute('font-family'), 'ReportSans');

  await download('Export PDF', 'studio-unicode.pdf');
  const projectPath = await download('Save project', 'studio-unicode.folio.json');
  const project = JSON.parse(await readFile(projectPath, 'utf8'));
  assert.equal(Object.values(project.stories)[0], copy + '\n' + trailing);
  await page.locator('#open-file').setInputFiles(projectPath);
  await text('“Café”').waitFor();
  await button('2 · Continued').click();
  await text(title).waitFor();
  assert.deepEqual(errors, []);
  console.log('Publication text verified: normalization, Latin accents, punctuation, font fallback, continuation, Unicode page fields, editable project, and native PDF.');
} finally {
  await browser.close();
}
