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
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const paper = page.locator('#paper');
  const text = value => paper.getByText(value, {exact: true});
  const button = name => page.getByRole('button', {name, exact: true});
  const style = page.getByRole('combobox', {name: 'Paragraph style', exact: true});
  const dialog = page.getByRole('dialog', {name: 'Paragraph styles'});
  const prop = (role, name) => page.locator('#properties').getByRole(role, {name, exact: true});

  async function set(control, value) {
    await control.fill(value);
    await control.press('Tab');
  }
  async function newBlank(title) {
    await button('New').click();
    await page.getByLabel('Report title').fill(title);
    await button('Create report').click();
  }
  async function place(value) {
    await button('Text').click();
    const box = await paper.boundingBox();
    await page.mouse.click(box.x + 72, box.y + 104);
    await set(prop('textbox', 'Text'), value);
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    await button(name).click();
    const file = join(output, filename);
    await (await pending).saveAs(file);
    return file;
  }

  await page.goto(url);
  await text('The Grid').waitFor();
  const originalTitleSize = await text('The Grid').getAttribute('font-size');
  await button('Layers').click();
  await button('The Grid').click();
  await button('Use paragraph styles').click();
  assert.equal(await text('The Grid').getAttribute('font-size'), originalTitleSize);
  await button('Save as paragraph style').click();
  await set(dialog.getByRole('textbox', {name: 'Style name'}), 'Cover title');
  await button('Close styles').click();
  assert.equal(await style.locator('option:checked').textContent(), 'Cover title');
  assert.equal(await text('The Grid').getAttribute('font-size'), originalTitleSize);

  const layout = await page.evaluate(async () => {
    const {layoutFrame} = await import('/text-layout.js');
    const block = {x: 0, baseline: 20, size: 12, font: 0, width: 76, leading: 16, color: 0, fixedLeading: true};
    const text = 'The first paragraph wraps onto several lines.\nNext paragraph.';
    const linePositions = (spaceAfter, text, styles, wrap) => layoutFrame({...block, spaceAfter}, 200, text, styles, wrap)
      .commands.filter(command => command.op === 'text').map(command => ({text: command.text, baseline: command.values[2]}));
    const plain = [linePositions(0, text), linePositions(9, text)];
    const wrap = () => () => ({left: 0, width: block.width});
    const styled = [linePositions(0, text, [{start: 0, end: 3, color: 0x112233}], wrap),
      linePositions(9, text, [{start: 0, end: 3, color: 0x112233}], wrap)];
    const lines = characterWidth => layoutFrame({...block, characterWidth}, 200, text)
      .commands.filter(command => command.op === 'text').length;
    return {spacing: [plain, styled], compressedLines: lines(65), normalLines: lines(100)};
  });
  assert.ok(layout.compressedLines < layout.normalLines);
  for (const [before, after] of layout.spacing) {
    const next = before.findIndex(line => line.text.startsWith('Next'));
    assert.ok(next > 1);
    assert.deepEqual(after.slice(0, next), before.slice(0, next));
    assert.deepEqual(after.slice(next), before.slice(next).map(line => ({...line, baseline: line.baseline - 9})));
  }
  const position = value => text(value).evaluate(node => {
    const canvas = node.closest('#paper').querySelector('svg');
    const {x, y} = new DOMPoint().matrixTransform(canvas.getScreenCTM().inverse().multiply(node.getScreenCTM()));
    return {x, y};
  });

  const baseline = async value => (await position(value)).y;

  const characterWidth = value => text(value).evaluate(node => {
    const canvas = node.closest('#paper').querySelector('svg');
    const matrix = canvas.getScreenCTM().inverse().multiply(node.getScreenCTM());
    return Math.hypot(matrix.a, matrix.b);
  });

  await newBlank('Paragraph style proof');
  await place('Field notes\nPublication résumé');
  await set(prop('spinbutton', 'Wrap width (pt)'), '450');
  await set(prop('spinbutton', 'Frame height (pt)'), '140');
  await style.selectOption({label: 'Heading'});
  await set(prop('spinbutton', 'Size (pt)'), '31');
  const {x: startX, y: start} = await position('Field notes');
  const nextBefore = await baseline('Publication résumé');
  await button('+ Add page').click();
  await place('Results\nContinuation');
  await style.selectOption({label: 'Heading'});
  await set(prop('spinbutton', 'Frame height (pt)'), '51');
  await button('Continue on next page').click();
  await text('Continuation').waitFor();

  await button('Manage paragraph styles').click();
  await set(dialog.getByRole('textbox', {name: 'Style name'}), 'Section heading');
  await set(dialog.getByRole('spinbutton', {name: 'Style Size (pt)'}), '34');
  await set(dialog.getByRole('spinbutton', {name: 'Style Space after paragraph (pt)'}), '12');
  await set(dialog.getByRole('spinbutton', {name: 'Style Character width (%)'}), '82');
  await set(dialog.getByRole('spinbutton', {name: 'Style First-line indent (pt)'}), '8');
  await set(dialog.getByRole('spinbutton', {name: 'Style Hanging indent (pt)'}), '12');
  await dialog.getByLabel('Style Fill', {exact: true}).fill('#216458');
  await button('Close styles').click();
  assert.equal(await text('Continuation').getAttribute('fill'), '#216458');
  assert.equal(await text('Continuation').getAttribute('font-size'), '34');
  assert.ok(Math.abs(await characterWidth('Continuation') - .82) < .001);

  await button('Pages').click();
  await button('1 · Page 1').click();
  await text('Field notes').click();
  assert.equal(await text('Field notes').getAttribute('font-size'), '31');
  assert.equal(await text('Field notes').getAttribute('fill'), '#216458');
  assert.ok(Math.abs((await baseline('Field notes')) - start) < .01);
  assert.ok(Math.abs((await baseline('Publication résumé')) - nextBefore - 12) < .01);
  assert.ok(Math.abs((await position('Field notes')).x - startX - 8) < .01);
  await set(prop('spinbutton', 'First-line indent (pt)'), '14');
  assert.ok(Math.abs((await position('Field notes')).x - startX - 14) < .01);
  await button('Undo').click();
  assert.ok(Math.abs((await position('Field notes')).x - startX - 8) < .01);
  const widthControl = prop('spinbutton', 'Character width (%)');
  await set(widthControl, '68');
  assert.ok(Math.abs(await characterWidth('Field notes') - .68) < .001);
  assert.equal(await text('Field notes').getAttribute('font-size'), '31');
  assert.ok(Math.abs((await baseline('Field notes')) - start) < .01);
  await button('Undo').click();
  assert.ok(Math.abs(await characterWidth('Field notes') - .82) < .001);
  await set(prop('spinbutton', 'Space after paragraph (pt)'), '8');
  assert.ok(Math.abs((await baseline('Publication résumé')) - nextBefore - 8) < .01);
  await button('Undo').click();
  await page.waitForFunction(() => [...document.querySelectorAll('folio-paragraph-inspector label')]
    .some(label => label.querySelector('span')?.textContent === 'Space after paragraph (pt)' && label.querySelector('input')?.value === '12'));
  assert.equal(await prop('spinbutton', 'Space after paragraph (pt)').inputValue(), '12');

  await button('Copy appearance').click();
  await button('Pages').click();
  await button('3 · Continued').click();
  await text('Continuation').click();
  await button('Paste appearance').click();
  await paper.locator('text[font-size="31"]').filter({hasText: /^Continuation$/}).waitFor();
  assert.equal(await style.locator('option:checked').textContent(), 'Section heading');
  await button('Undo').click();
  await paper.locator('text[font-size="34"]').filter({hasText: /^Continuation$/}).waitFor();
  await button('Pages').click();
  await button('1 · Page 1').click();
  await text('Field notes').click();
  await button('Reset style overrides').click();
  assert.equal(await text('Field notes').getAttribute('font-size'), '34');
  await button('Manage paragraph styles').click();
  await button('Delete style').click();
  await button('Close styles').click();
  assert.equal(await style.inputValue(), '');
  assert.equal(await text('Field notes').getAttribute('font-size'), '34');
  await button('Undo').click();
  await style.locator('option:checked').filter({hasText: /^Section heading$/}).waitFor({state: 'attached'});
  assert.equal(await style.locator('option:checked').textContent(), 'Section heading');

  const pdfPath = await download('Export PDF', 'studio-paragraph-styles.pdf');
  const native = await page.evaluate(async encoded => {
    const {measureRun} = await import('/text-layout.js');
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const report = await loader.promise;
      const {items} = await (await report.getPage(1)).getTextContent();
      const label = items.find(item => item.str === 'Field notes');
      return {x: label.transform[4], width: label.width, height: label.height, expectedWidth: measureRun(1, 'Field notes', 34) * .82,
        selectable: items.some(item => item.str === 'Publication résumé')};
    } finally { await loader.destroy(); }
  }, (await readFile(pdfPath)).toString('base64'));
  assert.ok(Math.abs(native.width - native.expectedWidth) < .1, JSON.stringify(native));
  assert.equal(native.height, 34);
  assert.ok(Math.abs(native.x - (startX + 8)) < .01, JSON.stringify(native));
  assert.equal(native.selectable, true);
  const projectPath = await download('Save project', 'studio-paragraph-styles.folio.json');
  const saved = JSON.parse(await readFile(projectPath, 'utf8'));
  const shared = saved.paragraphStyles.find(entry => entry.name === 'Section heading');
  assert.equal(shared.spaceAfter, 12);
  assert.equal(shared.characterWidth, 82);
  assert.equal(shared.firstLineIndent, 8);
  assert.equal(shared.hangingIndent, 12);
  assert.ok(saved.pages.every(entry => entry.items.some(item => item.textBlock.paragraphStyleId === shared.id)));
  await page.locator('#open-file').setInputFiles(projectPath);
  await text('Field notes').waitFor();
  await text('Field notes').click();
  await page.keyboard.press('Control+c');
  await newBlank('Copied style proof');
  await page.keyboard.press('Control+v');
  await text('Field notes').waitFor();
  assert.equal(await text('Field notes').getAttribute('font-size'), '34');
  assert.equal(await style.locator('option:checked').textContent(), 'Section heading');

  for (const cover of [
    {id: 'the-grid-at-dusk', title: 'The Grid at Dusk', lines: ['The Grid', 'at Dusk'], color: '#f6e6cd'},
    {id: 'how-a-leaf-learns-summer', title: 'How a leaf learns summer', lines: ['How a leaf', 'learns', 'summer'], color: '#1e5140'}
  ]) {
    await page.locator('#template').selectOption(cover.id);
    await page.waitForFunction(title => document.getElementById('feedback').textContent === title, cover.title);
    await button('Layers').click();
    for (const [index, line] of cover.lines.entries()) {
      await button(line).click();
      const convert = button('Use paragraph styles');
      await convert.or(style).first().waitFor();
      if (await convert.isVisible()) await convert.click();
      if (!index && !(await style.inputValue())) {
        await button('Save as paragraph style').click();
        await set(dialog.getByRole('textbox', {name: 'Style name'}), 'Cover title');
        await button('Close styles').click();
      }
    }
    await button(cover.lines[0]).click();
    for (const line of cover.lines.slice(1)) await button(line).click({modifiers: ['Shift']});
    await page.getByRole('combobox', {name: 'Apply paragraph style', exact: true}).selectOption({label: 'Cover title'});
    await button(cover.lines[0]).click();
    await button('Manage paragraph styles').click();
    await dialog.getByLabel('Style Fill', {exact: true}).fill(cover.color);
    await set(dialog.getByRole('spinbutton', {name: 'Style Character width (%)'}), '95');
    await button('Close styles').click();
    assert.ok(Math.abs(await characterWidth(cover.lines[0]) - .95) < .001);
    for (const line of cover.lines) assert.equal(await text(line).getAttribute('fill'), cover.color);
    await download('Export PDF', cover.id + '-shared-title-style.pdf');
    await download('Save project', cover.id + '-shared-title-style.folio.json');
  }
  assert.deepEqual(errors, []);
  console.log('Paragraph styles verified: template title conversion, shared properties, paragraph spacing, continuation frames, overrides, detach and undo, portable project, and cross-project copy.');
} finally {
  await browser.close();
}
