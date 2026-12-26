import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {authorGridWash, gridWash} from '../grid-cover.mjs';
import {assemblyControls} from '../report-assembly.mjs';
import {compareReportPage} from './report-raster-proof.mjs';

const [source, reference, output] = process.argv.slice(2);
if (!source || !reference || !output) {
  console.error('Usage: node refine-grid-cover.mjs <tagged-grid-project> <reference-pdf> <output-directory>');
  process.exit(1);
}

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const stem = 'the-grid-at-dusk';
try {
  await mkdir(output, {recursive: true});
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const original = JSON.parse(await readFile(source, 'utf8'));
  const controls = assemblyControls(page, output);
  const {button, download, paper} = controls;
  const layers = page.locator('#nav-scroll');
  const layer = name => layers.getByRole('button', {name, exact: true});
  const oldFade = 'Cover photo fade';
  const photo = 'Full-page wind photograph';

  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(source);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Pages').click();
  await button('1 · Cover').click();
  const before = await download('Export PDF', stem + '.before.pdf');
  await button('Pages').click();
  await button('1 · Cover').click();
  await button('Layers').click();
  await layer(oldFade).click();
  await page.keyboard.press('Delete');
  await layer(oldFade).waitFor({state: 'detached'});

  await authorGridWash(controls);
  for (const name of [...gridWash.map(tint => tint.name).reverse(), photo]) {
    await layer(name).click();
    await button('Send to back').click();
  }

  await layer('Cover sky fade').click();
  await controls.set('Tint layers', '65');
  const validation = page.getByRole('region', {name: 'Stacked fade settings'}).getByRole('status');
  assert.match(await validation.textContent(), /Tint layers.*64/);
  assert.equal(await controls.properties.getByLabel('Tint layers', {exact: true}).inputValue(), '30');
  await controls.set('Tint layers', '31');
  await validation.waitFor({state: 'hidden'});
  await controls.set('Tint layers', '30');
  await layer('Cover sky fade').focus();
  await page.keyboard.press('Escape');
  await button('Reading order').click();
  const dialog = page.getByRole('dialog', {name: 'Reading order'});
  for (const {name} of gridWash) {
    await dialog.getByLabel('Available layer').selectOption({label: name});
    await dialog.getByRole('button', {name: 'Add layer', exact: true}).click();
    await dialog.getByRole('combobox', {name: 'Reading role for ' + name}).selectOption('Artifact');
  }
  await button('Apply reading order').click();
  await dialog.waitFor({state: 'hidden'});

  const project = await download('Save project', stem + '.folio.json');
  const report = JSON.parse(await readFile(project, 'utf8'));
  assert.deepEqual(report.templateInputs, original.templateInputs);
  const [cover] = report.pages;
  assert.deepEqual(cover.items.slice(0, 4).map(item => item.name), [photo, ...gridWash.map(tint => tint.name)]);
  for (const [index, tint] of gridWash.entries()) {
    const item = cover.items[index + 1];
    assert.equal(item.reading.role, 'Artifact');
    assert.equal(item.commands.filter(command => command.op === 'fill').length, tint.layers ?? 1);
    const preview = paper.locator('[data-item=' + JSON.stringify(item.id) + '] path[fill="#0e1a2c"]');
    assert.equal(await preview.count(), tint.layers ?? 1);
    assert.ok(Math.abs(Number(await preview.first().getAttribute('fill-opacity')) - tint.opacity / 100) < .000001);
    if (tint.layers) assert.equal(item.vector.fade.darkest, tint.darkest);
  }
  const reading = items => items.filter(item => item.reading?.role !== 'Artifact')
    .map(({id, reading}) => ({id, reading}));
  assert.deepEqual(reading(cover.items), reading(original.pages[0].items));
  assert.deepEqual(cover.items.find(item => item.chart?.title === 'Cover shortfall').chart,
    original.pages[0].items.find(item => item.chart?.title === 'Cover shortfall').chart);

  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const after = await download('Export PDF', stem + '.pdf');
  const comparison = await compareReportPage(page, reference, before, after);
  const {proof, ...measurements} = comparison;
  await writeFile(join(output, stem + '-cover.png'), Buffer.from(proof, 'base64'));
  console.log(JSON.stringify(measurements, null, 2));
  assert.ok(measurements.after < measurements.before * .5, 'Expected the cover difference to fall by at least half');
  assert.deepEqual(measurements.interiors, [0, 0]);
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
