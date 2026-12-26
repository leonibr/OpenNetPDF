import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const property = label => page.getByLabel(label, {exact: true});
  const choices = name => page.getByRole('combobox', {name, exact: true});
  async function set(label, value) {
    const input = property(label);
    await input.fill(value);
    await input.press('Tab');
  }
  async function download(name, filename) {
    const received = page.waitForEvent('download');
    await button(name).click();
    const path = join(output, filename);
    await (await received).saveAs(path);
    return path;
  }

  await page.goto(baseUrl);
  await text('The Grid').waitFor();
  await button('Masters').click();
  await button('+ New master').click();
  await set('Master name', 'Report furniture');
  await button('Insert page field').click();
  await choices('Field content').selectOption('folio');
  await set('Prefix', 'Folio ');
  await text('Folio 1 of 3').waitFor();
  await button('Insert page field').click();
  await choices('Field content').selectOption('page-name');
  await choices('Alignment').selectOption('left');
  await choices('Master placement').selectOption('under');
  await set('Prefix', 'Section ');
  await set('X (pt)', '36');
  await set('Y (pt)', '746');
  await button('Back to page').click();

  await choices('Page master').selectOption({label: 'Report furniture'});
  await button('Apply master to all pages').click();
  await set('First page number', '5');
  await text('Folio 5 of 7').waitFor();
  assert.equal(await paper.locator('[data-item]').filter({hasText: 'Folio 5 of 7'}).count(), 0);
  const layers = paper.locator('.master-layer');
  assert.equal(await layers.count(), 2);
  assert.match(await layers.first().textContent(), /^Section /);
  assert.equal(await layers.last().textContent(), 'Folio 5 of 7');
  await button('Move down').click();
  await text('Folio 6 of 7').waitFor();
  await page.locator('[data-action=undo]').click();
  await text('Folio 5 of 7').waitFor();

  await button('+ Add page').click();
  await set('Page name', 'Master verification');
  await text('Section Master verification').waitFor();
  await text('Folio 6 of 8').waitFor();
  await page.screenshot({path: join(output, 'studio-master.png')});
  const path = await download('Save project', 'studio-master.folio.json');
  const project = JSON.parse(await readFile(path, 'utf8'));
  assert.equal(project.masters.length, 1);
  assert.equal(project.masters[0].items.length, 2);
  assert.ok(project.pages.every(entry => entry.masterId === project.masters[0].id));

  await page.locator('#open-file').setInputFiles(path);
  await text('Folio 5 of 8').waitFor();
  await button('Edit master').click();
  await button('Delete master').click();
  await text('Folio 5 of 8').waitFor({state: 'detached'});
  await page.locator('[data-action=undo]').click();
  await button('Return to report').click();
  await text('Folio 5 of 8').waitFor();
  await download('Export PDF', 'studio-master.pdf');
  assert.deepEqual(errors, []);
  console.log('Page masters verified: editing, underlay and overlay preview, page ordering, inheritance, undo, project reopening, and PDF export.');
} finally {
  await browser.close();
}
