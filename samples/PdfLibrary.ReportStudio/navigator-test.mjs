import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {mkdir} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 920}});
  page.setDefaultTimeout(20000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const paper = page.locator('#paper');
  const navigator = page.locator('#folio-navigator');
  const choices = navigator.locator('.page-choice');
  const thumb = card => card.locator('.thumb > svg');

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('Layers').click();
  const photo = navigator.locator('.layer').filter({has: button('wind')});
  await photo.getByRole('button', {name: 'Hide layer'}).click();
  await photo.getByRole('button', {name: 'Show layer'}).waitFor();
  assert.equal(await paper.locator('image[href="/photos/wind"]').count(), 0);
  await button('Undo').click();
  await paper.locator('image[href="/photos/wind"]').waitFor();
  await photo.getByRole('button', {name: 'Lock layer'}).click();
  await photo.getByRole('button', {name: 'Unlock layer'}).waitFor();
  assert.equal(await photo.locator('.layer-kind').getAttribute('draggable'), null);
  await button('Undo').click();
  await photo.getByRole('button', {name: 'Lock layer'}).waitFor();
  assert.equal(await photo.locator('.layer-kind').getAttribute('draggable'), 'true');
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-angular-navigator.png')});

  const project = {
    title: 'Long report navigator', author: '', subject: '', tables: {},
    pages: Array.from({length: 24}, (_, index) => ({
      id: randomUUID(), name: 'Section ' + (index + 1), width: 612, height: 792,
      bookmark: index === 0 || index === 23 ? 1 : 0,
      items: [{
        id: randomUUID(), kind: 'text', name: 'Headline', x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0,
        commands: [{op: 'text', values: [0, 50, 690, 32, 0], text: 'Section ' + (index + 1)}]
      }]
    }))
  };
  for (const entry of project.pages) if (!entry.bookmark) delete entry.bookmark;
  await page.locator('#open-file').setInputFiles({name: 'long-report.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(project))});
  await paper.getByText('Section 1', {exact: true}).waitFor();
  await button('Pages').click();
  await thumb(choices.first()).waitFor();
  assert.equal(await choices.count(), 24);
  assert.equal(await thumb(choices.last()).count(), 0);

  await button('Outline').click();
  await button('Section 24').click();
  await paper.getByText('Section 24', {exact: true}).waitFor();
  await button('Pages').click();
  assert.equal(await choices.last().getAttribute('aria-current'), 'true');
  await page.waitForFunction(() => document.getElementById('nav-scroll').scrollTop > 0);
  const thumbnail = thumb(choices.last());
  await thumbnail.getByText('Section 24', {exact: true}).waitFor();
  const lastButton = await choices.last().elementHandle();
  assert.ok(lastButton);
  await choices.last().click();
  assert.equal(await choices.last().evaluate((current, previous) => current === previous, lastButton), true);
  assert.deepEqual(errors, []);
  console.log('Angular navigator verified: layer visibility and locks, bookmarks, automatic current-page reveal, stable cards, and on-demand thumbnails.');
} finally {
  await browser.close();
}
