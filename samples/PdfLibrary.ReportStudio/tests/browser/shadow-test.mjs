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
  const field = name => page.getByLabel(name, {exact: true});
  const paper = page.locator('#paper');
  const filters = paper.locator('filter');
  async function set(name, value) {
    const input = field(name);
    await input.fill(value);
    await input.press('Tab');
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('New').click();
  await field('Report title').fill('Drop shadow proof');
  await button('Create report').click();
  await button('Rectangle').click();
  const box = await paper.boundingBox();
  const point = (x, y) => [box.x + x * box.width / 612, box.y + y * box.height / 792];
  await page.mouse.move(...point(72, 150));
  await page.mouse.down();
  await page.mouse.move(...point(260, 276), {steps: 8});
  await page.mouse.up();
  await button('Enable drop shadow').click();
  await set('Shadow color', '#192940');
  await set('Shadow opacity (%)', '68');
  await set('Shadow X offset (pt)', '14');
  await set('Shadow Y offset (pt)', '16');
  await set('Shadow blur (pt)', '8');
  await paper.locator('filter[width]').waitFor({state: 'attached'});
  assert.equal(await filters.locator('feGaussianBlur').getAttribute('stdDeviation'), '8');
  assert.equal(await filters.locator('feOffset').getAttribute('dx'), '14');
  assert.equal(await filters.locator('feOffset').getAttribute('dy'), '16');

  await button('Remove drop shadow').click();
  assert.equal(await filters.count(), 0);
  await button('Undo').click();
  assert.equal(await field('Shadow opacity (%)').inputValue(), '68');

  await button('Place image').click();
  await button('Greenhouse crops').click();
  await button('Crop photo').click();
  await page.getByRole('combobox', {name: 'Mask', exact: true}).selectOption('ellipse');
  await set('X (pt)', '108');
  await set('Y (pt)', '360');
  await set('Rotation (°)', '12');
  await button('Enable drop shadow').click();
  await set('Shadow blur (pt)', '0');
  await set('Shadow X offset (pt)', '16');
  await set('Shadow Y offset (pt)', '18');
  await set('Shadow color', '#773a28');
  await set('Shadow opacity (%)', '60');
  await button('Select').click();
  await page.mouse.click(...point(40, 150));

  const projectDownload = page.waitForEvent('download');
  await button('Save project').click();
  const projectPath = join(output, 'studio-shadow.folio.json');
  await (await projectDownload).saveAs(projectPath);
  const raw = await readFile(projectPath, 'utf8');
  assert.ok(!raw.includes('shadowRaster'));
  const project = JSON.parse(raw);
  const [rectangle, photo] = project.pages[0].items;
  assert.deepEqual(rectangle.shadow, {x: 14, y: 16, blur: 8, opacity: .68, color: '#192940'});
  assert.deepEqual(photo.shadow, {x: 16, y: 18, blur: 0, opacity: .60, color: '#773a28'});
  assert.equal(photo.crop.mask, 'ellipse');
  assert.equal(photo.rotation, 12);

  const missingRaster = await page.request.post(url + '/api/export', {data: project});
  assert.equal(missingRaster.status(), 400);
  assert.match((await missingRaster.json()).error, /Prepare drop shadows/);

  await page.locator('#open-file').setInputFiles(projectPath);
  await page.getByText('Project opened', {exact: true}).waitFor();
  assert.equal(await filters.count(), 2);
  assert.equal(await paper.locator('g[filter] g[clip-path] image').count(), 1);
  await paper.screenshot({path: join(output, 'studio-shadow.png')});

  async function exportPdf(filename) {
    const pending = page.waitForEvent('download', {timeout: 22_000});
    pending.catch(() => {});
    const accepted = page.waitForResponse(response => response.url().endsWith('/api/export')
      && response.request().method() === 'POST', {timeout: 18_000});
    await button('Export PDF').click();
    const response = await accepted;
    if (!response.ok()) assert.fail(await response.text());
    await (await pending).saveAs(join(output, filename));
    return response.request().postDataJSON();
  }

  const exported = await exportPdf('studio-shadow.pdf');
  for (const item of exported.pages[0].items) assert.ok(item.shadowRaster.data.startsWith('iVBOR'));

  const shape = exported.pages[0].items[0];
  const copy = {...shape, id: crypto.randomUUID(), x: shape.x + 285};
  const source = {...exported, pages: [{...exported.pages[0], items: [shape, copy]}]};
  const repeatedResponse = await page.request.post(url + '/api/export', {data: source});
  if (!repeatedResponse.ok()) assert.fail(await repeatedResponse.text());
  const repeated = (await repeatedResponse.body()).toString('latin1');
  const imageHeaders = repeated.match(/<< \/Type \/XObject \/Subtype \/Image [^\n]+/g) ?? [];
  assert.equal(imageHeaders.length, 2, 'Two placements should share one color image and its alpha mask.');
  assert.ok(imageHeaders.every(header => header.includes('/Filter /FlateDecode')));
  const imageUses = [...repeated.matchAll(/\/((?:Im)\w+) Do\b/g)].map(match => match[1]);
  assert.equal(imageUses.length, 2);
  assert.equal(imageUses[0], imageUses[1]);

  await page.mouse.click(...point(100, 200));
  await button('Create reusable graphic').click();
  await button('+ Add page').click();
  await button('Graphic library').click();
  await button('Place Rectangle').click();
  assert.equal(await filters.count(), 1);
  const shared = await exportPdf('studio-shadow-shared.pdf');
  assert.equal(shared.pages[0].items[0].graphicId, shared.pages[1].items[0].graphicId);
  assert.ok(shared.graphics[0].items[0].shadowRaster.data.startsWith('iVBOR'));
  assert.deepEqual(errors, []);
  console.log('Editable shadows survive project reopening and export with rotated masks, shared compressed PDF images, and reusable graphics.');
} finally {
  await browser.close();
}
