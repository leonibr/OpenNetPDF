import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {assemblyControls} from '../report-assembly.mjs';
import {canopyHeat, linkCanopyHeat, refineCanopyChart} from '../leaf-canopy-chart.mjs';
import {compareReportPage} from './report-raster-proof.mjs';

const [source, reference, output] = process.argv.slice(2);
if (!source || !reference || !output) {
  console.error('Usage: node refine-leaf-analysis.mjs <leaf-project> <reference-pdf> <output-directory>');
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
  const {button, download, glyph, set} = controls;
  const original = JSON.parse(await readFile(source, 'utf8'));
  const chart = report => report.pages[2].items.find(item => item.chart?.title === 'Midday canopy temperature');
  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(source);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const before = await download('Export PDF', stem + '.before.pdf');
  await button('Pages').click();
  await button('3 · Canopy heat and harvest').click();
  await button('Layers').click();
  await page.locator('#nav-scroll').getByRole('button', {name: chart(original).name, exact: true}).click();
  await refineCanopyChart(controls);
  await glyph('Hot spell').waitFor();
  await glyph('35.6').waitFor();
  await glyph('30% shade').waitFor();
  await glyph('50% shade').waitFor();
  const heat = original.pages[2].items.find(item => item.name.startsWith('On 30 July'));
  if (heat) {
    await page.locator('#nav-scroll').getByRole('button', {name: heat.name, exact: true}).click();
    if (!heat.textBlock?.dataText?.fields.some(field => field.kind === 'row-difference')) {
      await button('Detach data fields').click();
      await set('Text', canopyHeat);
      await linkCanopyHeat(controls);
    }
    const spacing = page.getByRole('checkbox', {name: 'Use exact line spacing'});
    if (!await spacing.isChecked()) {
      await spacing.focus();
      await spacing.press('Space');
      assert.equal(await spacing.isChecked(), true);
      await button('Undo').click();
      assert.equal(await spacing.isChecked(), false);
      await button('Redo').click();
      assert.equal(await spacing.isChecked(), true);
    }
    const fallback = page.getByRole('checkbox', {name: 'Keep font for supported characters'});
    if (!await fallback.isChecked()) {
      await fallback.focus();
      await fallback.press('Space');
      assert.equal(await fallback.isChecked(), true);
    }
  }
  const heading = original.pages[2].items.find(item => /^Midday canopy temperature,/.test(item.name) && item.textBlock);
  if (heading) {
    await page.locator('#nav-scroll').getByRole('button', {name: heading.name, exact: true}).click();
    await page.getByRole('checkbox', {name: 'Keep font for supported characters'}).check();
  }

  const project = await download('Save project', stem + '.folio.json');
  const report = JSON.parse(await readFile(project, 'utf8'));
  assert.deepEqual(chart(report).reading, chart(original).reading);
  assert.deepEqual(chart(report).chart.binding, chart(original).chart.binding);
  assert.deepEqual(report.templateInputs, original.templateInputs);
  if (heat) {
    const narrative = report.pages[2].items.find(item => item.id === heat.id);
    assert.equal(narrative.textBlock.text, canopyHeat);
    assert.equal(narrative.textBlock.fixedLeading, true);
    assert.equal(narrative.textBlock.glyphFallback, true);
    assert.equal(narrative.commands.filter(command => command.text === '°' && command.values[0] === 0).length, 4);
    assert.ok(narrative.commands.some(command => command.text?.includes('35.6') && command.values[0] === 2));
    const baselines = [...new Set(narrative.commands.filter(command => command.op === 'text').map(command => command.values[2]))];
    assert.deepEqual(baselines.map(y => Math.round(y * 100) / 100), [566, 548, 530]);
    assert.deepEqual(narrative.textBlock.dataText.fields.map(field => field.kind), ['cell', 'cell', 'row-difference', 'gap']);
    assert.deepEqual(narrative.reading, heat.reading);
  }
  const {lineStyle, width} = chart(report).chart;
  assert.equal(width, 539.6);
  assert.equal(lineStyle.lineWidth, 2);
  assert.equal(lineStyle.marker, 'circle');
  assert.equal(lineStyle.markerSize, 6);
  assert.equal(lineStyle.highlight.edges, 'points');
  assert.equal(lineStyle.highlight.extendTop, 18);
  assert.equal(lineStyle.highlight.captionPosition, 'inside');
  assert.equal(lineStyle.labels.axisFont, 'mono');
  assert.equal(lineStyle.labels.endFont, 'serif');
  const readings = chart(report).chart.binding.series.map(({column}) =>
    lineStyle.highlight.readings.find(reading => reading.series === column));
  assert.deepEqual(readings.map(reading => [reading.position, reading.distance]),
    [['above', 11], ['above', 9], ['below', 25]]);
  const {commands} = chart(report);
  const markerCount = commands.filter((command, index) => command.op === 'move'
    && commands.slice(index + 1, index + 20).every(next => next.op === 'line')
    && commands[index + 20]?.op === 'close').length;
  assert.equal(markerCount, 36);

  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  const after = await download('Export PDF', stem + '.pdf');
  if (heat) {
    const typography = await page.evaluate(async encoded => {
      const {getDocument, GlobalWorkerOptions} = await import('/proof-runtime/pdf.min.mjs');
      GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
      const loader = getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
      try {
        const report = await loader.promise;
        const {items} = await (await report.getPage(3)).getTextContent();
        const baselines = ['On 30 July the open bay reached', '30.4', 'medians for the whole trial.'].map(text =>
          items.find(item => item.str?.startsWith(text) && Math.abs(item.transform[4] - 36) < .01)?.transform[5]);
        const degrees = items.filter(item => item.str === '°' && item.transform[5] > 545 && item.transform[5] < 567);
        return {baselines, degreeCount: degrees.length};
      } finally {
        await loader.destroy();
      }
    }, await readFile(after, 'base64'));
    assert.deepEqual(typography.baselines.map(y => Math.round(y * 100) / 100), [566, 548, 530]);
    assert.equal(typography.degreeCount, 4);
  }
  const {proof, ...metrics} = await compareReportPage(page, reference, before, after, 3);
  await writeFile(join(output, stem + '-analysis.png'), Buffer.from(proof, 'base64'));
  console.log(JSON.stringify(metrics, null, 2));
  assert.ok(metrics.after < metrics.before, 'Expected the revised labels to reduce the analysis page difference');
  assert.deepEqual(metrics.interiors, [0, 0]);
  assert.deepEqual(errors, []);
} finally {
  await browser.close();
}
