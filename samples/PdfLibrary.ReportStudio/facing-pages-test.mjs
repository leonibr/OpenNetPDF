import assert from 'node:assert/strict';
import {randomUUID as id} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const sourceId = id(), targetId = id(), lastId = id(), masterId = id();
const cmd = (op, values = [], text = null) => ({op, values, text});
const object = (kind, name, commands, extra = {}) => ({
  id: id(), kind, name, commands, x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, ...extra
});
const title = (text, pageHeight, x = 36, y = 52) => object('text', text, [
  cmd('rgb', [.098039, .160784, .25098]), cmd('text', [1, x, pageHeight - y, 24, 0], text)
]);
const sample = object('shape', 'Moving tile', [cmd('rgb', [.141176, .341176, .839216]),
  cmd('move', [65, 355]), cmd('line', [177, 355]), cmd('line', [177, 421]), cmd('line', [65, 421]), cmd('close'), cmd('fill')]);
const layout = (top, right, bottom, left) => ({cropMarks: false, bleed: {top, right, bottom, left}});
const fixture = {
  title: 'Mixed-format spreads',
  pages: [
    {id: id(), name: 'Cover', width: 612, height: 792, items: [title('Opening notes', 792)]},
    {id: sourceId, name: 'Dispatch', width: 420, height: 550, layout: layout(12, 8, 6, 4), masterId,
      items: [title('Dispatch notes', 550), sample]},
    {id: targetId, name: 'Detail', width: 570, height: 380, layout: layout(3, 3, 10, 9), items: [
      title('Facing details', 380),
      object('link', 'Jump to appendix', [], {link: {x: 340, y: 30, width: 150, height: 35, target: lastId}})
    ]},
    {id: lastId, name: 'Appendix', width: 612, height: 792, items: [title('Appendix notes', 792)]}
  ],
  masters: [{id: masterId, name: 'Master furniture', width: 420, height: 550,
    items: [title('Test furniture', 550, 36, 472)]}]
};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(30000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const active = page.locator('#paper'), facing = page.locator('#facing-paper');
  const side = page.locator('#facing-page-surface');
  const tile = root => root.locator('[data-item="' + sample.id + '"] path');
  const pageMeta = () => page.locator('#page-meta').textContent();
  const origin = locator => locator.evaluate(surface => {
    const svg = surface.querySelector('svg');
    const {x, y} = new DOMPoint(0, 0).matrixTransform(svg.getScreenCTM());
    return {x, y, scale: svg.getScreenCTM().a};
  });
  const screenPoint = (locator, point) => locator.evaluate((surface, [x, y]) => {
    const screen = new DOMPoint(x, y).matrixTransform(surface.querySelector('svg').getScreenCTM());
    return [screen.x, screen.y];
  }, point);
  const center = async locator => {
    const {x, y, width, height} = await locator.boundingBox();
    return [x + width / 2, y + height / 2];
  };
  async function drag(from, to) {
    await page.mouse.move(...from);
    await page.mouse.down();
    await page.mouse.move(...to, {steps: 12});
  }

  await page.goto(url);
  await active.getByText('The Grid', {exact: true}).waitFor();
  await button('Facing pages').click();
  assert.equal(await side.isHidden(), true);
  await button('2 · Page 2').click();
  await side.waitFor();
  assert.ok((await active.boundingBox()).x < (await facing.boundingBox()).x);
  assert.equal(await facing.locator('svg').count(), 1);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-facing-pages.png')});

  await page.locator('#open-file').setInputFiles({name: 'mixed.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(fixture))});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  assert.equal(await side.isHidden(), true);
  await button('2 · Dispatch').click();
  await button('Layout guides').click();
  const left = await origin(active), right = await origin(facing);
  assert.ok(Math.abs(left.y - right.y) < .15, 'Facing trim tops align with different top bleeds');
  assert.ok(Math.abs(left.scale - right.scale) < .0001, 'Both pages use one scale');
  assert.ok(left.x < right.x);

  await button('Zoom in').click();
  assert.ok((await origin(active)).scale > left.scale);
  assert.ok(Math.abs((await origin(active)).scale - (await origin(facing)).scale) < .0001);
  await page.locator('#zoom-label').click();

  await button('Rectangle').click();
  await drag(await screenPoint(facing, [268, 220]), await screenPoint(facing, [381, 287]));
  await page.mouse.up();
  assert.match(await pageMeta(), /3 of 4/);
  assert.equal(await active.locator('[data-item] path[fill="#2457d6"]').count(), 1);
  assert.ok((await origin(facing)).x < (await origin(active)).x);
  await button('Undo').click();
  assert.equal(await active.locator('[data-item] path[fill="#2457d6"]').count(), 0);

  await button('Edit page 2: Dispatch').click();
  await button('Preview links').click();
  await page.getByRole('link', {name: 'Go to Appendix'}).click();
  assert.match(await pageMeta(), /4 of 4/);
  assert.equal(await side.isHidden(), true);
  await button('Preview links').click();

  await button('2 · Dispatch').click();
  await button('Edit master').click();
  await active.getByText('Test furniture', {exact: true}).waitFor();
  assert.equal(await side.isHidden(), true);
  assert.equal(await button('Facing pages').isDisabled(), true);
  await button('Back to page').first().click();
  await side.waitFor();
  await button('Snap').click();

  await page.keyboard.down('Alt');
  await drag(await screenPoint(active, [45, 110]), await screenPoint(active, [195, 210]));
  await active.locator('.marquee').waitFor();
  await page.mouse.up();
  await page.keyboard.up('Alt');
  await active.locator('[data-rotate="' + sample.id + '"]').waitFor();

  const from = await center(tile(active));
  const to = await screenPoint(facing, [210, 190]);
  await drag(from, to);
  const ghost = facing.locator('.facing-transfer-ghost path[fill="#2457d6"]');
  await ghost.waitFor();
  await active.evaluate(element => {
    for (const type of ['pointerup', 'pointercancel'])
      element.dispatchEvent(new PointerEvent(type, {pointerId: 999, pointerType: 'touch', bubbles: true}));
  });
  assert.equal(await ghost.count(), 1, 'A second pointer cannot finish or cancel the active drag');
  const ghostCenter = await center(ghost);
  assert.ok(ghostCenter.every((value, axis) => Math.abs(value - to[axis]) < 1.5));
  await page.keyboard.press('Escape');
  await page.mouse.up();
  await tile(active).waitFor();
  assert.equal(await ghost.count(), 0);

  await drag(await center(tile(active)), to);
  await ghost.waitFor();
  const sourceEdge = await active.boundingBox(), destinationEdge = await facing.boundingBox();
  await page.mouse.move((sourceEdge.x + sourceEdge.width + destinationEdge.x) / 2, to[1], {steps: 6});
  await page.mouse.up();
  assert.match(await pageMeta(), /2 of 4/);
  const returned = await center(tile(active));
  assert.ok(returned.every((value, axis) => Math.abs(value - from[axis]) < 1));

  await drag(await center(tile(active)), to);
  await ghost.waitFor();
  await page.mouse.up();
  assert.match(await pageMeta(), /3 of 4/);
  await tile(active).waitFor();
  assert.equal(await tile(facing).count(), 0);
  const moved = await center(tile(active));
  assert.ok(moved.every((value, axis) => Math.abs(value - to[axis]) < 1.5), 'The grabbed point stays under the pointer');
  const saving = page.waitForEvent('download');
  await button('Save project').click();
  const saved = JSON.parse(await readFile(await (await saving).path(), 'utf8'));
  assert.equal(saved.pages[1].items.some(entry => entry.id === sample.id), false);
  const movedItem = saved.pages[2].items.find(entry => entry.id === sample.id);
  assert.equal(movedItem.sourceHeight, 550);
  assert.deepEqual(movedItem.commands, sample.commands);
  assert.equal(saved.pages[2].items[1].link.target, lastId);

  await button('Undo').click();
  assert.match(await pageMeta(), /2 of 4/);
  await tile(active).waitFor();
  await button('Redo').click();
  assert.match(await pageMeta(), /3 of 4/);
  await tile(active).waitFor();

  await button('Print proof').click();
  const proof = page.locator('#proof-viewport[data-page="3"] canvas');
  await proof.waitFor({timeout: 45000}).catch(async error => {
    throw Error((await page.locator('#proof-message').textContent()) + '\n' + error.message);
  });
  const pixels = await proof.evaluate(canvas => {
    const context = canvas.getContext('2d');
    return [...context.getImageData(Math.round(210 * canvas.width / 570),
      Math.round(190 * canvas.height / 380), 1, 1).data];
  });
  assert.deepEqual(pixels, [36, 87, 214, 255]);
  await button('Close print proof').click();

  const pdf = page.waitForEvent('download');
  await button('Export PDF').click();
  assert.ok((await pdf).suggestedFilename().endsWith('.pdf'));
  assert.deepEqual(errors, []);
  console.log('Facing pages verified with shared zoom, mixed trim/bleed geometry, direct editing, link preview, master focus, live transfers, cancellation, undo and PDF export.');
} finally {
  await browser.close();
}
