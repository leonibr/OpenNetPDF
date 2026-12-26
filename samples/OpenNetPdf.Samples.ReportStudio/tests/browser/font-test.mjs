import assert from 'node:assert/strict';
import { mkdir, readFile } from 'node:fs/promises';
import { join } from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath:process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  await page.goto(baseUrl);
  await page.locator('#paper text').filter({hasText:/^The Grid$/}).waitFor();

  const fixture = 'tests/fixtures/I11/ABeeZee-Regular.ttf';
  const fontData = (await readFile(fixture)).toString('base64');
  let inspections = 0;
  const onRequest = request => { if (new URL(request.url()).pathname === '/api/fonts/inspect') inspections++; };
  page.on('request', onRequest);
  const conflict = await page.evaluate(async data => {
    const {prepareFonts} = await import('/fonts.js');
    const asset = {id: crypto.randomUUID(), name: 'Concurrent font', data};
    const first = prepareFonts([asset]);
    const second = prepareFonts([asset]);
    const mismatch = prepareFonts([{...asset, data: data + 'A'}]).catch(error => error.message);
    const [, , message] = await Promise.all([first, second, mismatch]);
    return message;
  }, fontData);
  assert.equal(inspections, 1);
  assert.equal(conflict, 'Two different font files share an identifier.');
  page.off('request', onRequest);

  await page.getByRole('button',{name:'Manage fonts'}).click();
  const library = page.getByRole('dialog',{name:'Document fonts'});
  await library.locator('#font-file').setInputFiles({
    name:'invalid.ttf', mimeType:'font/ttf', buffer:Buffer.from('not a true type font')
  });
  await library.getByRole('status').filter({hasText:/Use a TrueType/}).waitFor();
  await library.locator('#font-file').setInputFiles(fixture);
  await library.getByRole('status').filter({hasText:/ABeeZee-Regular is available/}).waitFor();
  await library.getByRole('button',{name:'Close',exact:true}).click();

  const title = page.locator('#paper text').filter({hasText:/^The Grid$/});
  await title.click();
  await page.getByRole('combobox',{name:'Font',exact:true}).selectOption({label:'ABeeZee-Regular'});
  const customFamily = await title.getAttribute('font-family');
  assert.match(customFamily,/^FolioCustom/);
  assert.ok(await page.evaluate(family => document.fonts.check('112px ' + family),customFamily));
  const sourceSize = page.getByRole('spinbutton', {name: 'Size (pt)', exact: true});
  await sourceSize.fill('28');
  await sourceSize.press('Tab');
  await title.click();
  await page.keyboard.press('Control+Alt+c');
  await page.getByRole('status').filter({hasText: 'Appearance copied'}).waitFor();
  await page.keyboard.press('Control+c');

  await page.getByRole('button',{name:'New',exact:true}).click();
  await page.getByRole('textbox',{name:'Report title'}).fill('Font proof');
  await page.getByRole('button',{name:'Create report'}).click();
  await page.getByRole('button', {name:'Text', exact:true}).click();
  const point = await page.locator('#paper svg').first().evaluate(svg => {
    const screen = new DOMPoint(90,415).matrixTransform(svg.getScreenCTM());
    return {x:screen.x, y:screen.y};
  });
  await page.mouse.click(point.x, point.y);
  const content = page.getByRole('textbox', {name:'Text', exact:true});
  await content.fill('Type sample');
  await content.press('Tab');
  const target = page.locator('#paper text').filter({hasText:/^Type sample$/});
  const width = await page.getByRole('spinbutton',{name:'Wrap width (pt)'}).inputValue();
  await page.getByRole('button',{name:'Commands',exact:true}).click();
  const commands = page.getByRole('dialog',{name:'Commands',exact:true});
  await commands.getByRole('combobox',{name:'Search commands'}).fill('paste appearance');
  await commands.getByRole('option',{name:/Paste appearance/}).click();
  await page.getByRole('status').filter({hasText:'Appearance pasted'}).waitFor();
  assert.equal(await target.getAttribute('font-family'),customFamily);
  assert.equal(await target.getAttribute('font-size'),'28');
  assert.equal(await page.getByRole('spinbutton',{name:'Wrap width (pt)'}).inputValue(),width);
  await page.getByRole('button',{name:'Undo',exact:true}).click();
  assert.notEqual(await target.getAttribute('font-family'),customFamily);
  await page.getByRole('button',{name:'Redo',exact:true}).click();
  assert.equal(await target.getAttribute('font-family'),customFamily);
  await page.locator('#paper').click();
  await page.keyboard.press('Control+v');
  await title.waitFor();
  assert.equal(await title.getAttribute('font-family'),customFamily);

  const project = page.waitForEvent('download');
  await page.getByRole('button',{name:'Save project'}).click();
  const path = join(output,'studio-font-proof.folio.json');
  await (await project).saveAs(path);
  const pdf = page.waitForEvent('download');
  await page.getByRole('button',{name:/Export PDF/}).click();
  await (await pdf).saveAs(join(output,'studio-font-proof.pdf'));

  await page.reload();
  await title.waitFor();
  assert.match(await title.getAttribute('font-family'),/^FolioCustom/);
  await page.locator('#open-file').setInputFiles(path);
  await title.waitFor();
  assert.match(await title.getAttribute('font-family'),/^FolioCustom/);
  assert.equal(await target.getAttribute('font-family'),await title.getAttribute('font-family'));
  assert.deepEqual(errors,[]);
  console.log('Font authoring verified: invalid input rejection, native validation, preview, copy across projects, PDF, and portable font assets.');
} finally {
  await browser.close();
}
