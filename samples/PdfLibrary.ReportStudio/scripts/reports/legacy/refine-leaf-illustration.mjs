import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {assemblyControls} from '../report-assembly.mjs';
import {refineLeafIllustration} from '../leaf-illustration.mjs';
import {compareReportPage} from './report-raster-proof.mjs';

const [source, reference, referenceScene, output] = process.argv.slice(2);
if (!source || !reference || !referenceScene || !output) {
  console.error('Usage: node refine-leaf-illustration.mjs <leaf-project> <reference-pdf> <reference-scene> <output-directory>');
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
  const controls = assemblyControls(page, output);
  const {button, download} = controls;
  const original = JSON.parse(await readFile(source, 'utf8'));
  const referenceCover = JSON.parse(await readFile(referenceScene, 'utf8')).pages[0];
  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(source);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const before = await download('Export PDF', stem + '.before.pdf');
  await button('Pages').click();
  await button('1 · Cover').click();
  await button('Layers').click();
  await page.locator('#nav-scroll').getByRole('button', {name: 'Leaf cover artwork', exact: true}).click();
  await button('Edit group').click();
  await refineLeafIllustration(page, controls, referenceCover);
  await page.locator('#nav-scroll').getByRole('button', {name: 'Leaf midrib', exact: true}).press('Escape');

  const project = await download('Save project', stem + '.folio.json');
  const report = JSON.parse(await readFile(project, 'utf8'));
  const artwork = doc => doc.pages[0].items.find(item => item.name === 'Leaf cover artwork');
  const photo = doc => artwork(doc).children.find(item => item.name === 'Leaf photograph');
  const veins = artwork(report).children.find(item => item.name === 'Leaf veins').children;
  assert.equal(veins.length, 18);
  assert.equal(new Set(veins.map(vein => vein.shapeStyleId)).size, 1);
  assert.ok(veins.every(vein => vein.vector.points.length === 15 && vein.vector.stroke.endWidth === .48));
  const midrib = artwork(report).children.find(item => item.name === 'Leaf midrib');
  assert.equal(midrib.vector.stroke.endWidth, .72);
  assert.equal(midrib.vector.points.length, 41);
  assert.deepEqual(photo(report).crop, photo(original).crop);
  assert.deepEqual(artwork(report).reading, artwork(original).reading);
  assert.deepEqual(report.templateInputs, original.templateInputs);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const after = await download('Export PDF', stem + '.pdf');
  const {proof, ...metrics} = await compareReportPage(page, reference, before, after);
  await writeFile(join(output, stem + '-cover.png'), Buffer.from(proof, 'base64'));
  console.log(JSON.stringify(metrics, null, 2));
  assert.ok(metrics.after < metrics.before * .5);
  assert.deepEqual(metrics.interiors, [0, 0]);
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
