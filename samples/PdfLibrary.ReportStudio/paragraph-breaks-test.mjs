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
  const button = name => page.getByRole('button', {name, exact: true});
  const toggle = page.getByRole('checkbox', {name: 'Keep two lines at paragraph breaks'});
  const texts = page.locator('#paper [data-item] text');

  async function number(name, value) {
    const input = page.getByRole('spinbutton', {name, exact: true});
    await input.fill(value);
    await input.press('Tab');
  }

  async function edit(value, bold = '') {
    await button('Edit on page').click();
    const dialog = page.getByRole('dialog', {name: 'Edit text on page'});
    const source = dialog.getByRole('textbox', {name: 'Page text'});
    await source.fill(value);
    if (bold) {
      await source.evaluate((node, word) => {
        const start = node.value.indexOf(word);
        node.setSelectionRange(start, start + word.length);
      }, bold);
      await dialog.getByRole('button', {name: 'Bold', exact: true}).click();
    }
    await dialog.getByRole('button', {name: 'Apply', exact: true}).click();
  }

  async function download(action, name) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    const path = join(output, name);
    await (await pending).saveAs(path);
    return path;
  }

  await page.goto(url);
  await page.locator('#paper text').filter({hasText: /^The Grid$/}).waitFor();
  await button('New').click();
  await page.getByLabel('Report title').fill('Paragraph break proof');
  await button('Create report').click();
  await button('Text').click();
  const point = await page.locator('#paper svg').first().evaluate(svg => {
    const position = new DOMPoint(55, 90).matrixTransform(svg.getScreenCTM());
    return {x: position.x, y: position.y};
  });
  await page.mouse.click(point.x, point.y);
  await number('Size (pt)', '18');
  await number('Leading (pt)', '22');
  await number('Wrap width (pt)', '150');
  await number('Frame height (pt)', '70');
  const copy = 'Alpha Bravo Charlie Delta';
  await edit(copy, 'Charlie');
  const columns = page.getByRole('combobox', {name: 'Columns', exact: true});
  await columns.selectOption('2');
  const runs = () => texts.evaluateAll(nodes => nodes.map(node => ({
    text: node.textContent, x: node.transform.baseVal.getItem(0).matrix.e
  })));
  const regular = await runs();
  assert.deepEqual(regular.map(run => run.text), copy.split(' '));
  assert.equal(regular[0].x, regular[2].x);
  assert.ok(regular[3].x > regular[2].x);
  await toggle.check();
  const protectedRuns = await runs();
  assert.deepEqual(protectedRuns.map(run => run.text), copy.split(' '));
  assert.ok(protectedRuns[2].x > protectedRuns[1].x);
  assert.equal(protectedRuns[2].x, protectedRuns[3].x);
  await page.getByRole('combobox', {name: 'Column fill', exact: true}).selectOption('balance');
  assert.deepEqual(await runs(), protectedRuns);

  await columns.selectOption('1');
  await number('Wrap width (pt)', '66');
  await button('Continue on next page').click();
  await button('Go to previous frame').click();
  assert.deepEqual(await texts.allTextContents(), ['Alpha', 'Bravo']);
  await button('Undo').click();
  await button('Redo').click();
  assert.deepEqual(await texts.allTextContents(), ['Alpha', 'Bravo']);
  await toggle.uncheck();
  assert.deepEqual(await texts.allTextContents(), ['Alpha', 'Bravo', 'Charlie']);
  await toggle.check();
  assert.deepEqual(await texts.allTextContents(), ['Alpha', 'Bravo']);
  await button('Go to next frame').click();
  assert.deepEqual(await texts.allTextContents(), ['Charlie', 'Delta']);
  assert.equal(await texts.first().getAttribute('font-family'), 'ReportBold');
  await number('Wrap width (pt)', '150');
  assert.deepEqual(await texts.allTextContents(), ['Delta'], 'The wider continuation would still start with a single line');
  await columns.selectOption('2');
  assert.deepEqual(await texts.allTextContents(), ['Charlie', 'Delta'], 'Two narrower columns can hold the pair together');
  const fill = page.getByRole('combobox', {name: 'Column fill', exact: true});
  await fill.selectOption('balance');
  assert.deepEqual(await texts.allTextContents(), ['Delta'], 'A balanced continuation would split the pair');
  await fill.selectOption('sequential');
  await columns.selectOption('1');
  await number('Wrap width (pt)', '66');
  await number('Frame height (pt)', '25');
  assert.deepEqual(await texts.allTextContents(), ['Delta'], 'Normal flow fits when continuation only has room for one line');
  await button('Undo').click();
  assert.deepEqual(await texts.allTextContents(), ['Charlie', 'Delta']);

  await button('Go to previous frame').click();
  await number('Frame height (pt)', '46');
  await edit('Notes\n' + copy);
  assert.deepEqual(await texts.allTextContents(), ['Notes']);
  await button('Go to next frame').click();
  assert.deepEqual(await texts.allTextContents(), copy.split(' '));
  const project = await download('Save project', 'studio-paragraph-breaks.folio.json');
  const scene = JSON.parse(await readFile(project, 'utf8'));
  const first = scene.pages[0].items.find(item => item.textBlock).textBlock;
  assert.equal(first.keepParagraphLines, true);
  assert.equal(scene.stories[first.thread], 'Notes\n' + copy);
  await page.locator('#open-file').setInputFiles(project);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.deepEqual(await texts.allTextContents(), ['Notes']);

  const pdf = await download('Export PDF', 'studio-paragraph-breaks.pdf');
  const bytes = await readFile(pdf);
  const pages = await page.evaluate(async encoded => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const doc = await loader.promise;
      const results = [];
      for (let index = 1; index <= doc.numPages; index++) {
        const pdfPage = await doc.getPage(index);
        const content = await pdfPage.getTextContent();
        results.push(content.items.map(item => item.str).join(' ').replace(/\s+/g, ' ').trim());
      }
      return results;
    } finally {
      await loader.destroy();
    }
  }, bytes.toString('base64'));
  assert.deepEqual(pages, ['Notes', copy]);

  await texts.first().click();
  await toggle.uncheck();
  await edit(copy + '\nNotes');
  assert.deepEqual(await texts.allTextContents(), ['Alpha', 'Bravo']);
  await button('Go to next frame').click();
  const beforeIndent = await runs();
  assert.deepEqual(beforeIndent.map(run => run.text), ['Charlie', 'Delta', 'Notes']);
  await number('First-line indent (pt)', '4');
  await number('Hanging indent (pt)', '9');
  assert.deepEqual(await runs(), beforeIndent.map(run => ({...run, x: run.x + (run.text === 'Notes' ? 4 : 9)})));

  const layout = await page.evaluate(async () => {
    const {layoutFrame} = await import('/text-layout.js');
    const block = {x: 0, baseline: 20, width: 112, height: 28, font: 3, size: 10, leading: 14, color: 0,
      fixedLeading: true, firstLineIndent: 7, hangingIndent: 11, columns: {count: 2, gutter: 8, balance: false}};
    const text = 'one two three four five six seven';
    const runs = result => result.commands.filter(command => command.op === 'text')
      .map(command => ({text: command.text, x: command.values[1]}));
    const columns = runs(layoutFrame(block, 200, text));
    const wrapped = runs(layoutFrame({...block, columns: undefined, width: 90, firstLineIndent: 24}, 200, text,
      [{start: 0, end: 3, color: 0x224466}], () => () => ({left: 20, width: 70})));
    return {columns, wrapped};
  });
  assert.deepEqual(layout.columns.map(run => run.x), [7, 11, 71, 71]);
  assert.equal(layout.wrapped[0].x, 24);

  const justification = await page.evaluate(async () => {
    const {layoutFrame} = await import('/text-layout.js');
    const block = {x: 10, baseline: 20, width: 84, font: 3, size: 10, leading: 14, color: 0,
      fixedLeading: true, alignment: 'justify'};
    const text = 'one two three four five\nNext line.';
    const runs = (options = {}, styles, wrap) => layoutFrame({...block, ...options}, 200, text, styles, wrap)
      .commands.filter(command => command.op === 'text').map(command => ({
        text: command.text, x: command.values[1], end: command.values[1] + command.values[4]
      }));
    return {plain: runs(), styled: runs({width: 100}, [{start: 4, end: 8, color: 0x224466}],
      () => () => ({left: 26, width: 84})), frameEnd: runs({height: 15}),
      wideGaps: runs({width: 68}), left: runs({alignment: 'left', width: 68})};
  });
  const justified = [{text: 'one ', x: 10, end: 34}, {text: 'two ', x: 37, end: 61},
    {text: 'three', x: 64, end: 94}];
  assert.deepEqual(justification.plain.slice(0, 3), justified);
  assert.deepEqual(justification.plain[3], {text: 'four five', x: 10, end: 64});
  assert.deepEqual(justification.plain[4], {text: 'Next line.', x: 10, end: 70});
  assert.deepEqual(justification.styled.slice(0, 3),
    justified.map(run => ({...run, x: run.x + 16, end: run.end + 16})));
  assert.deepEqual(justification.frameEnd, justified);
  assert.deepEqual(justification.wideGaps[0], justification.left[0]);

  assert.deepEqual(errors, []);
  console.log('Paragraph breaks and indents verified in columns, linked frames, project round trip, and native PDF.');
} finally {
  await browser.close();
}
