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
  const paper = page.locator('#paper');
  const input = page.getByRole('textbox', {name: 'Text on canvas'});
  const overlay = page.locator('#line-editor');
  const baseline = text => paper.getByText(text, {exact: true}).evaluate(element => {
    const {a, b, c, d, e, f} = element.getScreenCTM();
    return [a, b, c, d, e, f];
  });
  const download = async (name, filename) => {
    const pending = page.waitForEvent('download');
    await button(name).click();
    const path = join(output, filename);
    await (await pending).saveAs(path);
    return path;
  };

  await page.goto(url);
  const title = paper.getByText('The Grid', {exact: true});
  await title.waitFor();
  const originalTitle = await baseline('The Grid');
  await title.dblclick({position: {x: 16, y: 40}});
  await input.waitFor();
  assert.equal(await input.inputValue(), 'The Grid');
  const matrix = await overlay.evaluate(element => {
    const {a, b, c, d, e} = new DOMMatrix(getComputedStyle(element).transform);
    return [a, b, c, d, e];
  });
  assert.ok(matrix.every((value, index) => Math.abs(value - originalTitle[index]) < 0.001));
  await page.screenshot({path: join(output, 'studio-in-place-title.png')});

  await input.fill('Waiting for edit');
  await paper.getByText('Waiting for edit', {exact: true}).waitFor();
  await input.press('Escape');
  await title.waitFor();

  await button('Layers').click();
  await button('The Grid').click();
  await button('Edit on page').click();
  await input.fill('Invalid 🙂');
  assert.equal(await input.getAttribute('aria-invalid'), 'true');
  await input.press('Enter');
  assert.equal(await overlay.isVisible(), true);
  await input.fill('Our Grid');
  assert.equal(await input.getAttribute('aria-invalid'), 'false');
  await input.press('Enter');
  await overlay.waitFor({state: 'hidden'});
  await button('Our Grid').waitFor();
  assert.deepEqual(await baseline('Our Grid'), originalTitle);
  await button('Undo').click();
  await title.waitFor();
  await button('Redo').click();
  await paper.getByText('Our Grid', {exact: true}).waitFor();

  const originalWatermark = await baseline('FICTIONAL REPORT');
  await button('FICTIONAL REPORT').click();
  await page.keyboard.press('F2');
  await input.waitFor();
  const rotation = await overlay.evaluate(element => {
    const transform = new DOMMatrix(getComputedStyle(element).transform);
    return [transform.b, transform.c];
  });
  assert.ok(rotation.every(value => Math.abs(value) > 0.1));
  await input.fill('FICTIONAL REVIEW');
  await input.press('Enter');
  await overlay.waitFor({state: 'hidden'});
  await button('FICTIONAL REVIEW').waitFor();
  assert.deepEqual(await baseline('FICTIONAL REVIEW'), originalWatermark);

  const project = await download('Save project', 'the-grid-at-dusk-edited-title.folio.json');
  const data = JSON.parse(await readFile(project, 'utf8'));
  assert.equal(data.pages[0].items.find(item => item.name === 'Our Grid').kind, 'text');
  assert.equal(data.pages[0].items.find(item => item.name === 'FICTIONAL REVIEW').kind, 'watermark');
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.deepEqual(await baseline('Our Grid'), originalTitle);
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-edited-title.png')});
  const pdf = await download('Export PDF', 'the-grid-at-dusk-edited-title.pdf');
  assert.ok((await readFile(pdf)).subarray(0, 5).equals(Buffer.from('%PDF-')));
  await page.locator('#template').selectOption('how-a-leaf-learns-summer');
  const caption = paper.getByText('Field notebook', {exact: true});
  await caption.waitFor();
  const originalCaption = await baseline('Field notebook');
  await button('Layers').click();
  await button('Field notebook').click();
  await button('Edit on page').click();
  await input.fill('Field notes · 2026');
  await input.press('Enter');
  await overlay.waitFor({state: 'hidden'});
  await button('Field notes · 2026').waitFor();
  assert.deepEqual(await baseline('Field notes · 2026'), originalCaption);
  await download('Save project', 'how-a-leaf-learns-summer-edited-caption.folio.json');
  await download('Export PDF', 'how-a-leaf-learns-summer-edited-caption.pdf');
  assert.deepEqual(errors, []);
  console.log('In-place text verified: original baselines, rotated watermark, cancellation, undo/redo, validation, project reopen, and export.');
} finally {
  await browser.close();
}
