import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto(baseUrl);
  await page.locator('#paper text').filter({hasText: /^The Grid$/}).waitFor();
  await page.getByRole('button', {name: '3 · Page 3', exact: true}).click();
  await page.getByRole('button', {name: 'Add page'}).click();

  await page.getByRole('button', {name: 'Text', exact: true}).click();
  const paper = await page.locator('#paper').boundingBox();
  await page.mouse.move(paper.x + 70, paper.y + 80);
  await page.mouse.down();
  await page.mouse.move(paper.x + 320, paper.y + 143, {steps: 7});
  await page.mouse.up();

  await page.locator('#paper text').filter({hasText: /^New text$/}).dblclick();
  const dialog = page.getByRole('dialog', {name: 'Edit text on page'});
  const source = dialog.getByRole('textbox', {name: 'Page text'});
  const story = 'North field report\nWater testing notes\nThird line continues\nFourth line is here';
  await source.fill(story);
  await page.locator('#paper text').filter({hasText: /^North field report$/}).waitFor();
  await dialog.getByRole('button', {name: 'Apply', exact: true}).click();

  await page.getByRole('spinbutton', {name: 'Frame height (pt)'}).fill('65');
  await page.getByRole('spinbutton', {name: 'Frame height (pt)'}).press('Tab');
  await page.locator('#paper text').filter({hasText: /^Water testing notes$/}).waitFor();
  assert.equal(await page.locator('#paper text').filter({hasText: /^Third line continues$/}).count(), 0);
  await page.getByRole('button', {name: 'Export PDF'}).click();
  const preflight = page.getByRole('dialog', {name: 'Overset text'});
  await preflight.waitFor();
  await preflight.getByRole('button', {name: /Page 4.*overset|Page 4.*characters/i}).click();

  await page.getByRole('button', {name: 'Continue on next page'}).click();
  assert.match(await page.locator('#page-meta').textContent(), /5 of 5/);
  await page.locator('#paper text').filter({hasText: /^Third line continues$/}).waitFor();
  await page.locator('#paper text').filter({hasText: /^Fourth line is here$/}).waitFor();
  assert.equal(await page.locator('#paper text').filter({hasText: /^North field report$/}).count(), 0);

  await page.getByRole('button', {name: '4 · Untitled page', exact: true}).click();
  await page.locator('#paper text').filter({hasText: /^North field report$/}).click();
  const firstLineWidth = await page.locator('#paper text').filter({hasText: /^North field report$/}).getAttribute('textLength');
  assert.ok(Number(firstLineWidth) > 120);
  const handle = await page.locator('[data-resize][data-grip=se]').boundingBox();
  await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
  await page.mouse.down();
  await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2 + 27, {steps: 6});
  await page.mouse.up();
  assert.equal(await page.getByRole('spinbutton', {name: 'Scale Y (%)'}).inputValue(), '100');
  await page.locator('#paper text').filter({hasText: /^Third line continues$/}).waitFor();

  await page.getByRole('button', {name: 'Go to next frame'}).click();
  await page.locator('#paper text').filter({hasText: /^Fourth line is here$/}).waitFor();
  assert.equal(await page.locator('#paper text').filter({hasText: /^Third line continues$/}).count(), 0);
  await page.screenshot({path: join(output, 'studio-text-flow.png')});

  const pdf = page.waitForEvent('download');
  await page.getByRole('button', {name: 'Export PDF'}).click();
  await (await pdf).saveAs(join(output, 'studio-text-flow.pdf'));

  const project = page.waitForEvent('download');
  await page.getByRole('button', {name: 'Save project'}).click();
  const projectPath = join(output, 'studio-text-flow.folio.json');
  await (await project).saveAs(projectPath);
  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByRole('button', {name: '5 · Continued', exact: true}).click();
  await page.locator('#paper text').filter({hasText: /^Fourth line is here$/}).waitFor();
  await page.getByRole('button', {name: 'Add page'}).click();
  const canvas = await page.locator('#paper').boundingBox();
  async function place(label, x, y) {
    await page.getByRole('button', {name: 'Text', exact: true}).click();
    await page.mouse.click(canvas.x + x, canvas.y + y);
    const entry = page.getByRole('textbox', {name: 'Text', exact: true});
    await entry.fill(label);
    await entry.press('Tab');
  }
  await place('First frame', 76, 90);
  await place('Second frame', 245, 230);
  const firstFrame = page.locator('#paper text').filter({hasText: /^First frame$/});
  const secondFrame = page.locator('#paper text').filter({hasText: /^Second frame$/});
  const origin = await firstFrame.boundingBox(), moving = await secondFrame.boundingBox();
  await page.mouse.move(moving.x + 10, moving.y + moving.height / 2);
  await page.mouse.down();
  await page.mouse.move(origin.x + 12, moving.y + moving.height / 2, {steps: 7});
  assert.ok(await page.locator('#paper .smart-guide').count() > 0);
  await page.mouse.up();
  assert.ok(Math.abs((await secondFrame.boundingBox()).x - origin.x) < 1);

  await firstFrame.click();
  await page.getByRole('button', {name: 'Link to existing frame', exact: true}).click();
  await secondFrame.click();
  await page.getByText('Linked frame 2 of 2.', {exact:true}).waitFor();
  assert.equal(await page.getByRole('textbox', {name: 'Text', exact: true}).inputValue(), 'First frame\nSecond frame');
  assert.deepEqual(errors, []);
  console.log('Text flow verified: direct editing, overset preflight, linked pages, resize/reflow, native advances, save/reopen, PDF, existing-frame linking and smart guides.');
} finally {
  await browser.close();
}
