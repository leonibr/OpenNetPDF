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
  const field = label => page.getByLabel(label, {exact: true});
  const paper = page.locator('#paper');
  const paint = paper.locator('linearGradient');
  const path = paper.locator('path[data-gradient]');
  async function set(label, value) {
    const input = page.locator('#properties').getByLabel(label, {exact: true});
    await input.fill(value);
    await input.press('Tab');
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 22_000});
    const accepted = name === 'Export PDF' ? page.waitForResponse(response =>
      response.url().endsWith('/api/export') && response.request().method() === 'POST', {timeout: 18_000}) : null;
    await button(name).click();
    if (accepted) {
      const response = await accepted;
      if (!response.ok()) {
        pending.catch(() => {});
        assert.fail(await response.text());
      }
    }
    const target = join(output, filename);
    await (await pending).saveAs(target);
    return target;
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('New').click();
  await field('Report title').fill('Gradient proof');
  await button('Create report').click();
  await button('Rectangle').click();
  const box = await paper.boundingBox();
  const point = (x,y) => [box.x + x * box.width / 612, box.y + y * box.height / 792];
  await page.mouse.move(...point(72, 162));
  await page.mouse.down();
  await page.mouse.move(...point(540, 450), {steps: 8});
  await page.mouse.up();
  await page.getByRole('combobox', {name: 'Fill type', exact: true}).selectOption('gradient');
  await set('Start color', '#12254b');
  await set('End color', '#e4b46b');
  await button('Add color stop').click();
  await set('Stop 1 color', '#2d786d');
  await set('Stop 1 (%)', '62');
  await set('Fill opacity (%)', '85');
  await set('Angle (°)', '24');
  assert.notEqual(await paint.getAttribute('y1'), await paint.getAttribute('y2'));
  await button('Draw gradient direction').click();
  await page.mouse.move(...point(125, 200));
  await page.mouse.down();
  await page.mouse.move(...point(125, 360), {steps: 7});
  assert.notEqual(await paint.getAttribute('y1'), await paint.getAttribute('y2'));
  await page.mouse.up();
  assert.equal(await page.locator('#properties').getByLabel('Angle (°)', {exact: true}).inputValue(), '90');
  await set('Angle (°)', '0');
  assert.equal(await paint.getAttribute('y1'), await paint.getAttribute('y2'));
  assert.equal(await path.getAttribute('fill-opacity'), '0.85');
  assert.deepEqual(await paint.locator('stop').evaluateAll(stops =>
    stops.map(stop => [stop.getAttribute('offset'), stop.getAttribute('stop-color')])),
    [['0', '#12254b'], ['0.62', '#2d786d'], ['1', '#e4b46b']]);

  await button('Edit nodes').click();
  const anchor = paper.locator('[data-node="1"][data-part="anchor"]');
  const handle = await anchor.boundingBox();
  await page.mouse.move(handle.x + handle.width / 2, handle.y + handle.height / 2);
  const original = await paint.getAttribute('x2');
  await page.mouse.down();
  await page.mouse.move(handle.x + handle.width / 2 + 22, handle.y + handle.height / 2 - 9, {steps: 6});
  assert.notEqual(await paint.getAttribute('x2'), original);
  await page.mouse.up();
  await button('Undo').click();
  assert.equal(await paint.getAttribute('x2'), original);
  await button('Select').click();
  await page.mouse.click(...point(50, 100));

  const projectPath = await download('Save project', 'studio-gradient.folio.json');
  const project = JSON.parse(await readFile(projectPath, 'utf8'));
  const gradient = project.pages[0].items[0].commands.find(command => command.op === 'gradient-fill');
  assert.equal(gradient.values.length, 20);
  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await paint.locator('stop').count(), 3);
  await paper.screenshot({path: join(output, 'studio-gradient.png')});
  await download('Export PDF', 'studio-gradient.pdf');

  gradient.values[12] = 0;
  const invalid = await page.request.post(url + '/api/export', {data: project});
  assert.equal(invalid.status(), 400);
  await page.mouse.click(...point(200, 230));
  for (const name of ['Start color', 'Stop 1 color', 'End color']) await set(name, '#12254b');
  await set('Start opacity (%)', '0');
  await set('Stop 1 opacity (%)', '25');
  await set('End opacity (%)', '100');
  assert.deepEqual(await paint.locator('stop').evaluateAll(stops =>
    stops.map(stop => stop.getAttribute('stop-opacity'))), ['0', '0.25', '1']);
  await button('Add color stop').click();
  assert.deepEqual(await paint.locator('stop').evaluateAll(stops =>
    stops.map(stop => stop.getAttribute('stop-opacity'))), ['0', '0.125', '0.25', '1']);
  await button('Undo').click();
  await button('Draw gradient direction').click();
  await page.mouse.move(...point(125, 250));
  await page.mouse.down();
  await page.mouse.move(...point(400, 250), {steps: 7});
  await page.mouse.up();
  assert.equal(await page.locator('#properties').getByLabel('Angle (°)', {exact: true}).inputValue(), '0');
  await set('Rotation (°)', '12');
  await button('Select').click();
  await page.mouse.click(...point(50, 100));

  const alphaProjectPath = await download('Save project', 'studio-alpha-gradient.folio.json');
  const alphaProject = JSON.parse(await readFile(alphaProjectPath, 'utf8'));
  const alphaGradient = alphaProject.pages[0].items[0].commands.find(command => command.op === 'gradient-alpha-fill');
  assert.deepEqual(alphaGradient.values.slice(8).filter((_, index) => index % 5 === 4), [0, .25, 1]);
  await page.locator('#open-file').setInputFiles(alphaProjectPath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await paint.locator('stop').nth(1).getAttribute('stop-opacity'), '0.25');
  await paper.screenshot({path: join(output, 'studio-alpha-gradient.png')});
  const alphaPdf = await download('Export PDF', 'studio-alpha-gradient.pdf');
  assert.ok((await readFile(alphaPdf)).includes(Buffer.from('/S /Luminosity')));
  alphaGradient.values[12] = 1.01;
  assert.equal((await page.request.post(url + '/api/export', {data: alphaProject})).status(), 400);

  for (const cover of [
    {id: 'the-grid-at-dusk', color: '#e3a763', angle: '25', opacity: '22'},
    {id: 'how-a-leaf-learns-summer', color: '#9cb658', angle: '58', opacity: '24'}
  ]) {
    await page.locator('#template').selectOption(cover.id);
    await page.waitForFunction(title => document.getElementById('feedback').textContent === title,
      cover.id === 'the-grid-at-dusk' ? 'The Grid at Dusk' : 'How a leaf learns summer');
    await button('Layers').click();
    await button('Tint').click();
    await button('Edit path and gradient').click();
    await page.getByRole('combobox', {name: 'Fill type', exact: true}).selectOption('gradient');
    await set('End color', cover.color);
    await set('Angle (°)', cover.angle);
    await set('Fill opacity (%)', cover.opacity);
    await button('Pages').click();
    await download('Save project', cover.id + '-gradient-cover.folio.json');
    const started = performance.now();
    const exported = await download('Export PDF', cover.id + '-gradient-cover.pdf');
    console.log(cover.id + ' PDF export took ' + Math.round(performance.now() - started) + ' ms.');
    assert.ok((await readFile(exported)).includes(Buffer.from('/ShadingType 2')));
  }
  await page.locator('#template').selectOption('the-grid-at-dusk');
  await page.waitForFunction(() => document.getElementById('feedback').textContent === 'The Grid at Dusk');
  await button('Layers').click();
  const fade = page.locator('#nav-scroll .layer').filter({has: button('Photo fade')});
  await fade.nth(0).getByRole('button', {name: 'Hide layer'}).click();
  await fade.nth(1).getByRole('button', {name: 'Hide layer'}).click();
  await button('Tint').click();
  if (await button('Edit path and gradient').count()) {
    await button('Edit path and gradient').click();
    await page.getByRole('combobox', {name: 'Fill type', exact: true}).selectOption('gradient');
  }
  await set('Layer name', 'Cover fade');
  await set('Angle (°)', '90');
  await set('Fill opacity (%)', '100');
  await set('Start color', '#0e1a2c');
  await set('End color', '#0e1a2c');
  await set('Start opacity (%)', '56');
  await set('End opacity (%)', '91');
  for (let count = 0; count < 3; count++) await button('Add color stop').click();
  for (const [index, position] of [[3, '82'], [2, '64'], [1, '42']]) await set('Stop ' + index + ' (%)', position);
  for (const [index, opacity] of [[1, '15'], [2, '15'], [3, '91']]) await set('Stop ' + index + ' opacity (%)', opacity);
  await button('Pages').click();
  const gridPath = await download('Save project', 'the-grid-at-dusk-smooth-cover.folio.json');
  const grid = JSON.parse(await readFile(gridPath, 'utf8'));
  const coverItems = grid.pages[0].items;
  assert.equal(coverItems.filter(item => item.name === 'Photo fade' && item.hidden).length, 2);
  assert.ok(coverItems.find(item => item.name === 'Cover fade').commands.some(cmd => cmd.op === 'gradient-alpha-fill'));
  await page.locator('#open-file').setInputFiles(gridPath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await paper.screenshot({path: join(output, 'the-grid-at-dusk-smooth-cover.png')});
  const gridPdf = await download('Export PDF', 'the-grid-at-dusk-smooth-cover.pdf');
  assert.ok((await readFile(gridPdf)).includes(Buffer.from('/S /Luminosity')));
  assert.deepEqual(errors, []);
  console.log('Gradient authoring verified: native color and opacity gradients, transformed rendering, project round-trip, malformed stop rejection, and a rebuilt Grid cover fade.');
} finally {
  await browser.close();
}
