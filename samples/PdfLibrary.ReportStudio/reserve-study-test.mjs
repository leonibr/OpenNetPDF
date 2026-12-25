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
  const paper = page.locator('#paper');
  const button = name => page.getByRole('button', {name, exact: true});
  const combo = name => page.getByRole('combobox', {name, exact: true});
  const text = value => paper.getByText(value, {exact: true});
  const count = value => page.getByRole('spinbutton', {name: value, exact: true});
  async function set(label, value) {
    const input = count(label);
    await input.fill(value);
    await input.press('Tab');
  }
  async function goToReserve() {
    await button('Pages').click();
    await button('3 · Page 3').click();
    await button('Layers').click();
    await button('Battery lease scenarios').click();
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
  await text('85 MWh short').waitFor();
  await goToReserve();
  await text('81 of 85 MWh').waitFor();
  await text('$1,429').waitFor();
  await text('Under 56').waitFor();

  await button('Edit dispatch data').click();
  await set('18:00 Calm output', '108');
  await set('15:30 Calm output', '110');
  await text('89 MWh').waitFor();
  await goToReserve();
  await text('60 of 89 MWh').waitFor();
  await text('83 of 89 MWh').waitFor();
  await text('89 of 89 MWh').waitFor();
  await text('$952').waitFor();

  await set('Option 2 MWh', '60');
  await text('No extra MWh').waitFor();
  await button('Undo').click();
  await text('83 of 89 MWh').waitFor();

  await set('Option 2 lease ($)', '250000');
  await text('$280').waitFor();
  await text('$833').waitFor();
  await text('Under 58').waitFor();
  assert.match((await paper.locator('text').allTextContents()).join(' '), /Approve \$250,000.*83 of the 89 MWh/);

  await combo('Proposed trial').selectOption('0');
  await text('Trial 20 MW.').waitFor();
  await text('Not 30, not 40.').waitFor();
  await text('Under 37').waitFor();
  assert.equal(await paper.locator('path[fill="#ffffff"]').first().getAttribute('d'), 'M28 296 L212 296 L212 508 L28 508 Z');
  await button('Undo').click();
  await text('Trial 30 MW.').waitFor();
  await text('Under 58').waitFor();

  const project = await download('Save project', 'the-grid-at-dusk-linked-reserves.folio.json');
  const raw = JSON.parse(await readFile(project, 'utf8'));
  const study = raw.pages[2].items.find(item => item.reserveStudy).reserveStudy;
  assert.equal(study.labels[0], '15:30');
  assert.equal(study.options[1].lease, 250000);
  assert.equal(study.trialIndex, 1);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await goToReserve();
  await text('83 of 89 MWh').waitFor();
  await text('Under 58').waitFor();
  await button('Pages').click();
  await button('3 · Page 3').click();
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-linked-reserves.png')});
  await download('Export PDF', 'the-grid-at-dusk-linked-reserves.pdf');

  await goToReserve();
  await page.locator('#properties').getByRole('button', {name: 'Delete', exact: true}).click();
  await button('Export PDF').click();
  const review = page.getByRole('dialog', {name: 'Review export'});
  await review.waitFor();
  assert.equal(await review.getByRole('button', {name: /battery lease scenarios are missing/}).count(), 3);
  await review.getByRole('button', {name: 'Close', exact: true}).click();
  await button('Undo').click();
  await text('83 of 89 MWh').waitFor();

  assert.deepEqual(errors, []);
  console.log('Reserve scenarios verified with shared dispatch, chronological coverage, zero extra coverage, lease edits, trial selection, undo, and export.');
} finally {
  await browser.close();
}
