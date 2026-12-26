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
  const button = name => page.getByRole('button', {name, exact: true});
  const box = name => page.getByRole('combobox', {name, exact: true});
  const paper = page.locator('#paper');
  const selectedPage = page.locator('#page-label');

  async function name(value) {
    const input = page.getByRole('textbox', {name: 'Page name', exact: true});
    await input.fill(value);
    await input.press('Tab');
  }
  async function point(x, y) {
    return paper.locator(':scope > svg').evaluate((root, [x, y]) => {
      const value = new DOMPoint(x, y).matrixTransform(root.getScreenCTM());
      return [value.x, value.y];
    }, [x, y]);
  }
  async function drawArea(x, y, width, height) {
    await button('Link area').click();
    await page.mouse.move(...await point(x, y));
    await page.mouse.down();
    await page.mouse.move(...await point(x + width, y + height), {steps: 6});
    await page.mouse.up();
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 14000});
    await button(name).click();
    const file = join(output, filename);
    await (await pending).saveAs(file);
    return file;
  }
  async function jump(name) {
    await paper.getByRole('link', {name: 'Go to ' + name, exact: true}).click();
    assert.ok((await selectedPage.textContent()).startsWith(name));
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await box('Bookmark level').selectOption('1');
  await button('2 · Page 2').click();
  await name('Evening dispatch');
  await box('Bookmark level').selectOption('1');
  await button('3 · Page 3').click();
  await name('Battery trial');
  await box('Bookmark level').selectOption('2');
  await button('1 · Cover').click();

  await button('Layers').click();
  await button('The Grid').click();
  await button('Add page link').click();
  await box('Link destination').selectOption({label: '2 · Evening dispatch'});
  const readTitleLink = async file => {
    const path = await download('Save project', file);
    const project = JSON.parse(await readFile(path, 'utf8'));
    return project.pages[0].items.find(item => item.name === 'The Grid').link;
  };
  const originalLink = await readTitleLink('original-link.folio.json');
  const titleSize = page.getByRole('spinbutton', {name: 'Size (pt)', exact: true});
  await titleSize.fill(String(Number(await titleSize.inputValue()) / 2));
  await titleSize.press('Tab');
  await button('Fit link to object').click();
  const fittedLink = await readTitleLink('fitted-link.folio.json');
  assert.ok(fittedLink.width < originalLink.width);
  assert.equal(fittedLink.target, originalLink.target);
  await button('Undo').click();
  await button('Undo').click();
  await drawArea(30, 237, 372, 92);
  await box('Link destination').selectOption({label: '3 · Battery trial'});
  assert.equal(await paper.locator('.link-edit-area').count(), 1);
  await button('Preview links').click();
  await jump('Battery trial');
  await button('Move up').click();
  await button('Outline').click();
  await button('Cover').click();
  await jump('Evening dispatch');
  assert.match(await selectedPage.textContent(), /3$/);
  await button('Undo').click(); // Restore the original order, retaining link IDs.
  await button('Preview links').click();
  await button('Outline').click();
  await button('Battery trial').click();
  await button('Delete page').click();
  await button('Export PDF').click();
  await page.getByRole('button', {name: /Link area.*Missing link destination/}).click();
  await button('Undo').click();

  const projectPath = await download('Save project', 'the-grid-at-dusk-navigation.folio.json');
  const saved = JSON.parse(await readFile(projectPath, 'utf8'));
  assert.equal(saved.pages[2].id, saved.pages[0].items.find(item => item.kind === 'link').link.target);
  assert.deepEqual(saved.pages.map(entry => entry.bookmark), [1, 1, 2]);
  await download('Export PDF', 'the-grid-at-dusk-navigation.pdf');
  await page.locator('#open-file').setInputFiles(projectPath);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('Preview links').click();
  await jump('Evening dispatch');

  await button('New').click();
  await page.getByLabel('Report title').fill('Navigation and bleed');
  await button('Create report').click();
  await button('Pages').click();
  await button('+ Add page').click();
  await page.waitForFunction(() => {
    const heading = document.querySelector('#page-label');
    return heading?.textContent.trim().startsWith('Untitled page') && [...document.querySelectorAll('folio-page-properties label')]
      .some(label => label.querySelector('span')?.textContent === 'Page name'
        && label.querySelector('input')?.value === 'Untitled page');
  });
  await name('Destination');
  await button('2 · Destination').waitFor();
  await box('Bookmark level').selectOption('1');
  await button('1 · Page 1').click();
  const first = page.getByRole('spinbutton', {name: 'First page number', exact: true});
  await first.fill('5');
  await first.press('Tab');
  await page.locator('summary').getByText('Page layout', {exact: true}).click();
  await page.getByRole('checkbox', {name: 'Print crop marks'}).check();
  await drawArea(72, 88, 140, 40);
  await box('Link destination').selectOption({label: '2 · Destination'});
  await button('Masters').click();
  await button('+ New master').click();
  await drawArea(390, 725, 110, 25);
  await box('Link destination').selectOption({label: '1 · Page 1'});
  await button('Back to page').click();
  await box('Page master').selectOption({label: 'Master 1'});
  await button('Apply master to all pages').click();
  await button('2 · Destination').click();
  await button('Preview links').click();
  await jump('Page 1');
  await jump('Destination');
  await download('Export PDF', 'studio-navigation-bleed.pdf');
  assert.deepEqual(errors, []);
  console.log('Navigation verified: fitted object links, drawn links, preview, bookmark levels, stable page reordering, missing targets, portable project, and print-layout PDF export.');
} finally {
  await browser.close();
}
