import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const ink = '#ff7a45';

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(20000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const choose = (name, value) => page.getByRole('combobox', {name, exact: true}).selectOption(value);
  const paper = page.locator('#paper');
  const vector = paper.locator('[data-item]').filter({has: page.locator('path[stroke="' + ink + '"]')});
  const line = vector.locator('path[stroke="' + ink + '"]');

  async function point(x, y) {
    return paper.locator(':scope > svg').evaluate((svg, [x, y]) =>
      new DOMPoint(x, y).matrixTransform(svg.getScreenCTM()).toJSON(), [x, y]);
  }

  async function drag(start, end) {
    await page.mouse.move(start.x, start.y);
    await page.mouse.down();
    await page.mouse.move(end.x, end.y, {steps: 7});
    await page.mouse.up();
  }

  async function click(x, y) {
    const at = await point(x, y);
    await page.mouse.click(at.x, at.y);
  }

  async function field(name, value) {
    const input = page.getByLabel(name, {exact: true});
    await input.fill(value);
    await input.press('Tab');
  }

  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('2 · Page 2').click();
  await button('Snap').click();
  await button('Rectangle').click();
  await drag(await point(27, 190), await point(244, 282));
  await choose('Fill type', 'none');
  await field('Stroke color', ink);
  await field('Stroke width (pt)', '8');
  await choose('Stroke pattern', 'dashed');
  await choose('Line ends', 'butt');
  await choose('Line joins', 'bevel');
  await line.waitFor();
  assert.equal(await line.getAttribute('stroke-width'), '8');
  assert.equal(await line.getAttribute('stroke-dasharray'), '32 20');
  assert.equal(await line.getAttribute('stroke-linejoin'), 'bevel');
  assert.equal(await vector.locator('path').count(), 1);
  const json = await download('Save project');
  const scene = JSON.parse(json);
  const annotation = scene.pages[1].items.at(-1);
  assert.deepEqual(annotation.vector.stroke, {color: ink, width: 8, opacity: 1, pattern: 'dashed', cap: 'butt', join: 'bevel'});

  const requested = page.waitForResponse(response => response.url().endsWith('/api/export?proof=true'));
  await button('Print proof').click();
  const proofResponse = await requested;
  if (!proofResponse.ok()) assert.fail(await proofResponse.text());
  const proof = page.locator('#proof-viewport[data-page="2"] canvas');
  await proof.waitFor({timeout: 45000});
  const [origin] = annotation.vector.points;
  const [dash, gap] = await proof.evaluate((canvas, {x, y}) => {
    const sample = offset => [...canvas.getContext('2d').getImageData(
      Math.round(canvas.width * (x + offset) / 612), Math.round(canvas.height * y / 792), 1, 1).data];
    return [sample(15), sample(42)];
  }, origin);
  assert.deepEqual(dash, [255, 122, 69, 255]);
  assert.notDeepEqual(gap, dash);
  await button('Close print proof').click();
  const pdf = (await download('Export PDF')).toString('latin1');
  assert.ok(/8 w\n(?:\/\S+ gs\n)?0 J\n2 j\n\[32 20 \] 0 d\n/.test(pdf), 'Native border stroke operators');
  await mkdir(output, {recursive: true});
  await field('Stroke width (pt)', '3');
  await choose('Line ends', 'round');
  await page.screenshot({path: join(output, 'the-grid-at-dusk-vector-stroke.png')});

  await choose('Fill type', 'gradient');
  assert.equal(await vector.locator('path[data-gradient]').count(), 1);
  await button('Edit nodes').click();
  const node = paper.locator('[data-node="0"][data-part="anchor"]');
  const handle = await node.boundingBox();
  const start = {x: handle.x + handle.width / 2, y: handle.y + handle.height / 2};
  const original = await line.getAttribute('d');
  await drag(start, {x: start.x + 18, y: start.y + 13});
  assert.notEqual(await line.getAttribute('d'), original);
  assert.equal(await line.getAttribute('d'), await vector.locator('path[data-gradient]').getAttribute('d'));
  await button('Undo').click();
  assert.equal(await line.getAttribute('d'), original);

  const corrupt = structuredClone(scene);
  corrupt.pages[1].items.at(-1).commands.find(command => command.op === 'stroke-style').values[0] = -5;
  const bad = await page.request.post(url + '/api/export', {data: corrupt});
  assert.equal(bad.status(), 400);
  const error = await bad.json();
  assert.match(error.error, /Invalid stroke style/);

  await page.getByRole('combobox', {name: 'Report template'}).selectOption('how-a-leaf-learns-summer');
  await paper.getByText('learns', {exact: true}).waitFor();
  await button('3 · Page 3').click();
  await button('Pen tool').click();
  await click(200, 125);
  await click(260, 150);
  await click(320, 122);
  await page.keyboard.press('Enter');
  await field('Line color', ink);
  await field('Stroke width (pt)', '5');
  await choose('Stroke pattern', 'dotted');
  await field('Stroke opacity (%)', '60');
  await line.waitFor();
  assert.equal(await line.getAttribute('stroke-linecap'), 'round');
  assert.equal(await line.getAttribute('stroke-opacity'), '0.6');
  assert.equal(await line.getAttribute('stroke-dasharray'), '1.25 11.25');
  const pathId = await vector.getAttribute('data-item');
  const taper = page.getByRole('checkbox', {name: 'Tapered stroke', exact: true});
  await taper.check();
  await field('Stroke end width (pt)', '0');
  const ribbon = paper.locator('[data-item=' + JSON.stringify(pathId) + '] path[fill="' + ink + '"]');
  assert.equal(await ribbon.getAttribute('fill-opacity'), '0.6');
  await button('Undo').click();
  assert.equal(await page.getByLabel('Stroke end width (pt)', {exact: true}).inputValue(), '2.5');
  await taper.uncheck();
  assert.equal(await line.getAttribute('stroke-dasharray'), '1.25 11.25');
  const portable = await download('Save project');
  await page.locator('#open-file').setInputFiles({name: 'stroke.folio.json', mimeType: 'application/json', buffer: portable});
  await page.locator('#feedback').filter({hasText: 'Project opened'}).waitFor();
  await button('3 · Page 3').click();
  await line.waitFor();
  assert.equal(await line.getAttribute('stroke-width'), '5');
  assert.equal(await line.getAttribute('stroke-linecap'), 'round');
  assert.ok(/5 w\n(?:\/\S+ gs\n)?1 J\n/.test((await download('Export PDF')).toString('latin1')), 'Native rounded line cap');
  assert.deepEqual(errors, []);
  console.log('Vector strokes verified on both reports: editable borders and open lines, native dash and gap, matching node geometry, validation, undo, and portable project.');
} finally {
  await browser.close();
}
