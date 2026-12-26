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
  page.setDefaultTimeout(12000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const input = name => page.getByLabel(name, {exact: true});
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const navy = paper.locator('path[fill="#203e52"]');

  async function set(name, value) {
    const field = page.locator('#properties').getByLabel(name, {exact: true});
    await field.fill(value);
    await field.press('Tab');
  }
  async function create(title, landscape = false) {
    await button('New').click();
    await input('Report title').fill(title);
    if (landscape) {
      await page.getByRole('combobox', {name: 'Paper size', exact: true}).selectOption('a4');
      await page.getByRole('combobox', {name: 'Orientation', exact: true}).selectOption('landscape');
    }
    await button('Create report').click();
  }
  async function point(x, y) {
    return paper.locator(':scope > svg').evaluate((root, [x, y]) => {
      const at = new DOMPoint(x, y).matrixTransform(root.getScreenCTM());
      return [at.x, at.y];
    }, [x, y]);
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    await button(name).click();
    const target = join(output, filename);
    await (await pending).saveAs(target);
    return target;
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  await create('Reusable callout proof');
  await button('Rectangle').click();
  await page.mouse.move(...await point(72, 90));
  await page.mouse.down();
  await page.mouse.move(...await point(324, 198), {steps: 8});
  await page.mouse.up();
  await set('Path fill', '#203e52');
  await button('Text').click();
  await page.mouse.click(...await point(90, 144));
  await set('Text', 'Field notes');
  await set('Fill', '#ffffff');
  await button('Layers').click();
  await page.locator('#nav-scroll').getByRole('button', {name: 'Rectangle', exact: true}).click();
  await button('Field notes').click({modifiers: ['Shift']});
  const before = await text('Field notes').boundingBox();
  await button('Create reusable graphic').click();
  const after = await text('Field notes').boundingBox();
  assert.ok(Math.abs(before.x - after.x) < .1 && Math.abs(before.y - after.y) < .1);

  await button('Edit shared graphic').click();
  await set('Graphic name', 'Field callout');
  await button('Graphic library').click();
  assert.equal(await button('Place Field callout').isDisabled(), true);
  await page.getByRole('dialog', {name: 'Reusable graphics'}).getByRole('button', {name: 'Close', exact: true}).click();
  await button('Back to layout').click();
  await button('+ Add page').click();
  await button('Graphic library').click();
  await button('Place Field callout').click();
  await text('Field notes').waitFor();
  await button('Edit shared graphic').click();
  await button('Field notes').click();
  await set('Text', 'Field notes updated');
  await button('Return to layout').click();
  await text('Field notes updated').waitFor();
  await button('Pages').click();
  await button('1 · Page 1').click();
  await text('Field notes updated').waitFor();
  assert.equal(await navy.count(), 1);

  const projectPath = await download('Save project', 'studio-graphic.folio.json');
  const project = JSON.parse(await readFile(projectPath, 'utf8'));
  assert.equal(project.graphics.length, 1);
  assert.ok(project.pages.every(entry => entry.items[0].graphicId === project.graphics[0].id));
  await download('Export PDF', 'studio-graphic.pdf');

  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  await text('Field notes updated').click();
  await page.keyboard.press('Control+c');
  await create('Landscape shared art', true);
  await page.keyboard.press('Control+v');
  await text('Field notes updated').waitFor();
  const copy = await navy.boundingBox();
  await button('Detach from graphic').click();
  const detached = await navy.boundingBox();
  assert.ok(Math.abs(copy.x - detached.x) < .1 && Math.abs(copy.y - detached.y) < .1);
  await button('Ungroup').click();
  await button('Layers').click();
  await page.locator('#nav-scroll').getByRole('button', {name: 'Rectangle', exact: true}).click();
  await set('Path fill', '#4c246d');
  const revised = await paper.locator('path[fill="#4c246d"]').boundingBox();
  assert.ok(Math.abs(copy.y - revised.y) < .1);
  await download('Export PDF', 'studio-graphic-landscape.pdf');

  await page.locator('#template').selectOption('the-grid-at-dusk');
  await text('The Grid').waitFor();
  await button('Layers').click();
  await button('The Grid').click();
  await button('at Dusk').click({modifiers: ['Shift']});
  await button('Create reusable graphic').click();
  await download('Export PDF', 'the-grid-at-dusk-reusable-title.pdf');

  project.graphics[0].items = [{...project.pages[0].items[0]}];
  const invalid = await page.request.post(url + '/api/export', {data: project});
  assert.equal(invalid.status(), 400);
  assert.match(await invalid.text(), /cyclic reusable graphic reference/);
  assert.deepEqual(errors, []);
  console.log('Reusable artwork verified: shared editing across pages, portable graphic, landscape detachment, template conversion, and cyclic reference rejection.');
} finally {
  await browser.close();
}
