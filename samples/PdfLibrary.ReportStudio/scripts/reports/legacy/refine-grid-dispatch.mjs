import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {authorDispatchPlot, dispatchChartCaption, dispatchRamp, linkDispatchRamp, styleDispatchTotal} from '../grid-dispatch.mjs';
import {assemblyControls} from '../report-assembly.mjs';
import {compareReportPage} from './report-raster-proof.mjs';

const [source, reference, output] = process.argv.slice(2);
if (!source || !reference || !output) {
  console.error('Usage: node refine-grid-dispatch.mjs <grid-project> <reference-pdf> <output-directory>');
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
  const {button, download, glyph, set} = controls;
  const nav = page.locator('#nav-scroll');
  async function selectChart() {
    await button('Pages').click();
    await button('2 · Evening dispatch').click();
    await button('Layers').click();
    await nav.getByRole('button', {name: 'Evening dispatch', exact: true}).click();
  }

  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(source);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const before = await download('Export PDF', stem + '.before.pdf');
  await selectChart();
  await authorDispatchPlot(controls);
  await set('Chart height (pt)', '370');
  await glyph('Increase the chart height or use automatic mark spacing.').waitFor();
  await button('Undo').click();
  await glyph('36 MW short').waitFor();
  const total = original.pages[1].items.find(item => item.chart?.style === 'total');
  await nav.getByRole('button', {name: total.name, exact: true}).click();
  await styleDispatchTotal(controls);
  const caption = original.pages[1].items.find(item => item.name.startsWith(dispatchChartCaption));
  if (caption && caption.name !== dispatchChartCaption) {
    await nav.getByRole('button', {name: caption.name, exact: true}).click();
    await set('Text', dispatchChartCaption);
  }
  const previousRamp = original.pages[1].items.find(item => item.name.startsWith('At 15:00 the schedule'));
  if (previousRamp) {
    await nav.getByRole('button', {name: previousRamp.name, exact: true}).click();
    await button('Detach data fields').click();
    await set('Text', dispatchRamp);
    await set('Wrap width (pt)', '530');
    await set('Size (pt)', '12.5');
    await set('Fill', '#c3cfdd');
    await controls.placeTextBaseline(/^Between 15:00/, 'Y', 156);
    await linkDispatchRamp(controls);
  }

  const file = await download('Save project', stem + '.folio.json');
  const saved = JSON.parse(await readFile(file, 'utf8'));
  const chart = items => items.find(item => item.chart?.title === 'Evening dispatch');
  const prior = chart(original.pages[1].items);
  const revised = chart(saved.pages[1].items);
  assert.deepEqual(revised.chart.binding, prior.chart.binding);
  const rows = item => item.chart.markTable.rows.map(({bold, ...row}) => row);
  assert.deepEqual(rows(revised), rows(prior));
  assert.equal(revised.chart.markTable.rows[2].bold, true);
  assert.ok(revised.commands.some(command => command.text === 'Calm shortfall' && command.values[0] === 1));
  assert.equal(revised.chart.markTable.peak.column, prior.chart.markTable.peak.column);
  assert.equal(revised.chart.markTable.print.valueSize, 11.5);
  assert.equal(revised.chart.markTable.print.columnHeading, 'MW, from');
  const revisedTotal = saved.pages[1].items.find(item => item.id === total.id);
  assert.deepEqual(revisedTotal.chart.binding, total.chart.binding);
  assert.deepEqual(revisedTotal.reading, total.reading);
  const callout = revisedTotal.commands.find(command => command.text === '85 MWh');
  assert.equal(callout.values[3], 44);
  assert.ok(Math.abs(callout.values[1] + revisedTotal.x - 34) < .01);
  assert.deepEqual(revised.reading, prior.reading);
  assert.deepEqual(saved.templateInputs, original.templateInputs);
  if (previousRamp) {
    const ramp = saved.pages[1].items.find(item => item.id === previousRamp.id);
    assert.deepEqual(ramp.reading, previousRamp.reading);
    assert.deepEqual(ramp.textBlock.dataText.fields.map(field => field.kind), ['difference', 'cell']);
  }
  assert.deepEqual(revised.chart.marks.plot, {leftInset: 67.75, rightInset: 3.25, guides: 'ticks', fixedSpacing: true});
  const firstStack = revised.commands.findIndex(({op, values}) => op === 'rgb' && values[0] === .968627);
  const [left, floor] = revised.commands[firstStack + 1].values;
  const [, secondMark] = revised.commands[firstStack + 6].values;
  assert.ok(Math.abs(left + revised.x - 106) < .01);
  assert.ok(Math.abs(floor - revised.y - 272) < .01);
  assert.ok(Math.abs(secondMark - floor - 3.6) < .000001);
  const lastStack = revised.commands.slice(firstStack).findLastIndex(({op, values}) => op === 'rgb' && values[0] === .368627);
  assert.ok(lastStack >= 0);
  assert.ok(Math.abs(revised.commands[firstStack + lastStack + 1].values[0] + revised.x - 541.5) < .01);

  await page.locator('#open-file').setInputFiles(file);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const after = await download('Export PDF', stem + '.pdf');
  const {proof, ...metrics} = await compareReportPage(page, reference, before, after, 2);
  await writeFile(join(output, stem + '-dispatch.png'), Buffer.from(proof, 'base64'));
  console.log(JSON.stringify(metrics, null, 2));
  assert.ok(metrics.after < metrics.before, 'Expected the refined typography to reduce the dispatch page difference');
  assert.deepEqual(metrics.interiors, [0, 0]);
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
