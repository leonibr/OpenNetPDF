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
  page.setDefaultTimeout(10000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const number = name => page.getByRole('spinbutton', {name, exact: true});
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const specimen = label => paper.locator('[data-item]').filter({
    has: page.getByText(label, {exact: true})
  });
  const scorchMarks = label => specimen(label).locator('path[fill="#9a4a1c"]');

  async function set(name, value) {
    const input = number(name);
    await input.fill(value);
    await input.press('Tab');
  }
  async function showPlate() {
    await button('Pages').click();
    await button('2 · Page 2').click();
    await button('Layers').click();
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    pending.catch(() => {});
    const response = name === 'Export PDF' ? page.waitForResponse(candidate =>
      candidate.url().endsWith('/api/export') && candidate.request().method() === 'POST') : null;
    await button(name).click();
    if (response) {
      const exported = await response;
      if (!exported.ok()) assert.fail(await exported.text());
    }
    const path = join(output, filename);
    await (await pending).saveAs(path);
    return path;
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  await page.locator('#template').selectOption('how-a-leaf-learns-summer');
  await text('How a leaf').waitFor();
  await showPlate();
  await text('10.4 cm').waitFor();
  assert.equal(await scorchMarks('10.4 cm').count(), 6);
  const original = await page.request.get(url + '/api/templates/how-a-leaf-learns-summer');
  const baseline = await page.request.post(url + '/api/export', {data: await original.json()});
  assert.equal(baseline.status(), 200);
  const baselineFile = await download('Export PDF', 'how-a-leaf-learns-summer-specimen-baseline.pdf');
  assert.ok((await readFile(baselineFile)).equals(await baseline.body()), 'unchanged editor export must match the native template');

  await button('Open bay specimen').click();
  assert.equal(await number('Scale Y (%)').count(), 0);
  const priorLength = await number('Length (cm)').inputValue();
  await set('Length (cm)', '25.1');
  await page.getByRole('status').filter({hasText: 'Use 0.5–25 cm'}).waitFor();
  assert.equal(await number('Length (cm)').inputValue(), priorLength);
  await text(priorLength + ' cm').waitFor();
  await set('Length (cm)', '10.7');
  await text('10.7 cm').waitFor();
  await text('without shade').waitFor();
  const height = await specimen('10.7 cm').locator('path[fill="#a9a548"]').nth(1).evaluate(path => path.getBBox().height);
  assert.ok(Math.abs(height - 10.7 * 72 / 2.54) < .001);
  await button('Undo').click();
  await text('7.8 cm').waitFor();
  await text('under light shade').waitFor();
  await button('Redo').click();
  await text('10.7 cm').waitFor();

  await button('30% shade specimen').click();
  assert.equal(await number('Scorches per 100').getAttribute('readonly'), '');
  await button('Edit trial results').click();
  await set('Scorched, per 100 30% shade', '8.5');
  assert.equal(await scorchMarks('10.4 cm').count(), 9);
  assert.match((await paper.locator('text').allTextContents()).join(' '), /Partial spots show fractional rates/);
  const full = await scorchMarks('10.4 cm').first().getAttribute('d');
  const half = await scorchMarks('10.4 cm').last().getAttribute('d');
  assert.equal(full.split('L').length, 20);
  assert.equal(half.split('L').length, 22);
  await button('30% shade specimen').click();
  assert.equal(await number('Scorches per 100').inputValue(), '8.5');
  await button('Detach scorch counts').click();
  await set('Scorches per 100', '4');
  assert.equal(await scorchMarks('10.4 cm').count(), 4);
  await button('Link scorch counts').click();
  assert.equal(await scorchMarks('10.4 cm').count(), 9);

  const project = await download('Save project', 'how-a-leaf-learns-summer-linked-specimens.folio.json');
  const raw = JSON.parse(await readFile(project, 'utf8'));
  assert.equal(raw.pages[1].items.find(item => item.leafSpecimen?.bay === 0).leafSpecimen.lengthCm, 10.7);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await showPlate();
  await text('without shade').waitFor();
  assert.equal(await scorchMarks('10.4 cm').count(), 9);
  await paper.screenshot({path: join(output, 'how-a-leaf-learns-summer-linked-specimens.png')});
  await download('Export PDF', 'how-a-leaf-learns-summer-linked-specimens.pdf');
  await button('Pages').click();
  await button('3 · Page 3').click();
  assert.match((await paper.locator('text').allTextContents()).join(' '), /the open bay reached 35.6/);
  assert.match((await paper.locator('text').allTextContents()).join(' '), /It gave the most crop for the least water per kilogram/);

  assert.deepEqual(errors, []);
  console.log('Leaf specimens verified at physical size with linked full and fractional scorch marks, headline, undo, and export.');
} finally {
  await browser.close();
}
