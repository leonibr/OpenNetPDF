import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {assemblyControls} from '../report-assembly.mjs';
import {photoPlacementFields, placeLeafMask, placeLeafPhoto} from '../leaf-cover.mjs';
import {compareReportPage} from './report-raster-proof.mjs';

const [source, reference, referenceScene, output] = process.argv.slice(2);
if (!source || !reference || !referenceScene || !output) {
  console.error('Usage: node refine-leaf-cover.mjs <leaf-project> <reference-pdf> <reference-scene> <output-directory>');
  process.exit(1);
}

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const stem = 'how-a-leaf-learns-summer';
try {
  await mkdir(output, {recursive: true});
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const original = JSON.parse(await readFile(source, 'utf8'));
  const native = JSON.parse(await readFile(referenceScene, 'utf8')).pages[0];
  const controls = assemblyControls(page, output);
  const {button, download, paper, properties} = controls;
  const layer = name => page.locator('#nav-scroll').getByRole('button', {name, exact: true});
  const coverGroup = 'Leaf cover artwork';
  const photo = 'Leaf photograph';
  const art = original.pages[0].items.find(item => item.name === coverGroup);
  const prior = art.children.find(item => item.name === photo);
  const originalMask = native.items.find(item => item.name === 'crops').commands;
  const [x, y, width, height] = originalMask.find(command => command.op === 'image').values;

  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(source);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Pages').click();
  await button('1 · Cover').click();
  const before = await download('Export PDF', stem + '.before.pdf');
  await button('Pages').click();
  await button('1 · Cover').click();
  const image = paper.locator('image[href="/photos/crops"]:not(.crop-outside)');
  const geometry = () => image.evaluate(node => {
    const svg = node.closest('#paper').querySelector('svg');
    const matrix = svg.getScreenCTM().inverse().multiply(node.getScreenCTM());
    const origin = new DOMPoint(0, 0).matrixTransform(matrix);
    const far = new DOMPoint(node.width.baseVal.value, node.height.baseVal.value).matrixTransform(matrix);
    return [origin.x, origin.y, far.x - origin.x, far.y - origin.y];
  });
  const visibleBefore = await geometry();
  const top = native.height - y - height;
  await button('Layers').click();
  await layer(coverGroup).click();
  await button('Edit group').click();
  await layer(photo).click();
  const independent = properties.getByRole('checkbox', {name: 'Position photo independently of mask'});
  if (!await independent.isChecked()) {
    await independent.check();
    assert.deepEqual(await geometry(), visibleBefore);
    await independent.uncheck();
    assert.deepEqual(await geometry(), visibleBefore);
  }
  const target = [x, top, width, height];
  await placeLeafPhoto(controls, image, target);
  const actual = await geometry();
  for (const [index, value] of actual.entries())
    assert.ok(Math.abs(value - target[index]) < .002, photoPlacementFields[index] + ' differs in the preview');

  await button('Edit crop on page').click();
  await page.keyboard.press('ArrowRight');
  assert.ok((await geometry())[0] > x);
  await button('Cancel crop').click();
  assert.deepEqual(await geometry(), actual);
  await button('Edit crop on page').click();
  await page.keyboard.press('ArrowRight');
  await button('Apply crop').click();
  assert.ok((await geometry())[0] > x);
  await button('Undo').click();
  assert.deepEqual(await geometry(), actual);
  const clip = paper.locator('clipPath[id*=' + JSON.stringify('-' + prior.id + '-clip-') + '] path');
  const originalOutline = await clip.getAttribute('d');
  await button('Edit mask nodes').click();
  const anchor = await paper.locator('[data-node="3"][data-part="anchor"]').boundingBox();
  await page.mouse.move(anchor.x + anchor.width / 2, anchor.y + anchor.height / 2);
  await page.mouse.down();
  await page.mouse.move(anchor.x + anchor.width / 2 + 24, anchor.y + anchor.height / 2 - 8, {steps: 6});
  await page.mouse.up();
  assert.notEqual(await clip.getAttribute('d'), originalOutline);
  assert.deepEqual(await geometry(), actual);
  await button('Undo').click();
  assert.equal(await clip.getAttribute('d'), originalOutline);
  if (await button('Finish editing mask').isVisible()) await button('Finish editing mask').click();
  await placeLeafMask(controls, image, originalMask, native.height);
  assert.deepEqual(await geometry(), actual);
  await layer(photo).press('Escape');
  const credit = native.items.find(item => item.name.startsWith('Photo:'));
  const [creditText] = credit.commands.filter(command => command.op === 'text');
  await layer(credit.name).click();
  await controls.placeTextBaseline(creditText.text, 'X', creditText.values[1]);

  const file = await download('Save project', stem + '.folio.json');
  const saved = JSON.parse(await readFile(file, 'utf8'));
  const revisedArt = saved.pages[0].items.find(item => item.name === coverGroup);
  const revisedPhoto = revisedArt.children.find(item => item.name === photo);
  assert.deepEqual(saved.templateInputs, original.templateInputs);
  assert.deepEqual(revisedArt.reading, art.reading);
  assert.notDeepEqual(revisedPhoto.crop.outline, prior.crop.outline);
  assert.equal(revisedPhoto.crop.outline.filter(command => command.op === 'line').length, 180);
  assert.deepEqual(revisedPhoto.commands.find(command => command.op === 'image').values, revisedPhoto.crop.placement);

  await page.locator('#open-file').setInputFiles(file);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.deepEqual(await geometry(), actual);
  const after = await download('Export PDF', stem + '.pdf');
  const {proof, ...metrics} = await compareReportPage(page, reference, before, after);
  await writeFile(join(output, stem + '-cover.png'), Buffer.from(proof, 'base64'));
  console.log(JSON.stringify(metrics, null, 2));
  assert.ok(metrics.after < metrics.before, 'Expected the photo and mask to bring the cover closer to the reference');
  assert.deepEqual(metrics.interiors, [0, 0]);
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
