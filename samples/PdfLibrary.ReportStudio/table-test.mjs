import assert from 'node:assert/strict';
import { mkdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto(baseUrl);
  await page.locator('#paper text').filter({hasText:/^The Grid$/}).waitFor();

  await page.locator('#template').selectOption('how-a-leaf-learns-summer');
  await page.getByRole('status').filter({hasText:/^How a leaf learns summer$/i}).waitFor();
  await page.getByRole('button',{name:'2 · Page 2',exact:true}).click();
  await page.getByRole('button',{name:'Layers',exact:true}).click();
  await page.getByRole('button',{name:'Greenhouse trial results',exact:true}).click();
  const originalMeasurement = page.getByRole('spinbutton',{name:'Harvest, kg 30% shade',exact:true});
  await originalMeasurement.fill('57');
  await originalMeasurement.press('Tab');
  await page.locator('#paper text').filter({hasText:/^57$/}).waitFor();
  assert.equal(await page.getByRole('spinbutton',{name:'Water per kg, liters 30% shade',exact:true}).inputValue(),'54');
  await page.locator('#paper text').filter({hasText:/yielded 57 kg/}).waitFor();
  await page.screenshot({path:join(output,'studio-trial-table.png')});
  const leafPdf = page.waitForEvent('download');
  await page.getByRole('button',{name:'Export PDF',exact:false}).click();
  await (await leafPdf).saveAs(join(output,'studio-edited-trial-table.pdf'));

  await page.getByRole('button',{name:'New',exact:true}).click();
  await page.getByRole('textbox',{name:'Report title'}).fill('Pilot results');
  await page.getByRole('button',{name:'Create report'}).click();
  await page.getByRole('button',{name:'Insert table'}).click();
  const insert = page.getByRole('dialog',{name:'Insert table'});
  await insert.getByRole('spinbutton',{name:'Rows'}).fill('0');
  await insert.getByRole('button',{name:'Create table'}).click();
  await page.getByRole('button',{name:'Edit cells',exact:true}).click();

  const sheet = page.getByRole('dialog',{name:'Edit table data'});
  const rows = [
    ['Region','Observations','Readiness'],
    ['North site','18','Ready'],['South site','14','In review'],['East site','12','Ready'],
    ['West site','29','Scheduled'],['Hill station','7','Ready'],['River station','19','In review'],
    ['Meadow unit','5','Ready'],['Harbor unit','12','Scheduled']
  ];
  await sheet.getByRole('textbox',{name:'Header 1',exact:true}).evaluate((input, text) => {
    const clipboard = new DataTransfer();
    clipboard.setData('text/plain',text);
    input.dispatchEvent(new ClipboardEvent('paste',{clipboardData:clipboard,bubbles:true,cancelable:true}));
  }, rows.map(row => row.join('\t')).join('\n'));
  assert.equal(await sheet.getByRole('textbox',{name:'Row 8, column 1',exact:true}).inputValue(),'Harbor unit');
  await sheet.getByRole('textbox',{name:'Header 2',exact:true}).focus();
  await sheet.getByRole('combobox',{name:'Body alignment'}).selectOption('right');
  await sheet.getByRole('button',{name:'Add column',exact:true}).click();
  await page.waitForFunction(() => {
    const header = document.querySelector('#cell-sheet input[data-row="-1"][data-column="2"]');
    return header?.value === 'Column 3' && document.activeElement === header;
  });
  await sheet.getByRole('button',{name:'Delete column',exact:true}).click();
  await sheet.getByRole('button',{name:'Apply',exact:true}).click();
  await page.locator('#paper text').filter({hasText:/^Harbor unit$/}).waitFor();
  const dividers = page.locator('#paper .table-column-grip');
  assert.equal(await dividers.count(), 2);
  const divider = dividers.first();
  const positions = () => dividers.evaluateAll(lines => lines.map(line => Number(line.getAttribute('x1'))));
  const [original, nextBoundary] = await positions();
  const grab = () => divider.evaluate(line => {
    const matrix = line.getScreenCTM();
    const y = Number(line.getAttribute('y1')) + 14;
    const {x, y: screenY} = new DOMPoint(Number(line.getAttribute('x1')), y).matrixTransform(matrix);
    return {x, y: screenY, scale: matrix.a};
  });
  const moveDivider = async delta => {
    const {x, y, scale} = await grab();
    await page.mouse.move(x, y);
    await page.mouse.down();
    await page.mouse.move(x + delta * scale, y, {steps: 5});
  };
  const headerX = () => page.locator('#paper').getByText('Observations', {exact: true}).evaluate(node => {
    const canvas = document.querySelector('#paper > svg');
    return new DOMPoint().matrixTransform(canvas.getScreenCTM().inverse().multiply(node.getScreenCTM())).x;
  });
  const originalHeader = await headerX();
  await moveDivider(29);
  await page.waitForFunction(({x}) =>
    Math.abs(Number(document.querySelector('#paper .table-column-grip').getAttribute('x1')) - x) < .5,
  {x: original + 29});
  assert.ok((await headerX()) > originalHeader + 28);
  assert.ok(Math.abs((await positions())[1] - nextBoundary) < .001);
  await page.keyboard.press('Escape');
  await page.mouse.up();
  assert.deepEqual(await positions(), [original, nextBoundary]);
  assert.equal(await headerX(), originalHeader);
  await moveDivider(29);
  await page.mouse.up();
  const [widened] = await positions();
  assert.ok(Math.abs(widened - original - 29) < .5);
  await page.getByRole('button', {name: 'Undo', exact: true}).click();
  assert.deepEqual(await positions(), [original, nextBoundary]);
  await page.getByRole('button', {name: 'Redo', exact: true}).click();
  assert.ok(Math.abs((await positions())[0] - widened) < .001);

  await page.getByRole('spinbutton',{name:'Frame height (pt)',exact:true}).fill('112');
  await page.getByRole('spinbutton',{name:'Frame height (pt)',exact:true}).press('Tab');
  assert.equal(await page.locator('#paper text').filter({hasText:/^Harbor unit$/}).count(),0);
  await page.getByText('Rows 1–3 of 8 · 5 overset',{exact:true}).waitFor();
  await page.getByRole('button',{name:'Export PDF',exact:false}).click();
  const review = page.getByRole('dialog',{name:'Overset text'});
  await review.getByRole('button',{name:/5 rows/}).click();

  await page.getByRole('button',{name:'Continue table on next page',exact:true}).click();
  assert.match(await page.locator('#page-meta').textContent(),/2 of 2/);
  await page.locator('#paper text').filter({hasText:/^Region$/}).waitFor();
  assert.ok(Math.abs((await headerX()) - originalHeader - 29) < .5);
  await page.locator('#paper text').filter({hasText:/^Harbor unit$/}).waitFor();
  assert.equal(await page.locator('#paper text').filter({hasText:/^North site$/}).count(),0);
  await page.getByText('Rows 4–8 of 8',{exact:true}).waitFor();
  await page.getByRole('button',{name:'Pages',exact:true}).click();
  await page.getByRole('button', {name: '1 · Page 1', exact: true}).click();
  await page.locator('#paper').getByText('North site', {exact: true}).click();
  await page.getByRole('button', {name: 'Go to next table frame', exact: true}).press('Enter');
  await page.getByText('Rows 4–8 of 8', {exact: true}).waitFor();
  assert.match(await page.locator('#page-meta').textContent(), /2 of 2/);
  await page.screenshot({path:join(output,'studio-table-continuation.png')});

  const pdf = page.waitForEvent('download');
  await page.getByRole('button',{name:'Export PDF',exact:false}).click();
  const pdfPath = join(output, 'studio-table-flow.pdf');
  await (await pdf).saveAs(pdfPath);
  const printedColumns = await page.evaluate(async bytes => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(bytes), wasmUrl: runtime + 'wasm/'});
    try {
      const pdf = await loader.promise;
      return await Promise.all([1, 2].map(async number => {
        const {items} = await (await pdf.getPage(number)).getTextContent();
        return items.find(item => item.str === 'Observations')?.transform[4];
      }));
    } finally { await loader.destroy(); }
  }, (await readFile(pdfPath)).toString('base64'));
  for (const x of printedColumns) assert.ok(Math.abs(x - originalHeader - 29) < .5, String(x));
  const project = page.waitForEvent('download');
  await page.getByRole('button',{name:'Save project'}).click();
  const projectPath = join(output,'studio-table-flow.folio.json');
  await (await project).saveAs(projectPath);
  const saved = JSON.parse(await readFile(projectPath, 'utf8'));
  const [table] = Object.values(saved.tables);
  assert.deepEqual(table.rows, rows.slice(1));
  const [left, middle, right] = table.columns;
  assert.ok(left.weight > 1 && middle.weight < 1);
  assert.ok(Math.abs(left.weight + middle.weight - 2) < .000001);
  assert.equal(right.weight, 1);
  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByRole('button',{name:'2 · Table continuation',exact:true}).click();
  await page.locator('#paper text').filter({hasText:/^Harbor unit$/}).waitFor();
  assert.deepEqual(errors, []);
  console.log('Table authoring verified: approved trial table, spreadsheet paste, live column resizing and undo, overflow detection, row flow, repeating headers, PDF, and project reopening.');
} finally {
  await browser.close();
}
