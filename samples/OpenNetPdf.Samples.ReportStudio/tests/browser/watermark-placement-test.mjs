import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {readFile} from 'node:fs/promises';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const source = {title: 'Watermark revisions', pages: [
  {id: randomUUID(), name: 'Portrait', width: 612, height: 792, items: []},
  {id: randomUUID(), name: 'Landscape', width: 792, height: 612, items: []}
]};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  page.setDefaultTimeout(12000);
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Add watermark'});
  const input = label => dialog.getByLabel(label, {exact: true});
  const matrix = item => item.commands.find(({op}) => op === 'matrix').values;

  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  const snapshot = async () => JSON.parse(await download('Save project'));
  async function open() {
    await button('Add watermark').click();
    await dialog.waitFor();
  }
  async function submit() {
    await dialog.getByRole('button', {name: 'Add watermark'}).click();
    await dialog.waitFor({state: 'hidden'});
  }
  async function nativePositions(pdf, text = 'ÉPREUVE – Q4') {
    return page.evaluate(async ({bytes, text}) => {
      const runtime = '/proof-runtime/';
      const pdfjs = await import(runtime + 'pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
      const loader = pdfjs.getDocument({data: new Uint8Array(bytes), wasmUrl: runtime + 'wasm/', isEvalSupported: false});
      try {
        const document = await loader.promise;
        const positions = [];
        for (let index = 1; index <= document.numPages; index++) {
          const content = await (await document.getPage(index)).getTextContent();
          positions.push(content.items.find(item => item.str === text)?.transform);
        }
        return positions;
      } finally { await loader.destroy(); }
    }, {bytes: [...pdf], text});
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'mark.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(source))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  await open();
  await input('Position').selectOption('baseline');
  await input('Watermark text').fill('ÉPREUVE – Q4');
  await input('Baseline X from left (pt)').fill('120.25');
  await input('Baseline Y from top (pt)').fill('269.75');
  await input('Size (pt)').fill('25');
  await input('Opacity (%)').fill('31.5');
  await input('Angle (°)').fill('-22.5');
  await input('Apply to').selectOption('all');
  await submit();
  const exact = await snapshot();
  for (const [index, entry] of exact.pages.entries()) {
    const [mark] = entry.items;
    const [, , , , x, y] = matrix(mark);
    assert.equal(x, 120.25);
    assert.equal(y, source.pages[index].height - 269.75);
    assert.equal(mark.commands.find(({op}) => op === 'alpha').values[0], .315);
    assert.equal(mark.commands.find(({op}) => op === 'text').values[1], 0);
  }
  const pdf = await download('Export PDF');
  for (const [index, position] of (await nativePositions(pdf)).entries()) {
    assert.ok(Math.abs(position[4] - 120.25) < .002);
    assert.ok(Math.abs(position[5] - (source.pages[index].height - 269.75)) < .002);
    assert.ok(Math.abs(Math.atan2(position[1], position[0]) * 180 / Math.PI - 22.5) < .002);
  }
  await button('Undo').click();
  assert.deepEqual((await snapshot()).pages.map(entry => entry.items.length), [0, 0]);
  await button('Redo').click();
  assert.deepEqual(await download('Export PDF'), pdf);

  const edit = page.getByRole('dialog', {name: 'Edit watermark'});
  await button('Edit watermark').click();
  await edit.waitFor();
  const editField = name => edit.getByLabel(name, {exact: true});
  assert.equal(await editField('Position').inputValue(), 'baseline');
  assert.equal(await editField('Watermark text').inputValue(), 'ÉPREUVE – Q4');
  assert.equal(await editField('Baseline X from left (pt)').inputValue(), '120.25');
  assert.equal(await editField('Baseline Y from top (pt)').inputValue(), '269.75');
  assert.equal(await editField('Opacity (%)').inputValue(), '31.5');
  assert.equal(await edit.getByLabel('Apply to').count(), 0);
  await editField('Watermark text').fill('APPROVED');
  await editField('Opacity (%)').fill('48');
  await editField('Baseline X from left (pt)').fill('133.5');
  await edit.getByRole('button', {name: 'Apply watermark', exact: true}).click();
  await edit.waitFor({state: 'hidden'});
  const revised = await snapshot();
  const [mark] = revised.pages[0].items, [original] = exact.pages[0].items;
  assert.equal(mark.id, original.id);
  assert.equal(mark.name, 'APPROVED');
  assert.deepEqual(matrix(mark), [...matrix(original).slice(0, 4), 133.5, matrix(original)[5]]);
  assert.equal(mark.commands.find(({op}) => op === 'alpha').values[0], .48);
  assert.deepEqual(revised.pages[1], exact.pages[1]);
  const approved = await download('Export PDF');
  const [approvedPosition, absent] = await nativePositions(approved, 'APPROVED');
  assert.ok(Math.abs(approvedPosition[4] - 133.5) < .002);
  assert.equal(absent, undefined);
  await button('Undo').click();
  assert.deepEqual(await download('Export PDF'), pdf);
  await button('Redo').click();
  assert.deepEqual(await download('Export PDF'), approved);
  await button('Undo').click();

  await open();
  assert.equal(await input('Position').inputValue(), 'center');
  assert.equal(await input('Watermark text').inputValue(), 'DRAFT');
  await input('Apply to').selectOption('all');
  await submit();
  const center = await snapshot();
  assert.deepEqual(center.pages.map(entry => matrix(entry.items.at(-1)).slice(4)), [[306, 396], [396, 306]]);
  await open();
  await input('Watermark text').fill('   ');
  await dialog.getByRole('button', {name: 'Add watermark'}).click();
  await dialog.getByRole('alert').filter({hasText: 'Enter a single line covered by a report font.'}).waitFor();
  await page.keyboard.press('Escape');
  await dialog.waitFor({state: 'hidden'});
  assert.deepEqual(await snapshot(), center);
  assert.deepEqual(errors, []);
  console.log('Watermarks verified in the editor and native PDF on mixed-size pages with exact baselines, rotation, opacity, in-place revisions, undo/redo, and centered defaults.');
} finally {
  await browser.close();
}
