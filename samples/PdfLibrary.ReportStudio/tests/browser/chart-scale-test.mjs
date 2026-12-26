import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const folder = await mkdtemp(join(tmpdir(), 'folio-chart-scale-'));
const fixed = {minimum: 0, maximum: 100, intervals: 5};
const color = '#b04b2d';
const values = numbers => ({datasets: {delivery: numbers.map((delivered, index) => ({
  period: ['Monday', 'Tuesday', 'Wednesday', 'Thursday'][index], delivered
}))}});
const design = {
  title: 'Delivery against plan',
  inputs: [{key: 'delivery', name: 'Daily delivery', mode: 'dataset', fields: [
    {key: 'period', label: 'Period'}, {key: 'delivered', label: 'Delivered'}
  ], sample: values([32, 62, 78, 48]).datasets.delivery}],
  pages: [{name: 'Delivery review', width: 612, height: 792, layers: [
    {kind: 'chart', name: 'Output by day', title: 'Output by day', style: 'column',
      x: 36, y: 55, width: 540, height: 310, unit: 'MW',
      input: 'delivery', category: 'period', series: [{field: 'delivered', color: '#246c76'}], valueAxis: fixed},
    {kind: 'chart', name: 'Daily comparison', title: 'Daily comparison', style: 'bar',
      x: 36, y: 440, width: 540, height: 298, unit: 'MW',
      input: 'delivery', category: 'period', series: [{field: 'delivered', color: '#385c83'}],
      referenceLine: {value: 60, label: 'Planning target', color}}
  ]}]
};

try {
  const {template} = await authorTemplate(design);
  assert.deepEqual(template.pages[0].items[0].chart.valueAxis, fixed);
  assert.equal(template.pages[0].items[1].chart.referenceLine.label, 'Planning target');
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const ui = page.getByRole('region', {name: 'Chart scale and target'});
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  const data = page.getByRole('dialog', {name: 'Template data'});
  async function download(name) {
    const download = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await download).path());
  }

  async function trial(input) {
    if (!await data.isVisible()) await button('Template data').click();
    await data.getByLabel('Data JSON').fill(JSON.stringify(input));
    await button('Proof with data').click();
    await proof.locator('canvas').waitFor();
  }

  const inspectPdf = bytes => page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const doc = await loader.promise;
      const sheet = await doc.getPage(1);
      const text = (await sheet.getTextContent()).items.map(item => item.str);
      const viewport = sheet.getViewport({scale: 2});
      const canvas = document.createElement('canvas');
      canvas.width = viewport.width;
      canvas.height = viewport.height;
      const context = canvas.getContext('2d');
      await sheet.render({canvas, canvasContext: context, viewport}).promise;
      const pixels = context.getImageData(0, 0, canvas.width, canvas.height).data;
      let targetPixels = 0;
      for (let index = 0; index < pixels.length; index += 4) {
        if (pixels[index] === 176 && pixels[index + 1] === 75 && pixels[index + 2] === 45) targetPixels++;
      }
      return {text, targetPixels};
    } finally { await loader.destroy(); }
  }, bytes.toString('base64'));

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'delivery.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('Layers').click();
  await button('Output by day').click();
  await ui.getByRole('checkbox', {name: 'Show target line'}).check();
  await ui.getByLabel('Target value').fill('60');
  await ui.getByLabel('Target label').fill('Contract target');
  await ui.getByRole('button', {name: 'Apply scale and target'}).click();
  await page.locator('#paper').getByText('Contract target', {exact: true}).waitFor();

  await button('Daily comparison').click();
  await page.waitForFunction(() => {
    const labels = [...document.querySelectorAll('folio-chart-scale label')];
    const target = labels.find(label => label.textContent.trim() === 'Target label');
    return target?.querySelector('input')?.value === 'Planning target';
  });
  await ui.getByRole('checkbox', {name: 'Fixed value scale'}).check();
  await ui.getByLabel('Axis minimum').fill('1');
  await ui.getByRole('button', {name: 'Apply scale and target'}).and(page.locator(':disabled')).waitFor();
  await ui.getByLabel('Axis minimum').fill('0');
  await ui.getByLabel('Axis maximum').fill('100');
  await ui.getByLabel('Axis intervals').selectOption('5');
  await ui.getByRole('button', {name: 'Apply scale and target'}).click();
  const saved = await download('Save project');
  const portable = JSON.parse(saved.toString());
  assert.deepEqual(portable.pages[0].items[1].chart.valueAxis, fixed);
  assert.deepEqual(portable.pages[0].items[0].chart.referenceLine, {value: 60, label: 'Contract target', color});
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-chart-scale-controls.png')});

  const inRange = values([11, 73, 65, 29]);
  await trial(inRange);
  const visual = await download('Download PDF');
  const {text, targetPixels} = await inspectPdf(visual);
  for (const tick of ['0 MW', '20 MW', '40 MW', '60 MW', '80 MW', '100 MW'])
    assert.equal(text.filter(value => value === tick).length, 2);
  assert.ok(text.includes('Contract target') && text.includes('Planning target'));
  assert.ok(targetPixels > 500, 'The native PDF paints both target lines');
  const equivalent = join(folder, 'automated.pdf');
  await renderPdf(portable, inRange, equivalent);
  assert.deepEqual(await readFile(equivalent), visual);

  const line = structuredClone(portable);
  Object.assign(line.pages[0].items[0].chart, {style: 'line', valueAxis: {minimum: 10, maximum: 90, intervals: 4}});
  const lineFile = join(folder, 'line.pdf');
  await renderPdf(line, inRange, lineFile);
  const lineText = (await inspectPdf(await readFile(lineFile))).text;
  assert.ok(lineText.includes('10 MW') && lineText.includes('90 MW'));
  assert.ok(lineText.includes('Contract target'));
  const invalidTarget = structuredClone(portable);
  invalidTarget.pages[0].items[0].chart.referenceLine.value = 105;
  await assert.rejects(renderPdf(invalidTarget, inRange, join(folder, 'target.pdf')), /target line is outside/);

  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  const outside = values([30, 76, 120, 45]);
  await trial(outside);
  await proof.getByText('Review trial data issues', {exact: true}).click();
  await proof.getByText(/fixed scale excludes one or more chart values/).first().waitFor();
  await assert.rejects(renderPdf(portable, outside, join(folder, 'outside.pdf')), /fixed scale excludes/);
  await proof.press('Escape');
  await proof.waitFor({state: 'hidden'});
  await button('Close template data').click();
  assert.deepEqual(await download('Save project'), saved);
  await button('Template data').click();
  await data.getByLabel('Data JSON').fill(JSON.stringify(inRange));
  await button('Apply data').click();
  await data.waitFor({state: 'hidden'});
  assert.deepEqual(await download('Export PDF'), visual);
  assert.deepEqual(errors, []);
  console.log('Chart scales verified: fixed ticks, native target lines on bars, columns, and lines, trial data, out-of-range preflight, and byte-identical automated PDF.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
