import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {draftTemplate} from '../../template-design.mjs';
import {inspectDesign} from '../../template-automation.mjs';
import {importReportPages} from '../../wwwroot/page-import.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const size = {width: 432, height: 338};
const rectangle = (name, x, y, width, height) =>
  ({kind: 'rectangle', name, x, y, width, height, color: '#375384'});
const draft = draftTemplate({
  title: 'Shared shape proof',
  masters: [{key: 'editorial', name: 'Folio furniture', ...size, under: [rectangle('Master ribbon', 56, 242, 300, 45)]}],
  pages: [
    {name: 'Cover', ...size, master: 'editorial', layers: [rectangle('Cover block', 56, 56, 180, 82)]},
    {name: 'Detail', ...size, master: 'editorial', layers: [
      rectangle('Detail block', 56, 48, 280, 55), rectangle('Accent block', 56, 142, 90, 60)
    ]}
  ]
});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const shape = name => page.getByLabel(name, {exact: true});
  const select = name => page.getByRole('combobox', {name, exact: true});
  const choice = select('Shape style');
  const stylePanel = page.getByRole('region', {name: 'Shape style', exact: true});
  async function set(name, value) {
    const input = shape(name);
    await input.fill(value);
    await input.press('Tab');
  }
  async function download(control) {
    const pending = page.waitForEvent('download');
    await button(control).click();
    return readFile(await (await pending).path());
  }
  async function open(project) {
    await page.locator('#open-file').setInputFiles({name: 'shape-style.folio.json', mimeType: 'application/json', buffer: project});
    await page.getByText('Project opened', {exact: true}).waitFor();
  }
  async function pick(name) {
    if (!await button(name).isVisible()) await button('Layers').click();
    await button(name).click();
  }
  async function cover() {
    await button('Pages').click();
    await button('1 · Cover').click();
  }
  async function detail() {
    await button('Pages').click();
    await button('2 · Detail').click();
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await open(Buffer.from(JSON.stringify(draft)));
  await pick('Cover block');
  await select('Fill type').selectOption('gradient');
  await set('Start color', '#1c5d71');
  await set('End color', '#75c1aa');
  await button('Add stroke').click();
  await set('Stroke width (pt)', '3');
  await select('Stroke pattern').selectOption('dashed');
  await button('Enable drop shadow').click();
  await button('Save as shape style').click();
  await stylePanel.getByText('Manage shape style', {exact: true}).click();
  await set('Shape style name', 'Editorial block');
  const styleId = await choice.inputValue();
  await button('Copy appearance').click();

  await detail();
  await pick('Detail block');
  await choice.selectOption({label: 'Editorial block'});
  await pick('Accent block');
  await choice.selectOption(styleId);
  await set('Start color', '#c06036');
  await stylePanel.getByText('Local appearance overrides', {exact: true}).waitFor();
  const widthControl = page.getByRole('spinbutton', {name: 'Width (pt)', exact: true});
  const accentWidth = await widthControl.inputValue();
  await page.locator('#nav-scroll').getByRole('button', {name: 'Detail block', exact: true}).click({modifiers: ['Shift']});
  await button('Paste appearance').click();
  await page.getByRole('status').filter({hasText: 'Appearance pasted to 2 objects'}).waitFor();
  await pick('Accent block');
  assert.equal(await shape('Start color').inputValue(), '#1c5d71');
  assert.equal(await widthControl.inputValue(), accentWidth);
  assert.equal(await choice.inputValue(), styleId);
  await button('Undo').click();
  await pick('Accent block');
  assert.equal(await shape('Start color').inputValue(), '#c06036');
  await button('Pages').click();
  await button('2 · Detail').click();
  await button('Edit master').click();
  await pick('Master ribbon');
  await choice.selectOption(styleId);
  await button('Back to page').click();

  await cover();
  await pick('Cover block');
  await set('Stroke width (pt)', '5');
  await button('Update style from selection').click();
  await button('Undo').click();
  await detail();
  await pick('Accent block');
  assert.equal(await shape('Stroke width (pt)').inputValue(), '3');
  await button('Redo').click();
  await detail();
  await pick('Accent block');
  assert.equal(await shape('Start color').inputValue(), '#c06036');
  assert.equal(await shape('Stroke width (pt)').inputValue(), '5');

  const saved = await download('Save project');
  const project = JSON.parse(saved);
  const style = project.shapeStyles[0];
  assert.equal(style.name, 'Editorial block');
  assert.equal(style.appearance.stroke.width, 5);
  const [linked, override] = project.pages[1].items;
  assert.equal(linked.vector.gradient.stops[0].color, '#1c5d71');
  assert.equal(override.vector.gradient.stops[0].color, '#c06036');
  const master = project.masters[0].items[0];
  assert.equal(master.shapeStyleId, styleId);
  for (const entry of [linked, override, master]) {
    assert.equal(entry.shapeStyleId, styleId);
    assert.equal(entry.vector.stroke.width, 5);
    assert.ok(entry.commands.some(command => command.op === 'gradient-fill'));
    assert.deepEqual(entry.shadow, style.appearance.shadow);
  }
  assert.deepEqual(inspectDesign(project).shapeStyles, project.shapeStyles);
  assert.equal(inspectDesign(project).pages[1].layers[0].shapeStyleId, styleId);

  const reordered = structuredClone(project);
  reordered.shapeStyles[0].appearance = Object.fromEntries(Object.entries(style.appearance).reverse());
  const imported = importReportPages(project, reordered, new Set([1]), 2);
  assert.equal(imported.shapeStyles.length, 1);
  assert.equal(imported.pages[2].items[1].shapeStyleId, styleId);
  const different = structuredClone(project);
  different.shapeStyles[0].appearance.stroke.width = 2;
  const conflict = importReportPages(different, project, new Set([1]), 2);
  assert.equal(conflict.shapeStyles.length, 2);
  assert.equal(conflict.pages[2].items[0].shapeStyleId, conflict.shapeStyles[1].id);

  const pdf = await download('Export PDF');
  assert.ok(pdf.toString('latin1').includes('/ShadingType 2'));
  await open(saved);
  assert.deepEqual(await download('Export PDF'), pdf);
  await detail();
  await pick('Accent block');
  await stylePanel.getByText('Manage shape style', {exact: true}).click();
  await button('Reset shape appearance').click();
  await page.waitForFunction(() =>
    document.querySelector('folio-path-appearance .gradient-stop input[type="color"]')?.value === '#1c5d71');
  assert.equal(await shape('Start color').inputValue(), '#1c5d71');
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-shape-style.png')});
  const resetPdf = await download('Export PDF');
  await writeFile(join(output, 'folio-shape-style.pdf'), resetPdf);
  await button('Delete shape style').click();
  const detached = JSON.parse(await download('Save project'));
  assert.deepEqual(detached.shapeStyles, []);
  assert.ok(detached.pages.every(owner => owner.items.every(entry => !entry.shapeStyleId)));
  assert.deepEqual(await download('Export PDF'), resetPdf);
  assert.deepEqual(errors, []);
  console.log('Shape styles verified gradient and shadow reuse, local overrides, master updates, page imports, undo, and native PDF export.');
} finally {
  await browser.close();
}
