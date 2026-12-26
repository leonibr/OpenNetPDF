import assert from 'node:assert/strict';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {authorTemplate, renderPdf} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-text-fit-'));
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

const design = {
  title: 'Coastal capital program',
  inputs: [{mode: 'values', key: 'review', name: 'Review', fields: [
    {key: 'heading', label: 'Report heading', sample: 'Coastal outlook'}]}],
  pages: [{name: 'Cover', layers: [
    {kind: 'text', name: 'Masthead', x: 46, y: 52, width: 520, height: 30, font: 'bold', size: 12,
      color: '#257479', parts: ['CAPITAL PROGRAM  /  OPERATING REVIEW']},
    {kind: 'text', name: 'Heading', x: 46, y: 116, width: 520, height: 76, font: 'serif', size: 48, fitMinSize: 18,
      parts: [{input: 'review', field: 'heading'}]},
    {kind: 'rectangle', name: 'Title rule', x: 46, y: 207, width: 520, height: 1, color: '#257479'},
    {kind: 'text', name: 'Standfirst', x: 46, y: 225, width: 408, height: 110, size: 16,
      parts: ['Investment and renewal priorities for the coastal infrastructure program.']}
  ]}]
};
const headline = 'Coastal Infrastructure Investment Outlook';
const signal = heading => ({values: {review: {heading}}});

try {
  const {template} = await authorTemplate(design);
  const initial = template.pages[0].items[1];
  assert.equal(initial.commands.find(command => command.op === 'text').values[3], 48);
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper');
  const heading = canvas.locator('[data-item="' + initial.id + '"] text');
  const frame = page.getByRole('region', {name: 'Text fitting'});
  const dataDialog = page.getByRole('dialog', {name: 'Template data'});
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }
  async function apply(value) {
    await button('Template data').click();
    const input = dataDialog.getByRole('textbox', {name: 'Data JSON'});
    const json = JSON.stringify(value);
    await input.fill(json);
    assert.equal(await input.inputValue(), json);
    await button('Apply data').click();
    await dataDialog.waitFor({state: 'hidden', timeout: 12000}).catch(async error => {
      throw Error('Template data did not apply. ' + (await dataDialog.locator('#template-data-status').textContent()), {cause: error});
    });
  }
  const projectHeading = async () => JSON.parse((await download('Save project')).toString()).pages[0].items[1];

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles({name: 'coastal.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await heading.filter({hasText: /^Coastal outlook$/}).waitFor();
  await heading.first().click();
  assert.equal(await frame.getByRole('checkbox', {name: 'Shrink text to fit'}).isChecked(), true);
  assert.equal((await frame.locator('output').textContent()).trim(), '48 pt in output');

  const medium = signal(headline);
  await apply(medium);
  const fitted = await projectHeading();
  assert.equal(fitted.textBlock.overflow, 0);
  assert.equal(fitted.textBlock.size, 48);
  assert.equal(fitted.textBlock.baseline, initial.textBlock.baseline);
  const size = fitted.commands.find(command => command.op === 'text').values[3];
  assert.ok(size >= 18 && size < 48);
  assert.equal(fitted.commands.filter(command => command.op === 'text').map(command => command.text).join(' '), headline);
  assert.equal((await frame.locator('output').textContent()).trim(), size + ' pt in output');

  const minimum = frame.getByRole('spinbutton', {name: 'Minimum base size (pt)'});
  await minimum.fill('44');
  await minimum.press('Tab');
  await frame.locator('output').filter({hasText: /44 pt in output.*overset/}).waitFor();
  const omitted = page.locator('folio-text-fit').getByText('Omitted text', {exact: true});
  await omitted.press('Enter');
  await button('Grow frame to fit').click();
  const grown = await projectHeading();
  assert.equal(grown.textBlock.overflow, 0);
  assert.equal(grown.textBlock.baseline, initial.textBlock.baseline);
  assert.equal(grown.textBlock.width, initial.textBlock.width);
  assert.equal(grown.textBlock.fitMinSize, 44);
  assert.ok(grown.textBlock.height > initial.textBlock.height);
  assert.equal(grown.commands.filter(command => command.op === 'text').map(command => command.text).join(' '), headline);
  await button('Undo').click();
  assert.equal((await projectHeading()).textBlock.height, initial.textBlock.height);
  await frame.locator('output').filter({hasText: /44 pt in output.*overset/}).waitFor();
  await button('Undo').click();
  await page.waitForFunction(() => {
    const labels = [...document.querySelectorAll('folio-text-fit label')];
    const label = labels.find(node => node.textContent.trim() === 'Minimum base size (pt)');
    return label?.querySelector('input')?.value === '18';
  });
  const toggle = frame.getByRole('checkbox', {name: 'Shrink text to fit'});
  await toggle.uncheck();
  assert.ok((await projectHeading()).textBlock.overflow > 0);
  await button('Undo').click();

  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-fit-headline.png')});
  const pdf = await download('Export PDF');
  const extracted = await page.evaluate(async encoded => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: runtime + 'wasm/',
      isEvalSupported: false, enableXfa: false});
    try {
      const report = await loader.promise;
      const {items} = await (await report.getPage(1)).getTextContent();
      return items.filter(item => item.str).map(item => ({text: item.str, size: item.height}));
    } finally { await loader.destroy(); }
  }, pdf.toString('base64'));
  const formatted = extracted.filter(line => Math.abs(line.size - size) < .01).map(line => line.text.trim());
  assert.equal(formatted.join(' '), headline);
  const automated = join(folder, 'coastal.pdf');
  await renderPdf(template, medium, automated);
  assert.deepEqual(await readFile(automated), pdf);
  await writeFile(join(output, 'folio-fit-headline.pdf'), pdf);
  await writeFile(join(output, 'folio-fit-headline.folio.json'), JSON.stringify(template));
  await writeFile(join(output, 'folio-fit-headline.data.json'), JSON.stringify(medium, null, 2));

  await apply(signal('Summer outlook'));
  assert.equal((await projectHeading()).commands.find(command => command.op === 'text').values[3], 48);
  const excessive = signal('W'.repeat(300));
  await apply(excessive);
  await frame.locator('output').filter({hasText: /18 pt in output.*overset/}).waitFor();
  await assert.rejects(renderPdf(template, excessive, join(folder, 'excessive.pdf')), /Heading: .*characters/);
  const y = page.getByRole('spinbutton', {name: 'Y (pt)', exact: true});
  await y.fill('715');
  await y.press('Tab');
  const tooLow = await projectHeading();
  assert.ok(tooLow.textBlock.overflow > 0);
  await omitted.click();
  await button('Grow frame to fit').click();
  await page.getByRole('status').filter({hasText: 'cannot fit by growing this frame'}).waitFor();
  assert.deepEqual(await projectHeading(), tooLow);

  const narrow = structuredClone(design);
  const layer = narrow.pages[0].layers.find(layer => layer.name === 'Heading');
  Object.assign(layer, {width: 16, size: 48, fitMinSize: 42, parts: ['W']});
  await assert.rejects(authorTemplate(narrow), /Heading: 1 characters/);
  assert.deepEqual(errors, []);
  console.log('Text fitting verified: fixed frame, display size and limits, native output size, unchanged authored style, undo, and automatic layout.');
} finally {
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
